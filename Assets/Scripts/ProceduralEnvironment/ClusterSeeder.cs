using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Game3.ProceduralEnvironment
{
	/// <summary>
	/// Selects initial cluster positions and properties. It does not perform growth.
	/// </summary>
	public static class ClusterSeeder
	{
		public static ClusterSeedLayout Seed(
			FloorGrid grid,
			FloorGenerationConfig configuration,
			Random random)
		{
			return SeedInternal(grid, configuration, random, true, false);
		}

		public static ClusterSeedLayout SeedIntoAvailableCells(
			FloorGrid grid,
			FloorGenerationConfig configuration,
			Random random)
		{
			return SeedInternal(grid, configuration, random, false, true);
		}

		private static ClusterSeedLayout SeedInternal(
			FloorGrid grid,
			FloorGenerationConfig configuration,
			Random random,
			bool clearGrid,
			bool requireUnclaimedCells)
		{
			if (grid == null)
			{
				throw new ArgumentNullException(nameof(grid));
			}

			if (configuration == null)
			{
				throw new ArgumentNullException(nameof(configuration));
			}

			if (random == null)
			{
				throw new ArgumentNullException(nameof(random));
			}

			configuration.Validate();
			ValidateGridMatchesConfiguration(grid, configuration);
			if (clearGrid)
			{
				grid.Clear();
			}
			else if (requireUnclaimedCells)
			{
				EnsureOnlyUnclaimedOrCorridorCells(grid);
			}

			int[] componentIds = null;
			List<UnclaimedComponent> availableComponents = new List<UnclaimedComponent>();
			if (requireUnclaimedCells)
			{
				availableComponents = FindUnclaimedComponents(grid, out componentIds);
			}

			int desiredCapacity = Math.Max(configuration.TargetClusterCount, availableComponents.Count);
			int initialSeedCapacity = Math.Min(desiredCapacity, grid.Count);
			List<Vector2Int> seedPositions = new List<Vector2Int>(initialSeedCapacity);
			List<Vector2Int> cornerAnchorsPlaced = new List<Vector2Int>(4);
			bool[] componentsWithSeeds = new bool[availableComponents.Count];
			int separationOverrideCount = 0;
			int mandatoryComponentSeedCount = 0;
			bool cornerAnchoringAttempted =
				configuration.EnableCornerSeeding && configuration.TargetClusterCount >= 4;

			if (cornerAnchoringAttempted)
			{
				Vector2Int[] corners =
				{
					new Vector2Int(0, 0),
					new Vector2Int(grid.Width - 1, 0),
					new Vector2Int(0, grid.Height - 1),
					new Vector2Int(grid.Width - 1, grid.Height - 1)
				};

				for (int i = 0; i < corners.Length && seedPositions.Count < configuration.TargetClusterCount; i++)
				{
					Vector2Int anchorPosition;
					if (TryFindCornerAnchor(
						grid,
						corners[i],
						seedPositions,
						configuration.MinimumSeedSeparation,
						requireUnclaimedCells,
						componentIds,
						out anchorPosition))
					{
						separationOverrideCount += CountSeparationOverrides(
							anchorPosition,
							seedPositions,
							configuration.MinimumSeedSeparation,
							componentIds,
							grid.Width);
						seedPositions.Add(anchorPosition);
						MarkSeededComponent(anchorPosition, componentIds, componentsWithSeeds, grid.Width);
						cornerAnchorsPlaced.Add(anchorPosition);
					}
				}
			}

			for (int componentIndex = 0; componentIndex < availableComponents.Count; componentIndex++)
			{
				if (componentsWithSeeds[componentIndex])
				{
					continue;
				}

				Vector2Int mandatorySeed = FindGeometricCenterCell(availableComponents[componentIndex]);
				separationOverrideCount += CountSeparationOverrides(
					mandatorySeed,
					seedPositions,
					configuration.MinimumSeedSeparation,
					componentIds,
					grid.Width);
				seedPositions.Add(mandatorySeed);
				componentsWithSeeds[componentIndex] = true;
				mandatoryComponentSeedCount++;
			}

			int candidatesEvaluated = 0;
			if (seedPositions.Count < configuration.TargetClusterCount)
			{
				List<Vector2Int> candidates = BuildCandidates(grid, requireUnclaimedCells);
				Shuffle(candidates, random);

				for (int i = 0;
				     i < candidates.Count && seedPositions.Count < configuration.TargetClusterCount;
				     i++)
				{
					candidatesEvaluated++;
					Vector2Int candidate = candidates[i];
					if (CanPlace(
						candidate,
						seedPositions,
						configuration.MinimumSeedSeparation,
						componentIds,
						grid.Width))
					{
						separationOverrideCount += CountSeparationOverrides(
							candidate,
							seedPositions,
							configuration.MinimumSeedSeparation,
							componentIds,
							grid.Width);
						seedPositions.Add(candidate);
					}
				}
			}

			List<FloorCluster> clusters = CreateClusters(grid, configuration, random, seedPositions);
			SeedPlacementReport report = new SeedPlacementReport(
				configuration.TargetClusterCount,
				clusters.Count,
				candidatesEvaluated,
				cornerAnchoringAttempted,
				cornerAnchorsPlaced,
				BuildComponentSizes(availableComponents),
				mandatoryComponentSeedCount,
				separationOverrideCount);

			return new ClusterSeedLayout(grid, clusters, report);
		}

		private static List<Vector2Int> BuildCandidates(FloorGrid grid, bool requireUnclaimedCells)
		{
			List<Vector2Int> candidates = new List<Vector2Int>(grid.Count);
			for (int y = 0; y < grid.Height; y++)
			{
				for (int x = 0; x < grid.Width; x++)
				{
					Vector2Int coordinate = new Vector2Int(x, y);
					if (!requireUnclaimedCells || grid.GetCell(coordinate).Type == CellType.Unclaimed)
					{
						candidates.Add(coordinate);
					}
				}
			}

			return candidates;
		}

		private static bool TryFindCornerAnchor(
			FloorGrid grid,
			Vector2Int requestedCorner,
			List<Vector2Int> acceptedSeeds,
			int minimumSeparation,
			bool searchAvailableCells,
			int[] componentIds,
			out Vector2Int anchorPosition)
		{
			if (!searchAvailableCells)
			{
				anchorPosition = requestedCorner;
				return CanPlace(
					requestedCorner,
					acceptedSeeds,
					minimumSeparation,
					null,
					grid.Width);
			}

			List<Vector2Int> candidates = BuildCandidates(grid, true);
			candidates.Sort((first, second) =>
			{
				long firstDistance = SquaredDistance(first, requestedCorner);
				long secondDistance = SquaredDistance(second, requestedCorner);
				int distanceComparison = firstDistance.CompareTo(secondDistance);
				if (distanceComparison != 0)
				{
					return distanceComparison;
				}

				int yComparison = first.y.CompareTo(second.y);
				return yComparison != 0 ? yComparison : first.x.CompareTo(second.x);
			});

			for (int i = 0; i < candidates.Count; i++)
			{
				if (CanPlace(
					candidates[i],
					acceptedSeeds,
					minimumSeparation,
					componentIds,
					grid.Width))
				{
					anchorPosition = candidates[i];
					return true;
				}
			}

			anchorPosition = default(Vector2Int);
			return false;
		}

		private static long SquaredDistance(Vector2Int first, Vector2Int second)
		{
			long deltaX = (long)first.x - second.x;
			long deltaY = (long)first.y - second.y;
			return deltaX * deltaX + deltaY * deltaY;
		}

		private static void EnsureOnlyUnclaimedOrCorridorCells(FloorGrid grid)
		{
			foreach (GridCell cell in grid)
			{
				if (cell.Type != CellType.Unclaimed && cell.Type != CellType.Corridor)
				{
					throw new InvalidOperationException(
						"Occupancy-aware cluster seeding accepts only unclaimed and reserved corridor cells.");
				}
			}
		}

		private static void Shuffle(List<Vector2Int> candidates, Random random)
		{
			for (int i = candidates.Count - 1; i > 0; i--)
			{
				int swapIndex = random.Next(i + 1);
				Vector2Int temporary = candidates[i];
				candidates[i] = candidates[swapIndex];
				candidates[swapIndex] = temporary;
			}
		}

		private static bool CanPlace(
			Vector2Int candidate,
			List<Vector2Int> acceptedSeeds,
			int minimumSeparation,
			int[] componentIds,
			int gridWidth)
		{
			long minimumDistanceSquared = (long)minimumSeparation * minimumSeparation;
			int candidateComponent = GetComponentId(candidate, componentIds, gridWidth);

			for (int i = 0; i < acceptedSeeds.Count; i++)
			{
				Vector2Int existing = acceptedSeeds[i];
				if (candidate == existing)
				{
					return false;
				}

				if (componentIds != null &&
				    candidateComponent != GetComponentId(existing, componentIds, gridWidth))
				{
					continue;
				}

				long deltaX = (long)candidate.x - existing.x;
				long deltaY = (long)candidate.y - existing.y;
				long distanceSquared = deltaX * deltaX + deltaY * deltaY;
				if (distanceSquared < minimumDistanceSquared)
				{
					return false;
				}
			}

			return true;
		}

		private static int CountSeparationOverrides(
			Vector2Int candidate,
			IReadOnlyList<Vector2Int> acceptedSeeds,
			int minimumSeparation,
			int[] componentIds,
			int gridWidth)
		{
			if (componentIds == null || minimumSeparation <= 0)
			{
				return 0;
			}

			long minimumDistanceSquared = (long)minimumSeparation * minimumSeparation;
			int candidateIndex = candidate.x + candidate.y * gridWidth;
			if (candidateIndex < 0 || candidateIndex >= componentIds.Length)
			{
				return 0;
			}

			int candidateComponent = componentIds[candidateIndex];
			int overrides = 0;
			for (int i = 0; i < acceptedSeeds.Count; i++)
			{
				Vector2Int existing = acceptedSeeds[i];
				int existingIndex = existing.x + existing.y * gridWidth;
				if (existingIndex < 0 || existingIndex >= componentIds.Length ||
				    componentIds[existingIndex] == candidateComponent)
				{
					continue;
				}

				if (SquaredDistance(candidate, existing) < minimumDistanceSquared)
				{
					overrides++;
				}
			}

			return overrides;
		}

		private static int GetComponentId(Vector2Int coordinate, int[] componentIds, int gridWidth)
		{
			return componentIds == null ? -1 : componentIds[coordinate.x + coordinate.y * gridWidth];
		}

		private static List<UnclaimedComponent> FindUnclaimedComponents(
			FloorGrid grid,
			out int[] componentIds)
		{
			componentIds = new int[grid.Count];
			for (int i = 0; i < componentIds.Length; i++)
			{
				componentIds[i] = -1;
			}

			List<UnclaimedComponent> components = new List<UnclaimedComponent>();
			Queue<Vector2Int> queue = new Queue<Vector2Int>();
			for (int y = 0; y < grid.Height; y++)
			{
				for (int x = 0; x < grid.Width; x++)
				{
					Vector2Int start = new Vector2Int(x, y);
					int startIndex = x + y * grid.Width;
					if (componentIds[startIndex] >= 0 || grid.GetCell(start).Type != CellType.Unclaimed)
					{
						continue;
					}

					int componentId = components.Count;
					UnclaimedComponent component = new UnclaimedComponent();
					componentIds[startIndex] = componentId;
					queue.Enqueue(start);
					while (queue.Count > 0)
					{
						Vector2Int current = queue.Dequeue();
						component.Cells.Add(current);
						foreach (Vector2Int neighbor in grid.GetNeighbors(current))
						{
							int neighborIndex = neighbor.x + neighbor.y * grid.Width;
							if (componentIds[neighborIndex] < 0 &&
							    grid.GetCell(neighbor).Type == CellType.Unclaimed)
							{
								componentIds[neighborIndex] = componentId;
								queue.Enqueue(neighbor);
							}
						}
					}

					components.Add(component);
				}
			}

			return components;
		}

		private static Vector2Int FindGeometricCenterCell(UnclaimedComponent component)
		{
			long totalX = 0;
			long totalY = 0;
			for (int i = 0; i < component.Cells.Count; i++)
			{
				totalX += component.Cells[i].x;
				totalY += component.Cells[i].y;
			}

			Vector2Int best = component.Cells[0];
			double bestDistance = double.MaxValue;
			for (int i = 0; i < component.Cells.Count; i++)
			{
				Vector2Int candidate = component.Cells[i];
				double deltaX = candidate.x * (double)component.Cells.Count - totalX;
				double deltaY = candidate.y * (double)component.Cells.Count - totalY;
				double distance = deltaX * deltaX + deltaY * deltaY;
				if (distance < bestDistance ||
				    (Math.Abs(distance - bestDistance) <= double.Epsilon &&
				     (candidate.y < best.y || candidate.y == best.y && candidate.x < best.x)))
				{
					best = candidate;
					bestDistance = distance;
				}
			}

			return best;
		}

		private static void MarkSeededComponent(
			Vector2Int seed,
			int[] componentIds,
			bool[] componentsWithSeeds,
			int gridWidth)
		{
			if (componentIds == null)
			{
				return;
			}

			int componentId = GetComponentId(seed, componentIds, gridWidth);
			if (componentId >= 0)
			{
				componentsWithSeeds[componentId] = true;
			}
		}

		private static List<int> BuildComponentSizes(IReadOnlyList<UnclaimedComponent> components)
		{
			List<int> sizes = new List<int>(components.Count);
			for (int i = 0; i < components.Count; i++)
			{
				sizes.Add(components[i].Cells.Count);
			}

			return sizes;
		}

		private static List<FloorCluster> CreateClusters(
			FloorGrid grid,
			FloorGenerationConfig configuration,
			Random random,
			List<Vector2Int> seedPositions)
		{
			List<FloorCluster> clusters = new List<FloorCluster>(seedPositions.Count);
			for (int id = 0; id < seedPositions.Count; id++)
			{
				Vector2Int seedPosition = seedPositions[id];
				int targetArea = NextInclusive(
					random,
					configuration.MinimumTargetClusterArea,
					configuration.MaximumTargetClusterArea);
				float growthPriority = NextFloat(
					random,
					configuration.MinimumGrowthPriority,
					configuration.MaximumGrowthPriority);
				float angle = (float)(random.NextDouble() * Math.PI * 2.0);
				Vector2 preferredDirection = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
				float directionalStrength = NextFloat(
					random,
					configuration.MinimumDirectionalStrength,
					configuration.MaximumDirectionalStrength);
				float compactnessPreference = NextFloat(
					random,
					configuration.MinimumCompactnessPreference,
					configuration.MaximumCompactnessPreference);

				grid.SetCell(seedPosition, CellType.Cluster, id, -1);
				clusters.Add(new FloorCluster(
					id,
					seedPosition,
					targetArea,
					growthPriority,
					preferredDirection,
					directionalStrength,
					compactnessPreference));
			}

			return clusters;
		}

		private static int NextInclusive(Random random, int minimum, int maximum)
		{
			if (minimum == maximum)
			{
				return minimum;
			}

			long valueCount = (long)maximum - minimum + 1L;
			return minimum + (int)(random.NextDouble() * valueCount);
		}

		private static float NextFloat(Random random, float minimum, float maximum)
		{
			return minimum == maximum
				? minimum
				: minimum + (float)random.NextDouble() * (maximum - minimum);
		}

		private static void ValidateGridMatchesConfiguration(
			FloorGrid grid,
			FloorGenerationConfig configuration)
		{
			if (grid.Width != configuration.GridWidth ||
			    grid.Height != configuration.GridHeight ||
			    grid.CellSize != configuration.CellSize)
			{
				throw new ArgumentException("The supplied grid does not match the generation configuration.", nameof(grid));
			}
		}

		private sealed class UnclaimedComponent
		{
			public List<Vector2Int> Cells { get; } = new List<Vector2Int>();
		}
	}
}
