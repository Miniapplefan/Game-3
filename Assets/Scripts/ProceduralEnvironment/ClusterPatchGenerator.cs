using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Game3.ProceduralEnvironment
{
	internal sealed class GrowthPatchCandidate
	{
		public CardinalDirection Direction;
		public int Width;
		public int Depth;
		public List<Vector2Int> Cells;
		public List<Vector2Int> AddedCells;
		public int SharedExistingEdges;
		public float DirectionalComponent;
		public float CompactnessComponent;
		public float NeckResistanceComponent;
		public float BoundaryComponent;
		public float TotalScore;

		public ClusterExpansionPatch ToCommittedPatch(int clusterId)
		{
			return new ClusterExpansionPatch(
				clusterId,
				Direction,
				Width,
				Depth,
				Cells,
				AddedCells,
				SharedExistingEdges,
				DirectionalComponent,
				CompactnessComponent,
				NeckResistanceComponent,
				BoundaryComponent,
				TotalScore);
		}
	}

	internal static class ClusterPatchGenerator
	{
		private const int MaximumSelectableCandidates = 64;
		private const float MinimumCandidateScore = 0.01f;
		private static readonly CardinalDirection[] Directions =
		{
			CardinalDirection.North,
			CardinalDirection.East,
			CardinalDirection.South,
			CardinalDirection.West
		};

		public static List<GrowthPatchCandidate> CreateSelectableCandidates(
			FloorGrid grid,
			FloorCluster cluster,
			ClusterGrowthSettings settings,
			Random random,
			GrowthRejectionCounter rejections)
		{
			List<GrowthPatchCandidate> candidates = GenerateAllCandidates(grid, cluster, settings, rejections);
			Shuffle(candidates, random);
			if (candidates.Count > MaximumSelectableCandidates)
			{
				candidates.RemoveRange(MaximumSelectableCandidates, candidates.Count - MaximumSelectableCandidates);
			}

			PreferTargetAreaFit(candidates, cluster.TargetArea - cluster.CurrentArea);
			ScoreCandidates(grid, cluster, settings, candidates);
			return candidates;
		}

		public static GrowthPatchCandidate SelectWeighted(
			IReadOnlyList<GrowthPatchCandidate> candidates,
			Random random)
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

		public static bool IsStillValid(
			FloorGrid grid,
			FloorCluster cluster,
			GrowthPatchCandidate candidate)
		{
			for (int i = 0; i < candidate.Cells.Count; i++)
			{
				Vector2Int coordinate = candidate.Cells[i];
				if (!grid.IsInBounds(coordinate))
				{
					return false;
				}

				GridCell cell = grid.GetCell(coordinate);
				if (cell.Type == CellType.Unclaimed)
				{
					continue;
				}

				if (cell.Type != CellType.Cluster || cell.ClusterId != cluster.Id)
				{
					return false;
				}
			}

			for (int i = 0; i < candidate.AddedCells.Count; i++)
			{
				if (grid.GetCell(candidate.AddedCells[i]).Type != CellType.Unclaimed)
				{
					return false;
				}
			}

			return candidate.AddedCells.Count > 0;
		}

		private static List<GrowthPatchCandidate> GenerateAllCandidates(
			FloorGrid grid,
			FloorCluster cluster,
			ClusterGrowthSettings settings,
			GrowthRejectionCounter rejections)
		{
			IReadOnlyList<Vector2Int> frontier = ClusterFrontierFinder.Find(grid, cluster);
			List<GrowthPatchCandidate> candidates = new List<GrowthPatchCandidate>();
			HashSet<PatchBoundsKey> seenBounds = new HashSet<PatchBoundsKey>();

			for (int frontierIndex = 0; frontierIndex < frontier.Count; frontierIndex++)
			{
				Vector2Int origin = frontier[frontierIndex];
				for (int directionIndex = 0; directionIndex < Directions.Length; directionIndex++)
				{
					CardinalDirection direction = Directions[directionIndex];
					Vector2Int forward = CorridorGenerator.ToVector(direction);
					Vector2Int adjacent = origin + forward;
					if (!grid.IsInBounds(adjacent) || grid.GetCell(adjacent).Type != CellType.Unclaimed)
					{
						continue;
					}

					Vector2Int perpendicular = new Vector2Int(-forward.y, forward.x);
					for (int width = settings.MinimumPatchWidth; width <= settings.MaximumPatchWidth; width++)
					{
						for (int depth = settings.MinimumPatchDepth; depth <= settings.MaximumPatchDepth; depth++)
						{
							for (int lateralAlignment = 0; lateralAlignment < width; lateralAlignment++)
							{
								List<Vector2Int> cells = BuildRectangle(
									origin,
									forward,
									perpendicular,
									width,
									depth,
									lateralAlignment);
								PatchBoundsKey bounds = PatchBoundsKey.FromCells(cells);
								if (!seenBounds.Add(bounds))
								{
									rejections.Duplicate++;
									continue;
								}

								GrowthPatchCandidate candidate;
								if (TryValidateCandidate(
									grid,
									cluster,
									direction,
									width,
									depth,
									cells,
									rejections,
									out candidate))
								{
									candidates.Add(candidate);
								}
							}
						}
					}
				}
			}

			return candidates;
		}

		private static List<Vector2Int> BuildRectangle(
			Vector2Int origin,
			Vector2Int forward,
			Vector2Int perpendicular,
			int width,
			int depth,
			int lateralAlignment)
		{
			List<Vector2Int> cells = new List<Vector2Int>(width * depth);
			Vector2Int firstRow = origin + forward;
			for (int depthIndex = 0; depthIndex < depth; depthIndex++)
			{
				for (int widthIndex = 0; widthIndex < width; widthIndex++)
				{
					cells.Add(
						firstRow +
						forward * depthIndex +
						perpendicular * (widthIndex - lateralAlignment));
				}
			}

			return cells;
		}

		private static bool TryValidateCandidate(
			FloorGrid grid,
			FloorCluster cluster,
			CardinalDirection direction,
			int width,
			int depth,
			List<Vector2Int> cells,
			GrowthRejectionCounter rejections,
			out GrowthPatchCandidate candidate)
		{
			candidate = null;
			List<Vector2Int> addedCells = new List<Vector2Int>();

			for (int i = 0; i < cells.Count; i++)
			{
				Vector2Int coordinate = cells[i];
				if (!grid.IsInBounds(coordinate))
				{
					rejections.OutOfBounds++;
					return false;
				}

				GridCell cell = grid.GetCell(coordinate);
				switch (cell.Type)
				{
					case CellType.Unclaimed:
						addedCells.Add(coordinate);
						break;

					case CellType.Cluster:
						if (cell.ClusterId != cluster.Id)
						{
							rejections.ForeignCluster++;
							return false;
						}

						break;

					case CellType.Corridor:
						rejections.Corridor++;
						return false;

					default:
						rejections.OtherOccupied++;
						return false;
				}
			}

			if (addedCells.Count == 0)
			{
				rejections.NoNewTerritory++;
				return false;
			}

			int sharedExistingEdges = CountSharedExistingEdges(grid, cluster.Id, addedCells);
			if (sharedExistingEdges == 0)
			{
				rejections.NoExistingContact++;
				return false;
			}

			candidate = new GrowthPatchCandidate
			{
				Direction = direction,
				Width = width,
				Depth = depth,
				Cells = cells,
				AddedCells = addedCells,
				SharedExistingEdges = sharedExistingEdges
			};
			return true;
		}

		private static int CountSharedExistingEdges(
			FloorGrid grid,
			int clusterId,
			IReadOnlyList<Vector2Int> addedCells)
		{
			int count = 0;
			for (int i = 0; i < addedCells.Count; i++)
			{
				foreach (Vector2Int neighbor in grid.GetNeighbors(addedCells[i]))
				{
					GridCell neighborCell = grid.GetCell(neighbor);
					if (neighborCell.Type == CellType.Cluster && neighborCell.ClusterId == clusterId)
					{
						count++;
					}
				}
			}

			return count;
		}

		private static void PreferTargetAreaFit(List<GrowthPatchCandidate> candidates, int remainingArea)
		{
			bool hasFittingCandidate = false;
			for (int i = 0; i < candidates.Count; i++)
			{
				if (candidates[i].AddedCells.Count <= remainingArea)
				{
					hasFittingCandidate = true;
					break;
				}
			}

			if (hasFittingCandidate)
			{
				candidates.RemoveAll(candidate => candidate.AddedCells.Count > remainingArea);
				return;
			}

			int minimumAddedCells = int.MaxValue;
			for (int i = 0; i < candidates.Count; i++)
			{
				minimumAddedCells = Math.Min(minimumAddedCells, candidates[i].AddedCells.Count);
			}

			if (minimumAddedCells != int.MaxValue)
			{
				candidates.RemoveAll(candidate => candidate.AddedCells.Count != minimumAddedCells);
			}
		}

		private static void ScoreCandidates(
			FloorGrid grid,
			FloorCluster cluster,
			ClusterGrowthSettings settings,
			IReadOnlyList<GrowthPatchCandidate> candidates)
		{
			Vector2 clusterCentroid = CalculateCentroid(cluster.OwnedCells);
			for (int i = 0; i < candidates.Count; i++)
			{
				GrowthPatchCandidate candidate = candidates[i];
				Vector2 addedCentroid = CalculateCentroid(candidate.AddedCells);
				Vector2 expansionDirection = addedCentroid - clusterCentroid;
				if (expansionDirection.sqrMagnitude <= Mathf.Epsilon)
				{
					Vector2Int fallback = CorridorGenerator.ToVector(candidate.Direction);
					expansionDirection = new Vector2(fallback.x, fallback.y);
				}

				float alignment = Vector2.Dot(cluster.PreferredDirection, expansionDirection.normalized);
				float contactRatio = Mathf.Clamp01(
					candidate.SharedExistingEdges / (float)Math.Max(1, candidate.AddedCells.Count));
				float boundaryPreference = CalculateBoundaryPreference(grid, candidate.AddedCells);

				candidate.DirectionalComponent = cluster.DirectionalStrength * alignment;
				candidate.CompactnessComponent = 1.25f * cluster.CompactnessPreference * contactRatio;
				candidate.NeckResistanceComponent = 0.25f * contactRatio;
				candidate.BoundaryComponent = settings.BoundaryAttractionStrength * boundaryPreference;
				candidate.TotalScore = Mathf.Max(
					MinimumCandidateScore,
					1f +
					candidate.DirectionalComponent +
					candidate.CompactnessComponent +
					candidate.NeckResistanceComponent +
					candidate.BoundaryComponent);
			}
		}

		private static Vector2 CalculateCentroid(IReadOnlyList<Vector2Int> cells)
		{
			Vector2 total = Vector2.zero;
			for (int i = 0; i < cells.Count; i++)
			{
				total += new Vector2(cells[i].x, cells[i].y);
			}

			return cells.Count > 0 ? total / cells.Count : Vector2.zero;
		}

		private static float CalculateBoundaryPreference(
			FloorGrid grid,
			IReadOnlyList<Vector2Int> addedCells)
		{
			int boundaryCells = 0;
			float proximityTotal = 0f;
			float maximumNearestDistance = Mathf.Max(1f, (Mathf.Min(grid.Width, grid.Height) - 1) * 0.5f);

			for (int i = 0; i < addedCells.Count; i++)
			{
				Vector2Int cell = addedCells[i];
				int nearestBoundaryDistance = Math.Min(
					Math.Min(cell.x, grid.Width - 1 - cell.x),
					Math.Min(cell.y, grid.Height - 1 - cell.y));
				if (nearestBoundaryDistance == 0)
				{
					boundaryCells++;
				}

				proximityTotal += 1f - Mathf.Clamp01(nearestBoundaryDistance / maximumNearestDistance);
			}

			float boundaryRatio = boundaryCells / (float)addedCells.Count;
			float averageProximity = proximityTotal / addedCells.Count;
			return 0.5f * (boundaryRatio + averageProximity);
		}

		private static void Shuffle(List<GrowthPatchCandidate> candidates, Random random)
		{
			for (int i = candidates.Count - 1; i > 0; i--)
			{
				int swapIndex = random.Next(i + 1);
				GrowthPatchCandidate temporary = candidates[i];
				candidates[i] = candidates[swapIndex];
				candidates[swapIndex] = temporary;
			}
		}

		private readonly struct PatchBoundsKey : IEquatable<PatchBoundsKey>
		{
			private readonly int minX;
			private readonly int minY;
			private readonly int maxX;
			private readonly int maxY;

			private PatchBoundsKey(int minX, int minY, int maxX, int maxY)
			{
				this.minX = minX;
				this.minY = minY;
				this.maxX = maxX;
				this.maxY = maxY;
			}

			public static PatchBoundsKey FromCells(IReadOnlyList<Vector2Int> cells)
			{
				int minX = int.MaxValue;
				int minY = int.MaxValue;
				int maxX = int.MinValue;
				int maxY = int.MinValue;
				for (int i = 0; i < cells.Count; i++)
				{
					minX = Math.Min(minX, cells[i].x);
					minY = Math.Min(minY, cells[i].y);
					maxX = Math.Max(maxX, cells[i].x);
					maxY = Math.Max(maxY, cells[i].y);
				}

				return new PatchBoundsKey(minX, minY, maxX, maxY);
			}

			public bool Equals(PatchBoundsKey other)
			{
				return minX == other.minX && minY == other.minY && maxX == other.maxX && maxY == other.maxY;
			}

			public override bool Equals(object obj)
			{
				return obj is PatchBoundsKey && Equals((PatchBoundsKey)obj);
			}

			public override int GetHashCode()
			{
				unchecked
				{
					int hash = minX;
					hash = hash * 397 ^ minY;
					hash = hash * 397 ^ maxX;
					hash = hash * 397 ^ maxY;
					return hash;
				}
			}
		}
	}
}
