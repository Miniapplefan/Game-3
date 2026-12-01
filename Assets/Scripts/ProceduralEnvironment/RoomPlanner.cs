using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Game3.ProceduralEnvironment
{
	public static class RoomPlanner
	{
		private const double ScoreEpsilon = 0.000001;
		private static readonly int[] ShadeTieOrder = { 2, 0, 3, 1 };

		public static RoomPlanningLayout Plan(
			CompetitiveGrowthLayout completedLayout,
			FloorGenerationConfig configuration,
			Random random)
		{
			if (completedLayout == null)
			{
				throw new ArgumentNullException(nameof(completedLayout));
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
			ValidateCompletedLayout(completedLayout);

			List<FloorCluster> orderedClusters = new List<FloorCluster>(completedLayout.Clusters);
			orderedClusters.Sort((first, second) => first.Id.CompareTo(second.Id));
			List<ClusterRoomPlan> plans = new List<ClusterRoomPlan>(orderedClusters.Count);
			int nextRoomId = 0;
			for (int clusterIndex = 0; clusterIndex < orderedClusters.Count; clusterIndex++)
			{
				ClusterAnalysis analysis = AnalyzeCluster(completedLayout.Grid, orderedClusters[clusterIndex]);
				ClusterRoomPlan plan = BuildClusterPlan(
					completedLayout.Grid,
					orderedClusters[clusterIndex],
					analysis,
					configuration,
					random,
					ref nextRoomId);
				plans.Add(plan);
			}

			// Planning is intentionally transactional. Cluster-facing room views are not
			// replaced until every cluster has produced a complete, valid plan.
			for (int planIndex = 0; planIndex < plans.Count; planIndex++)
			{
				orderedClusters[planIndex].ReplacePlannedRooms(plans[planIndex].Rooms);
			}

			RoomPlanningReport report = new RoomPlanningReport(plans, 0);
			return new RoomPlanningLayout(completedLayout, plans, report);
		}

		private static void ValidateCompletedLayout(CompetitiveGrowthLayout layout)
		{
			if (layout.GrowthReport.Phase != ClusterGrowthPhase.Completed ||
			    layout.GrowthReport.UnclaimedCells != 0)
			{
				throw new InvalidOperationException(
					"Room planning requires a completed competitive-growth layout with no unclaimed cells.");
			}

			Dictionary<int, FloorCluster> clustersById = new Dictionary<int, FloorCluster>();
			Dictionary<int, int> gridCellCounts = new Dictionary<int, int>();
			for (int clusterIndex = 0; clusterIndex < layout.Clusters.Count; clusterIndex++)
			{
				FloorCluster cluster = layout.Clusters[clusterIndex];
				if (clustersById.ContainsKey(cluster.Id))
				{
					throw new InvalidOperationException($"Completed layout contains duplicate cluster ID {cluster.Id}.");
				}

				clustersById.Add(cluster.Id, cluster);
				gridCellCounts.Add(cluster.Id, 0);
			}

			foreach (GridCell cell in layout.Grid)
			{
				switch (cell.Type)
				{
					case CellType.Corridor:
						if (cell.ClusterId != -1 || cell.RoomId != -1)
						{
							throw new InvalidOperationException(
								$"Corridor cell {cell.Coordinate} contains ownership IDs.");
						}
						break;

					case CellType.Cluster:
						if (cell.RoomId != -1 || !clustersById.ContainsKey(cell.ClusterId))
						{
							throw new InvalidOperationException(
								$"Cluster cell {cell.Coordinate} has invalid ownership.");
						}

						gridCellCounts[cell.ClusterId]++;
						break;

					default:
						throw new InvalidOperationException(
							$"Room planning cannot consume {cell.Type} cell {cell.Coordinate}. " +
							"Every production cell must already be either Corridor or Cluster.");
				}
			}

			for (int clusterIndex = 0; clusterIndex < layout.Clusters.Count; clusterIndex++)
			{
				FloorCluster cluster = layout.Clusters[clusterIndex];
				if (gridCellCounts[cluster.Id] != cluster.OwnedCells.Count)
				{
					throw new InvalidOperationException(
						$"Cluster {cluster.Id} owns {cluster.OwnedCells.Count} recorded cells but the grid contains " +
						$"{gridCellCounts[cluster.Id]} cells with that owner.");
				}
			}
		}

		private static ClusterAnalysis AnalyzeCluster(FloorGrid grid, FloorCluster cluster)
		{
			if (cluster.OwnedCells.Count == 0)
			{
				throw new InvalidOperationException($"Cluster {cluster.Id} has no owned cells.");
			}

			List<Vector2Int> cells = new List<Vector2Int>(cluster.OwnedCells);
			cells.Sort(CompareCoordinates);
			HashSet<Vector2Int> cellSet = new HashSet<Vector2Int>();
			int minimumX = int.MaxValue;
			int minimumY = int.MaxValue;
			int maximumX = int.MinValue;
			int maximumY = int.MinValue;
			long sumX = 0;
			long sumY = 0;
			for (int cellIndex = 0; cellIndex < cells.Count; cellIndex++)
			{
				Vector2Int coordinate = cells[cellIndex];
				if (!cellSet.Add(coordinate))
				{
					throw new InvalidOperationException(
						$"Cluster {cluster.Id} records owned cell {coordinate} more than once.");
				}

				if (!grid.IsInBounds(coordinate))
				{
					throw new InvalidOperationException(
						$"Cluster {cluster.Id} records out-of-bounds cell {coordinate}.");
				}

				GridCell gridCell = grid.GetCell(coordinate);
				if (gridCell.Type != CellType.Cluster || gridCell.ClusterId != cluster.Id || gridCell.RoomId != -1)
				{
					throw new InvalidOperationException(
						$"Cluster {cluster.Id} ownership disagrees with grid cell {coordinate}.");
				}

				minimumX = Math.Min(minimumX, coordinate.x);
				minimumY = Math.Min(minimumY, coordinate.y);
				maximumX = Math.Max(maximumX, coordinate.x);
				maximumY = Math.Max(maximumY, coordinate.y);
				sumX += coordinate.x;
				sumY += coordinate.y;
			}

			EnsureConnected(cluster.Id, cells[0], cellSet);
			List<Vector2Int> boundaryCells = FindBoundaryCells(grid, cellSet, cells);
			int[] interiorDepth = CalculateInteriorDepth(grid, cellSet, boundaryCells);
			int maximumInteriorDepth = 0;
			for (int cellIndex = 0; cellIndex < cells.Count; cellIndex++)
			{
				maximumInteriorDepth = Math.Max(
					maximumInteriorDepth,
					interiorDepth[ToIndex(grid, cells[cellIndex])]);
			}

			return new ClusterAnalysis
			{
				Cells = cells,
				CellSet = cellSet,
				Bounds = new RectInt(
					minimumX,
					minimumY,
					maximumX - minimumX + 1,
					maximumY - minimumY + 1),
				Centroid = new Vector2(sumX / (float)cells.Count, sumY / (float)cells.Count),
				BoundaryCellCount = boundaryCells.Count,
				InteriorDepth = interiorDepth,
				MaximumInteriorDepth = maximumInteriorDepth
			};
		}

		private static ClusterRoomPlan BuildClusterPlan(
			FloorGrid grid,
			FloorCluster cluster,
			ClusterAnalysis analysis,
			FloorGenerationConfig configuration,
			Random random,
			ref int nextRoomId)
		{
			List<string> warnings = new List<string>();
			float multiplier = Mathf.Lerp(
				configuration.MinimumClusterRoomSizeMultiplier,
				configuration.MaximumClusterRoomSizeMultiplier,
				(float)random.NextDouble());
			int roomCount = DetermineRoomCount(cluster.CurrentArea, multiplier, configuration, warnings);
			int[] targetAreas = AllocateTargetAreas(
				cluster.CurrentArea,
				roomCount,
				configuration,
				random);
			int preferredSpacing = Math.Max(
				1,
				(int)Math.Floor(Math.Sqrt(cluster.CurrentArea / (double)roomCount)));
			List<RoomSlot> slots = BuildRoomSlots(
				grid,
				analysis,
				targetAreas,
				preferredSpacing,
				random,
				warnings);
			AssignShades(grid, analysis.CellSet, slots);

			List<PlannedRoom> rooms = new List<PlannedRoom>(slots.Count);
			int minimumSeparation = slots.Count > 1 ? int.MaxValue : 0;
			for (int slotIndex = 0; slotIndex < slots.Count; slotIndex++)
			{
				RoomSlot slot = slots[slotIndex];
				rooms.Add(new PlannedRoom(
					nextRoomId++,
					cluster.Id,
					slot.Seed,
					slot.TargetArea,
					slot.ShadeIndex));
				if (slotIndex > 0)
				{
					minimumSeparation = Math.Min(minimumSeparation, slot.NearestSeedDistance);
				}
			}

			int targetAreaSum = 0;
			for (int roomIndex = 0; roomIndex < rooms.Count; roomIndex++)
			{
				targetAreaSum += rooms[roomIndex].TargetArea;
			}

			if (targetAreaSum != cluster.CurrentArea)
			{
				throw new InvalidOperationException(
					$"Cluster {cluster.Id} room targets total {targetAreaSum}, expected {cluster.CurrentArea}.");
			}

			return new ClusterRoomPlan(
				cluster.Id,
				cluster.CurrentArea,
				analysis.Bounds,
				analysis.Centroid,
				analysis.BoundaryCellCount,
				multiplier,
				preferredSpacing,
				minimumSeparation,
				rooms,
				warnings);
		}

		private static int DetermineRoomCount(
			int clusterArea,
			float multiplier,
			FloorGenerationConfig configuration,
			ICollection<string> warnings)
		{
			if (clusterArea < configuration.MinimumRoomArea)
			{
				warnings.Add(
					$"Area {clusterArea} is below the configured minimum room area " +
					$"{configuration.MinimumRoomArea}; planned as one undersized room.");
				return 1;
			}

			int minimumFeasibleCount = DivideRoundUp(clusterArea, configuration.MaximumRoomArea);
			int maximumFeasibleCount = clusterArea / configuration.MinimumRoomArea;
			if (minimumFeasibleCount > maximumFeasibleCount)
			{
				throw new InvalidOperationException(
					$"Area {clusterArea} cannot be divided within the configured room-area bounds.");
			}

			double effectiveReferenceArea = configuration.ReferenceRoomArea * (double)multiplier;
			int preferredCount = Math.Max(
				1,
				(int)Math.Floor(clusterArea / effectiveReferenceArea + 0.5d));
			return Math.Max(minimumFeasibleCount, Math.Min(maximumFeasibleCount, preferredCount));
		}

		private static int[] AllocateTargetAreas(
			int clusterArea,
			int roomCount,
			FloorGenerationConfig configuration,
			Random random)
		{
			if (roomCount == 1)
			{
				return new[] { clusterArea };
			}

			int lowerBound = configuration.MinimumRoomArea;
			int upperBound = configuration.MaximumRoomArea;
			double[] weights = new double[roomCount];
			double[] values = new double[roomCount];
			bool[] active = new bool[roomCount];
			for (int roomIndex = 0; roomIndex < roomCount; roomIndex++)
			{
				double signedVariation = random.NextDouble() * 2d - 1d;
				weights[roomIndex] = Math.Max(
					0.0001d,
					1d + configuration.RoomAreaVariationStrength * signedVariation);
				values[roomIndex] = lowerBound;
				active[roomIndex] = true;
			}

			double remaining = clusterArea - roomCount * (double)lowerBound;
			while (remaining > ScoreEpsilon)
			{
				double activeWeight = 0d;
				for (int roomIndex = 0; roomIndex < roomCount; roomIndex++)
				{
					if (active[roomIndex])
					{
						activeWeight += weights[roomIndex];
					}
				}

				if (activeWeight <= 0d)
				{
					throw new InvalidOperationException("Room-area water filling exhausted its available capacity.");
				}

				bool cappedAnyRoom = false;
				for (int roomIndex = 0; roomIndex < roomCount; roomIndex++)
				{
					if (!active[roomIndex])
					{
						continue;
					}

					double capacity = upperBound - values[roomIndex];
					double share = remaining * weights[roomIndex] / activeWeight;
					if (share >= capacity - ScoreEpsilon)
					{
						values[roomIndex] += capacity;
						remaining -= capacity;
						active[roomIndex] = false;
						cappedAnyRoom = true;
					}
				}

				if (cappedAnyRoom)
				{
					continue;
				}

				for (int roomIndex = 0; roomIndex < roomCount; roomIndex++)
				{
					if (active[roomIndex])
					{
						values[roomIndex] += remaining * weights[roomIndex] / activeWeight;
					}
				}

				remaining = 0d;
			}

			int[] result = new int[roomCount];
			List<FractionalRemainder> remainders = new List<FractionalRemainder>(roomCount);
			int assignedArea = 0;
			for (int roomIndex = 0; roomIndex < roomCount; roomIndex++)
			{
				result[roomIndex] = (int)Math.Floor(values[roomIndex]);
				assignedArea += result[roomIndex];
				remainders.Add(new FractionalRemainder
				{
					Index = roomIndex,
					Fraction = values[roomIndex] - Math.Floor(values[roomIndex]),
					TieBreak = random.NextDouble()
				});
			}

			remainders.Sort((first, second) =>
			{
				int fractionComparison = second.Fraction.CompareTo(first.Fraction);
				return fractionComparison != 0
					? fractionComparison
					: second.TieBreak.CompareTo(first.TieBreak);
			});
			int cellsToDistribute = clusterArea - assignedArea;
			while (cellsToDistribute > 0)
			{
				bool distributed = false;
				for (int remainderIndex = 0;
				     remainderIndex < remainders.Count && cellsToDistribute > 0;
				     remainderIndex++)
				{
					int roomIndex = remainders[remainderIndex].Index;
					if (result[roomIndex] >= upperBound)
					{
						continue;
					}

					result[roomIndex]++;
					cellsToDistribute--;
					distributed = true;
				}

				if (!distributed)
				{
					throw new InvalidOperationException("Unable to distribute the complete cluster area among rooms.");
				}
			}

			EnsureVisibleVariation(result, weights, lowerBound, upperBound, configuration.RoomAreaVariationStrength);
			return result;
		}

		private static void EnsureVisibleVariation(
			int[] areas,
			double[] weights,
			int lowerBound,
			int upperBound,
			float variationStrength)
		{
			if (areas.Length < 2 || variationStrength <= 0f)
			{
				return;
			}

			bool allEqual = true;
			for (int areaIndex = 1; areaIndex < areas.Length; areaIndex++)
			{
				if (areas[areaIndex] != areas[0])
				{
					allEqual = false;
					break;
				}
			}

			if (!allEqual)
			{
				return;
			}

			int receiver = -1;
			int donor = -1;
			for (int areaIndex = 0; areaIndex < areas.Length; areaIndex++)
			{
				if (areas[areaIndex] < upperBound &&
				    (receiver < 0 || weights[areaIndex] > weights[receiver]))
				{
					receiver = areaIndex;
				}

				if (areas[areaIndex] > lowerBound &&
				    (donor < 0 || weights[areaIndex] < weights[donor]))
				{
					donor = areaIndex;
				}
			}

			if (receiver >= 0 && donor >= 0 && receiver != donor)
			{
				areas[receiver]++;
				areas[donor]--;
			}
		}

		private static List<RoomSlot> BuildRoomSlots(
			FloorGrid grid,
			ClusterAnalysis analysis,
			IReadOnlyList<int> targetAreas,
			int preferredSpacing,
			Random random,
			ICollection<string> warnings)
		{
			List<RoomSlot> slots = new List<RoomSlot>(targetAreas.Count);
			for (int areaIndex = 0; areaIndex < targetAreas.Count; areaIndex++)
			{
				slots.Add(new RoomSlot
				{
					OriginalIndex = areaIndex,
					TargetArea = targetAreas[areaIndex],
					NearestSeedDistance = 0
				});
			}

			slots.Sort((first, second) =>
			{
				int areaComparison = second.TargetArea.CompareTo(first.TargetArea);
				return areaComparison != 0
					? areaComparison
					: first.OriginalIndex.CompareTo(second.OriginalIndex);
			});

			HashSet<Vector2Int> selectedSeeds = new HashSet<Vector2Int>();
			int[] minimumSeedDistances = new int[grid.Count];
			for (int index = 0; index < minimumSeedDistances.Length; index++)
			{
				minimumSeedDistances[index] = int.MaxValue;
			}

			int closePlacementCount = 0;
			for (int slotIndex = 0; slotIndex < slots.Count; slotIndex++)
			{
				Vector2Int seed;
				if (slotIndex == 0)
				{
					seed = SelectFirstSeed(grid, analysis, random);
				}
				else
				{
					seed = SelectLaterSeed(
						grid,
						analysis,
						selectedSeeds,
						minimumSeedDistances,
						preferredSpacing,
						random);
					slots[slotIndex].NearestSeedDistance = minimumSeedDistances[ToIndex(grid, seed)];
					if (slots[slotIndex].NearestSeedDistance < preferredSpacing * 0.5f)
					{
						closePlacementCount++;
					}
				}

				if (!selectedSeeds.Add(seed))
				{
					throw new InvalidOperationException($"Room seed {seed} was selected more than once.");
				}

				slots[slotIndex].Seed = seed;
				int[] distancesFromNewSeed = CalculateDistances(grid, analysis.CellSet, seed);
				for (int cellIndex = 0; cellIndex < analysis.Cells.Count; cellIndex++)
				{
					int gridIndex = ToIndex(grid, analysis.Cells[cellIndex]);
					int distance = distancesFromNewSeed[gridIndex];
					if (distance < 0)
					{
						throw new InvalidOperationException("Connected cluster contains an unreachable cell.");
					}

					minimumSeedDistances[gridIndex] = Math.Min(minimumSeedDistances[gridIndex], distance);
				}
			}

			if (closePlacementCount > 0)
			{
				warnings.Add(
					$"{closePlacementCount} room seed placement(s) fell below half the preferred " +
					$"spacing of {preferredSpacing} cells.");
			}

			return slots;
		}

		private static Vector2Int SelectFirstSeed(
			FloorGrid grid,
			ClusterAnalysis analysis,
			Random random)
		{
			int bestDepth = int.MinValue;
			double bestCentroidDistance = double.MaxValue;
			List<Vector2Int> bestCandidates = new List<Vector2Int>();
			for (int cellIndex = 0; cellIndex < analysis.Cells.Count; cellIndex++)
			{
				Vector2Int cell = analysis.Cells[cellIndex];
				int depth = analysis.InteriorDepth[ToIndex(grid, cell)];
				double deltaX = cell.x - analysis.Centroid.x;
				double deltaY = cell.y - analysis.Centroid.y;
				double centroidDistance = deltaX * deltaX + deltaY * deltaY;
				if (depth > bestDepth ||
				    (depth == bestDepth && centroidDistance < bestCentroidDistance - ScoreEpsilon))
				{
					bestDepth = depth;
					bestCentroidDistance = centroidDistance;
					bestCandidates.Clear();
					bestCandidates.Add(cell);
				}
				else if (depth == bestDepth &&
				         Math.Abs(centroidDistance - bestCentroidDistance) <= ScoreEpsilon)
				{
					bestCandidates.Add(cell);
				}
			}

			return bestCandidates[random.Next(bestCandidates.Count)];
		}

		private static Vector2Int SelectLaterSeed(
			FloorGrid grid,
			ClusterAnalysis analysis,
			ISet<Vector2Int> selectedSeeds,
			IReadOnlyList<int> minimumSeedDistances,
			int preferredSpacing,
			Random random)
		{
			double bestScore = double.MinValue;
			List<Vector2Int> bestCandidates = new List<Vector2Int>();
			for (int cellIndex = 0; cellIndex < analysis.Cells.Count; cellIndex++)
			{
				Vector2Int cell = analysis.Cells[cellIndex];
				if (selectedSeeds.Contains(cell))
				{
					continue;
				}

				int gridIndex = ToIndex(grid, cell);
				int distance = minimumSeedDistances[gridIndex];
				if (distance == int.MaxValue)
				{
					throw new InvalidOperationException("Seed distance was not initialized for a connected cluster cell.");
				}

				double normalizedDistance = Math.Min(1d, distance / (double)preferredSpacing);
				double normalizedInterior = analysis.MaximumInteriorDepth > 0
					? analysis.InteriorDepth[gridIndex] / (double)analysis.MaximumInteriorDepth
					: 0d;
				double score = 0.8d * normalizedDistance + 0.2d * normalizedInterior;
				if (score > bestScore + ScoreEpsilon)
				{
					bestScore = score;
					bestCandidates.Clear();
					bestCandidates.Add(cell);
				}
				else if (Math.Abs(score - bestScore) <= ScoreEpsilon)
				{
					bestCandidates.Add(cell);
				}
			}

			if (bestCandidates.Count == 0)
			{
				throw new InvalidOperationException("No unique cluster cell remained for a room seed.");
			}

			return bestCandidates[random.Next(bestCandidates.Count)];
		}

		private static void AssignShades(
			FloorGrid grid,
			ISet<Vector2Int> clusterCells,
			IList<RoomSlot> slots)
		{
			int[] usage = new int[4];
			for (int slotIndex = 0; slotIndex < slots.Count; slotIndex++)
			{
				int nearestShade = -1;
				if (slotIndex > 0)
				{
					int[] distances = CalculateDistances(grid, clusterCells, slots[slotIndex].Seed);
					int nearestDistance = int.MaxValue;
					for (int previousIndex = 0; previousIndex < slotIndex; previousIndex++)
					{
						int distance = distances[ToIndex(grid, slots[previousIndex].Seed)];
						if (distance < nearestDistance)
						{
							nearestDistance = distance;
							nearestShade = slots[previousIndex].ShadeIndex;
						}
					}
				}

				int minimumUsage = int.MaxValue;
				for (int shadeIndex = 0; shadeIndex < usage.Length; shadeIndex++)
				{
					minimumUsage = Math.Min(minimumUsage, usage[shadeIndex]);
				}

				int selectedShade = -1;
				for (int orderIndex = 0; orderIndex < ShadeTieOrder.Length; orderIndex++)
				{
					int shade = ShadeTieOrder[orderIndex];
					if (usage[shade] == minimumUsage && shade != nearestShade)
					{
						selectedShade = shade;
						break;
					}
				}

				if (selectedShade < 0)
				{
					for (int orderIndex = 0; orderIndex < ShadeTieOrder.Length; orderIndex++)
					{
						int shade = ShadeTieOrder[orderIndex];
						if (usage[shade] == minimumUsage)
						{
							selectedShade = shade;
							break;
						}
					}
				}

				slots[slotIndex].ShadeIndex = selectedShade;
				usage[selectedShade]++;
			}
		}

		private static void EnsureConnected(
			int clusterId,
			Vector2Int start,
			ISet<Vector2Int> cells)
		{
			HashSet<Vector2Int> visited = new HashSet<Vector2Int> { start };
			Queue<Vector2Int> queue = new Queue<Vector2Int>();
			queue.Enqueue(start);
			while (queue.Count > 0)
			{
				Vector2Int current = queue.Dequeue();
				EnqueueOwnedNeighbor(current + Vector2Int.up, cells, visited, queue);
				EnqueueOwnedNeighbor(current + Vector2Int.right, cells, visited, queue);
				EnqueueOwnedNeighbor(current + Vector2Int.down, cells, visited, queue);
				EnqueueOwnedNeighbor(current + Vector2Int.left, cells, visited, queue);
			}

			if (visited.Count != cells.Count)
			{
				throw new InvalidOperationException(
					$"Cluster {clusterId} is disconnected ({visited.Count} of {cells.Count} cells reachable).");
			}
		}

		private static void EnqueueOwnedNeighbor(
			Vector2Int neighbor,
			ISet<Vector2Int> cells,
			ISet<Vector2Int> visited,
			Queue<Vector2Int> queue)
		{
			if (cells.Contains(neighbor) && visited.Add(neighbor))
			{
				queue.Enqueue(neighbor);
			}
		}

		private static List<Vector2Int> FindBoundaryCells(
			FloorGrid grid,
			ISet<Vector2Int> cellSet,
			IReadOnlyList<Vector2Int> cells)
		{
			List<Vector2Int> result = new List<Vector2Int>();
			for (int cellIndex = 0; cellIndex < cells.Count; cellIndex++)
			{
				Vector2Int cell = cells[cellIndex];
				if (!grid.IsInBounds(cell + Vector2Int.up) || !cellSet.Contains(cell + Vector2Int.up) ||
				    !grid.IsInBounds(cell + Vector2Int.right) || !cellSet.Contains(cell + Vector2Int.right) ||
				    !grid.IsInBounds(cell + Vector2Int.down) || !cellSet.Contains(cell + Vector2Int.down) ||
				    !grid.IsInBounds(cell + Vector2Int.left) || !cellSet.Contains(cell + Vector2Int.left))
				{
					result.Add(cell);
				}
			}

			return result;
		}

		private static int[] CalculateInteriorDepth(
			FloorGrid grid,
			ISet<Vector2Int> clusterCells,
			IReadOnlyList<Vector2Int> boundaryCells)
		{
			int[] depths = new int[grid.Count];
			for (int index = 0; index < depths.Length; index++)
			{
				depths[index] = -1;
			}

			Queue<Vector2Int> queue = new Queue<Vector2Int>();
			for (int boundaryIndex = 0; boundaryIndex < boundaryCells.Count; boundaryIndex++)
			{
				Vector2Int boundary = boundaryCells[boundaryIndex];
				depths[ToIndex(grid, boundary)] = 0;
				queue.Enqueue(boundary);
			}

			while (queue.Count > 0)
			{
				Vector2Int current = queue.Dequeue();
				int nextDepth = depths[ToIndex(grid, current)] + 1;
				SetDepthAndEnqueue(grid, current + Vector2Int.up, nextDepth, clusterCells, depths, queue);
				SetDepthAndEnqueue(grid, current + Vector2Int.right, nextDepth, clusterCells, depths, queue);
				SetDepthAndEnqueue(grid, current + Vector2Int.down, nextDepth, clusterCells, depths, queue);
				SetDepthAndEnqueue(grid, current + Vector2Int.left, nextDepth, clusterCells, depths, queue);
			}

			return depths;
		}

		private static void SetDepthAndEnqueue(
			FloorGrid grid,
			Vector2Int coordinate,
			int depth,
			ISet<Vector2Int> clusterCells,
			IList<int> depths,
			Queue<Vector2Int> queue)
		{
			if (!grid.IsInBounds(coordinate) || !clusterCells.Contains(coordinate))
			{
				return;
			}

			int index = ToIndex(grid, coordinate);
			if (depths[index] >= 0)
			{
				return;
			}

			depths[index] = depth;
			queue.Enqueue(coordinate);
		}

		private static int[] CalculateDistances(
			FloorGrid grid,
			ISet<Vector2Int> clusterCells,
			Vector2Int start)
		{
			int[] distances = new int[grid.Count];
			for (int index = 0; index < distances.Length; index++)
			{
				distances[index] = -1;
			}

			Queue<Vector2Int> queue = new Queue<Vector2Int>();
			distances[ToIndex(grid, start)] = 0;
			queue.Enqueue(start);
			while (queue.Count > 0)
			{
				Vector2Int current = queue.Dequeue();
				int nextDistance = distances[ToIndex(grid, current)] + 1;
				SetDistanceAndEnqueue(grid, current + Vector2Int.up, nextDistance, clusterCells, distances, queue);
				SetDistanceAndEnqueue(grid, current + Vector2Int.right, nextDistance, clusterCells, distances, queue);
				SetDistanceAndEnqueue(grid, current + Vector2Int.down, nextDistance, clusterCells, distances, queue);
				SetDistanceAndEnqueue(grid, current + Vector2Int.left, nextDistance, clusterCells, distances, queue);
			}

			return distances;
		}

		private static void SetDistanceAndEnqueue(
			FloorGrid grid,
			Vector2Int coordinate,
			int distance,
			ISet<Vector2Int> clusterCells,
			IList<int> distances,
			Queue<Vector2Int> queue)
		{
			if (!grid.IsInBounds(coordinate) || !clusterCells.Contains(coordinate))
			{
				return;
			}

			int index = ToIndex(grid, coordinate);
			if (distances[index] >= 0)
			{
				return;
			}

			distances[index] = distance;
			queue.Enqueue(coordinate);
		}

		private static int CompareCoordinates(Vector2Int first, Vector2Int second)
		{
			int rowComparison = first.y.CompareTo(second.y);
			return rowComparison != 0 ? rowComparison : first.x.CompareTo(second.x);
		}

		private static int ToIndex(FloorGrid grid, Vector2Int coordinate)
		{
			return coordinate.x + coordinate.y * grid.Width;
		}

		private static int DivideRoundUp(int value, int divisor)
		{
			return (int)(((long)value + divisor - 1L) / divisor);
		}

		private sealed class ClusterAnalysis
		{
			public List<Vector2Int> Cells;
			public HashSet<Vector2Int> CellSet;
			public RectInt Bounds;
			public Vector2 Centroid;
			public int BoundaryCellCount;
			public int[] InteriorDepth;
			public int MaximumInteriorDepth;
		}

		private sealed class RoomSlot
		{
			public int OriginalIndex;
			public int TargetArea;
			public Vector2Int Seed;
			public int NearestSeedDistance;
			public int ShadeIndex;
		}

		private struct FractionalRemainder
		{
			public int Index;
			public double Fraction;
			public double TieBreak;
		}
	}
}
