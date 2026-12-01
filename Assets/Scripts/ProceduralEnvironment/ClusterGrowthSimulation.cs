using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using Random = System.Random;

namespace Game3.ProceduralEnvironment
{
	public sealed class ClusterGrowthSimulation
	{
		private const float MinimumCleanupScore = 0.01f;

		private readonly ReadOnlyCollection<FloorCorridor> corridors;
		private readonly ReadOnlyCollection<FloorCluster> clusters;
		private readonly Dictionary<int, FloorCluster> clustersById;
		private readonly ClusterGrowthSettings settings;
		private readonly Random random;
		private readonly GrowthRejectionCounter rejections = new GrowthRejectionCounter();
		private readonly int requestedClusterCount;
		private int remainingUnclaimedCells;

		public FloorGrid Grid { get; }
		public IReadOnlyList<FloorCorridor> Corridors => corridors;
		public IReadOnlyList<FloorCluster> Clusters => clusters;
		public CorridorGenerationReport CorridorReport { get; }
		public SeedPlacementReport SeedPlacementReport { get; }
		public int GrowthIterations { get; private set; }
		public int SuccessfulExpansions { get; private set; }
		public int CoverageCleanupClaims { get; private set; }
		public int RemainingUnclaimedCells => remainingUnclaimedCells;
		public bool PrimaryGrowthSafetyLimitReached { get; private set; }
		public ClusterGrowthPhase Phase { get; private set; }
		public ClusterExpansionPatch LastCommittedPatch { get; private set; }
		public GrowthTerminationReason TerminationReason { get; private set; }
		public bool IsComplete => Phase == ClusterGrowthPhase.Completed;

		internal ClusterGrowthSimulation(
			FloorGrid grid,
			IReadOnlyList<FloorCorridor> corridors,
			IReadOnlyList<FloorCluster> clusters,
			CorridorGenerationReport corridorReport,
			SeedPlacementReport seedPlacementReport,
			FloorGenerationConfig configuration,
			Random random)
		{
			Grid = grid ?? throw new ArgumentNullException(nameof(grid));
			CorridorReport = corridorReport ?? throw new ArgumentNullException(nameof(corridorReport));
			SeedPlacementReport = seedPlacementReport ?? throw new ArgumentNullException(nameof(seedPlacementReport));
			this.corridors = new List<FloorCorridor>(corridors).AsReadOnly();
			this.clusters = new List<FloorCluster>(clusters).AsReadOnly();
			settings = new ClusterGrowthSettings(configuration);
			this.random = random ?? throw new ArgumentNullException(nameof(random));
			requestedClusterCount = configuration.TargetClusterCount;
			clustersById = new Dictionary<int, FloorCluster>(this.clusters.Count);
			for (int i = 0; i < this.clusters.Count; i++)
			{
				clustersById.Add(this.clusters[i].Id, this.clusters[i]);
			}

			remainingUnclaimedCells = CountUnclaimedCells();
			if (remainingUnclaimedCells == 0)
			{
				CompleteCoverage();
				return;
			}

			EnsureEveryUnclaimedComponentTouchesACluster();
			if (this.clusters.Count == 0)
			{
				throw new InvalidOperationException(
					"Competitive growth has available cells but no cluster seeds to claim them.");
			}

			Phase = HasActiveClusters()
				? ClusterGrowthPhase.PrimaryGrowth
				: ClusterGrowthPhase.CoverageCleanup;
			TerminationReason = GrowthTerminationReason.Running;
		}

		public bool AdvanceOneStep()
		{
			while (!IsComplete)
			{
				if (Phase == ClusterGrowthPhase.CoverageCleanup)
				{
					return CommitOneCoverageClaim();
				}

				if (GrowthIterations >= settings.MaximumIterations)
				{
					EndPrimaryGrowthAtSafetyLimit();
					continue;
				}

				List<FloorCluster> activeClusters = GetActiveClusters();
				if (activeClusters.Count == 0)
				{
					BeginCoverageCleanup();
					continue;
				}

				FloorCluster cluster = SelectClusterWeighted(activeClusters);
				GrowthIterations++;
				List<GrowthPatchCandidate> candidates = ClusterPatchGenerator.CreateSelectableCandidates(
					Grid,
					cluster,
					settings,
					random,
					rejections);

				if (candidates.Count == 0)
				{
					cluster.MarkBlocked();
					ContinuePrimaryOrTransition();
					continue;
				}

				GrowthPatchCandidate selected = ClusterPatchGenerator.SelectWeighted(candidates, random);
				if (!ClusterPatchGenerator.IsStillValid(Grid, cluster, selected))
				{
					rejections.CommitInvalidated++;
					ContinuePrimaryOrTransition();
					continue;
				}

				for (int i = 0; i < selected.AddedCells.Count; i++)
				{
					Grid.SetCell(selected.AddedCells[i], CellType.Cluster, cluster.Id, -1);
				}

				cluster.CommitExpansion(selected.AddedCells);
				SuccessfulExpansions++;
				remainingUnclaimedCells -= selected.AddedCells.Count;
				LastCommittedPatch = selected.ToCommittedPatch(cluster.Id);
				ContinuePrimaryOrTransition();
				return true;
			}

			return false;
		}

		public bool AdvanceOneExpansion()
		{
			return AdvanceOneStep();
		}

		public void RunToCompletion()
		{
			while (!IsComplete)
			{
				AdvanceOneStep();
			}
		}

		public CompetitiveGrowthLayout CreateLayout()
		{
			if (IsComplete && remainingUnclaimedCells != 0)
			{
				throw new InvalidOperationException(
					"Competitive growth completed while unclaimed cells remained.");
			}

			ClusterGrowthReport report = CompetitiveGrowthDiagnostics.Build(
				Grid,
				clusters,
				requestedClusterCount,
				GrowthIterations,
				SuccessfulExpansions,
				CoverageCleanupClaims,
				PrimaryGrowthSafetyLimitReached,
				Phase,
				SeedPlacementReport,
				rejections,
				TerminationReason);

			return new CompetitiveGrowthLayout(
				Grid,
				corridors,
				clusters,
				CorridorReport,
				SeedPlacementReport,
				report);
		}

		private void ContinuePrimaryOrTransition()
		{
			if (remainingUnclaimedCells == 0)
			{
				CompleteCoverage();
			}
			else if (!HasActiveClusters())
			{
				BeginCoverageCleanup();
			}
			else if (GrowthIterations >= settings.MaximumIterations)
			{
				EndPrimaryGrowthAtSafetyLimit();
			}
		}

		private void BeginCoverageCleanup()
		{
			if (remainingUnclaimedCells == 0)
			{
				CompleteCoverage();
				return;
			}

			Phase = ClusterGrowthPhase.CoverageCleanup;
			TerminationReason = GrowthTerminationReason.Running;
			EnsureEveryUnclaimedComponentTouchesACluster();
		}

		private void EndPrimaryGrowthAtSafetyLimit()
		{
			PrimaryGrowthSafetyLimitReached = true;
			for (int i = 0; i < clusters.Count; i++)
			{
				clusters[i].MarkSafetyLimitReached();
			}

			BeginCoverageCleanup();
		}

		private bool CommitOneCoverageClaim()
		{
			if (remainingUnclaimedCells == 0)
			{
				CompleteCoverage();
				return false;
			}

			Dictionary<int, List<CoverageCandidate>> candidatesByCluster =
				BuildCoverageCandidatesByCluster();
			List<FloorCluster> eligibleClusters = new List<FloorCluster>();
			for (int i = 0; i < clusters.Count; i++)
			{
				List<CoverageCandidate> candidates;
				if (candidatesByCluster.TryGetValue(clusters[i].Id, out candidates) && candidates.Count > 0)
				{
					eligibleClusters.Add(clusters[i]);
				}
			}

			if (eligibleClusters.Count == 0)
			{
				throw new InvalidOperationException(
					"Coverage cleanup found unclaimed cells with no cardinally adjacent cluster. " +
					"Every corridor-delimited component must receive a seed.");
			}

			FloorCluster cluster = SelectClusterWeighted(eligibleClusters);
			CoverageCandidate selected = SelectCoverageCandidateWeighted(
				candidatesByCluster[cluster.Id]);
			if (!IsCoverageCandidateStillValid(cluster, selected))
			{
				throw new InvalidOperationException(
					$"Coverage cleanup candidate {selected.Coordinate} became invalid before commit.");
			}

			Grid.SetCell(selected.Coordinate, CellType.Cluster, cluster.Id, -1);
			cluster.CommitCoverageClaim(selected.Coordinate);
			CoverageCleanupClaims++;
			remainingUnclaimedCells--;
			List<Vector2Int> committedCells = new List<Vector2Int> { selected.Coordinate };
			LastCommittedPatch = new ClusterExpansionPatch(
				cluster.Id,
				selected.Direction,
				1,
				1,
				committedCells,
				committedCells,
				selected.SharedExistingEdges,
				selected.DirectionalComponent,
				selected.CompactnessComponent,
				selected.NeckResistanceComponent,
				selected.BoundaryComponent,
				selected.TotalScore);

			if (remainingUnclaimedCells == 0)
			{
				CompleteCoverage();
			}

			return true;
		}

		private Dictionary<int, List<CoverageCandidate>> BuildCoverageCandidatesByCluster()
		{
			Dictionary<int, List<CoverageCandidate>> result =
				new Dictionary<int, List<CoverageCandidate>>();
			for (int y = 0; y < Grid.Height; y++)
			{
				for (int x = 0; x < Grid.Width; x++)
				{
					Vector2Int coordinate = new Vector2Int(x, y);
					if (Grid.GetCell(coordinate).Type != CellType.Unclaimed)
					{
						continue;
					}

					List<CoverageNeighborInfo> neighboringClusters =
						new List<CoverageNeighborInfo>(4);
					foreach (Vector2Int neighbor in Grid.GetNeighbors(coordinate))
					{
						GridCell neighborCell = Grid.GetCell(neighbor);
						if (neighborCell.Type != CellType.Cluster)
						{
							continue;
						}

						int infoIndex = -1;
						for (int i = 0; i < neighboringClusters.Count; i++)
						{
							if (neighboringClusters[i].ClusterId == neighborCell.ClusterId)
							{
								infoIndex = i;
								break;
							}
						}

						CoverageNeighborInfo info;
						if (infoIndex < 0)
						{
							info = new CoverageNeighborInfo
							{
								ClusterId = neighborCell.ClusterId,
								Direction = DirectionFromStep(coordinate - neighbor),
								SharedEdges = 0
							};
						}
						else
						{
							info = neighboringClusters[infoIndex];
						}

						info.SharedEdges++;
						if (infoIndex < 0)
						{
							neighboringClusters.Add(info);
						}
						else
						{
							neighboringClusters[infoIndex] = info;
						}
					}

					for (int neighborIndex = 0; neighborIndex < neighboringClusters.Count; neighborIndex++)
					{
						CoverageNeighborInfo info = neighboringClusters[neighborIndex];
						FloorCluster cluster;
						if (!clustersById.TryGetValue(info.ClusterId, out cluster))
						{
							throw new InvalidOperationException(
								$"Grid cell references unknown cluster ID {info.ClusterId}.");
						}

						List<CoverageCandidate> clusterCandidates;
						if (!result.TryGetValue(info.ClusterId, out clusterCandidates))
						{
							clusterCandidates = new List<CoverageCandidate>();
							result.Add(info.ClusterId, clusterCandidates);
						}

						clusterCandidates.Add(CreateCoverageCandidate(
							cluster,
							coordinate,
							info.Direction,
							info.SharedEdges));
					}
				}
			}

			return result;
		}

		private CoverageCandidate CreateCoverageCandidate(
			FloorCluster cluster,
			Vector2Int coordinate,
			CardinalDirection direction,
			int sharedExistingEdges)
		{
			Vector2Int step = CorridorGenerator.ToVector(direction);
			float alignment = Vector2.Dot(
				cluster.PreferredDirection,
				new Vector2(step.x, step.y));
			float contactRatio = Mathf.Clamp01(sharedExistingEdges / 4f);
			float boundaryPreference = CalculateBoundaryPreference(coordinate);
			float directionalComponent = cluster.DirectionalStrength * alignment;
			float compactnessComponent = 1.25f * cluster.CompactnessPreference * contactRatio;
			float neckResistanceComponent = 0.25f * contactRatio;
			float boundaryComponent = settings.BoundaryAttractionStrength * boundaryPreference;

			return new CoverageCandidate
			{
				Coordinate = coordinate,
				Direction = direction,
				SharedExistingEdges = sharedExistingEdges,
				DirectionalComponent = directionalComponent,
				CompactnessComponent = compactnessComponent,
				NeckResistanceComponent = neckResistanceComponent,
				BoundaryComponent = boundaryComponent,
				TotalScore = Mathf.Max(
					MinimumCleanupScore,
					1f + directionalComponent + compactnessComponent +
					neckResistanceComponent + boundaryComponent)
			};
		}

		private CoverageCandidate SelectCoverageCandidateWeighted(
			IReadOnlyList<CoverageCandidate> candidates)
		{
			double totalWeight = 0.0;
			for (int i = 0; i < candidates.Count; i++)
			{
				totalWeight += candidates[i].TotalScore;
			}

			double selection = random.NextDouble() * totalWeight;
			double cumulative = 0.0;
			for (int i = 0; i < candidates.Count; i++)
			{
				cumulative += candidates[i].TotalScore;
				if (selection <= cumulative)
				{
					return candidates[i];
				}
			}

			return candidates[candidates.Count - 1];
		}

		private bool IsCoverageCandidateStillValid(FloorCluster cluster, CoverageCandidate candidate)
		{
			if (Grid.GetCell(candidate.Coordinate).Type != CellType.Unclaimed)
			{
				return false;
			}

			foreach (Vector2Int neighbor in Grid.GetNeighbors(candidate.Coordinate))
			{
				GridCell neighborCell = Grid.GetCell(neighbor);
				if (neighborCell.Type == CellType.Cluster && neighborCell.ClusterId == cluster.Id)
				{
					return true;
				}
			}

			return false;
		}

		private float CalculateBoundaryPreference(Vector2Int cell)
		{
			int nearestBoundaryDistance = Math.Min(
				Math.Min(cell.x, Grid.Width - 1 - cell.x),
				Math.Min(cell.y, Grid.Height - 1 - cell.y));
			float maximumNearestDistance = Mathf.Max(
				1f,
				(Mathf.Min(Grid.Width, Grid.Height) - 1) * 0.5f);
			float boundaryRatio = nearestBoundaryDistance == 0 ? 1f : 0f;
			float proximity = 1f - Mathf.Clamp01(nearestBoundaryDistance / maximumNearestDistance);
			return 0.5f * (boundaryRatio + proximity);
		}

		private List<FloorCluster> GetActiveClusters()
		{
			List<FloorCluster> activeClusters = new List<FloorCluster>();
			for (int i = 0; i < clusters.Count; i++)
			{
				if (clusters[i].IsActive)
				{
					activeClusters.Add(clusters[i]);
				}
			}

			return activeClusters;
		}

		private bool HasActiveClusters()
		{
			for (int i = 0; i < clusters.Count; i++)
			{
				if (clusters[i].IsActive)
				{
					return true;
				}
			}

			return false;
		}

		private FloorCluster SelectClusterWeighted(IReadOnlyList<FloorCluster> availableClusters)
		{
			double totalWeight = 0.0;
			for (int i = 0; i < availableClusters.Count; i++)
			{
				totalWeight += availableClusters[i].GrowthPriority;
			}

			double selection = random.NextDouble() * totalWeight;
			double cumulative = 0.0;
			for (int i = 0; i < availableClusters.Count; i++)
			{
				cumulative += availableClusters[i].GrowthPriority;
				if (selection <= cumulative)
				{
					return availableClusters[i];
				}
			}

			return availableClusters[availableClusters.Count - 1];
		}

		private int CountUnclaimedCells()
		{
			int count = 0;
			foreach (GridCell cell in Grid)
			{
				if (cell.Type == CellType.Unclaimed)
				{
					count++;
				}
			}

			return count;
		}

		private void EnsureEveryUnclaimedComponentTouchesACluster()
		{
			bool[] visited = new bool[Grid.Count];
			Queue<Vector2Int> queue = new Queue<Vector2Int>();
			for (int y = 0; y < Grid.Height; y++)
			{
				for (int x = 0; x < Grid.Width; x++)
				{
					Vector2Int start = new Vector2Int(x, y);
					int startIndex = x + y * Grid.Width;
					if (visited[startIndex] || Grid.GetCell(start).Type != CellType.Unclaimed)
					{
						continue;
					}

					bool touchesCluster = false;
					visited[startIndex] = true;
					queue.Enqueue(start);
					while (queue.Count > 0)
					{
						Vector2Int current = queue.Dequeue();
						foreach (Vector2Int neighbor in Grid.GetNeighbors(current))
						{
							GridCell neighborCell = Grid.GetCell(neighbor);
							if (neighborCell.Type == CellType.Cluster)
							{
								touchesCluster = true;
							}
							else if (neighborCell.Type == CellType.Unclaimed)
							{
								int neighborIndex = neighbor.x + neighbor.y * Grid.Width;
								if (!visited[neighborIndex])
								{
									visited[neighborIndex] = true;
									queue.Enqueue(neighbor);
								}
							}
						}
					}

					if (!touchesCluster)
					{
						throw new InvalidOperationException(
							$"Unclaimed component beginning at {start} has no cluster seed or frontier.");
					}
				}
			}
		}

		private void CompleteCoverage()
		{
			for (int i = 0; i < clusters.Count; i++)
			{
				clusters[i].MarkBlocked();
			}

			Phase = ClusterGrowthPhase.Completed;
			TerminationReason = GrowthTerminationReason.Completed;
		}

		private static CardinalDirection DirectionFromStep(Vector2Int step)
		{
			if (step == Vector2Int.up)
			{
				return CardinalDirection.North;
			}

			if (step == Vector2Int.right)
			{
				return CardinalDirection.East;
			}

			if (step == Vector2Int.down)
			{
				return CardinalDirection.South;
			}

			return CardinalDirection.West;
		}

		private sealed class CoverageCandidate
		{
			public Vector2Int Coordinate;
			public CardinalDirection Direction;
			public int SharedExistingEdges;
			public float DirectionalComponent;
			public float CompactnessComponent;
			public float NeckResistanceComponent;
			public float BoundaryComponent;
			public float TotalScore;
		}

		private struct CoverageNeighborInfo
		{
			public int ClusterId;
			public CardinalDirection Direction;
			public int SharedEdges;
		}
	}
}
