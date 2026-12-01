using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	internal static class RoomGrowthDiagnostics
	{
		private static readonly CardinalDirection[] Directions =
		{
			CardinalDirection.North,
			CardinalDirection.East,
			CardinalDirection.South,
			CardinalDirection.West
		};

		public static RoomGrowthReport Build(
			FloorGrid grid,
			IReadOnlyList<FloorRoom> rooms,
			IReadOnlyDictionary<int, List<Vector2Int>> footprintsByCluster,
			IReadOnlyDictionary<int, string> clusterFailureReasons,
			RoomGrowthPhase phase,
			int ordinaryGrowthIterations,
			int successfulExpansions,
			int cleanupClaims,
			bool safetyLimitReached,
			string failureReason,
			RoomGrowthRejectionSummary rejections,
			RoomGrowthSettings settings,
			bool requestedComplete)
		{
			Dictionary<int, FloorRoom> roomsById = new Dictionary<int, FloorRoom>();
			Dictionary<int, List<FloorRoom>> roomsByCluster = new Dictionary<int, List<FloorRoom>>();
			List<RoomGrowthMetrics> roomMetrics = new List<RoomGrowthMetrics>(rooms.Count);
			bool allRoomsConnected = true;
			for (int roomIndex = 0; roomIndex < rooms.Count; roomIndex++)
			{
				FloorRoom room = rooms[roomIndex];
				roomsById.Add(room.Id, room);
				List<FloorRoom> clusterRooms;
				if (!roomsByCluster.TryGetValue(room.ClusterId, out clusterRooms))
				{
					clusterRooms = new List<FloorRoom>();
					roomsByCluster.Add(room.ClusterId, clusterRooms);
				}

				clusterRooms.Add(room);
				RoomGrowthMetrics metrics = BuildRoomMetrics(room, settings);
				roomMetrics.Add(metrics);
				allRoomsConnected &= metrics.IsConnected;
			}

			roomMetrics.Sort((first, second) => first.RoomId.CompareTo(second.RoomId));
			List<ClusterSubdivisionMetrics> clusterMetrics = new List<ClusterSubdivisionMetrics>();
			bool allClustersCovered = true;
			foreach (KeyValuePair<int, List<Vector2Int>> footprintPair in footprintsByCluster)
			{
				int clusterId = footprintPair.Key;
				List<FloorRoom> clusterRooms;
				if (!roomsByCluster.TryGetValue(clusterId, out clusterRooms))
				{
					clusterRooms = new List<FloorRoom>();
				}

				int assignedArea = 0;
				int clusterCleanupClaims = 0;
				for (int roomIndex = 0; roomIndex < clusterRooms.Count; roomIndex++)
				{
					assignedArea += clusterRooms[roomIndex].CurrentArea;
					clusterCleanupClaims += clusterRooms[roomIndex].CleanupClaims;
				}

				bool coverageComplete = assignedArea == footprintPair.Value.Count &&
				                        IsFootprintFullyAssigned(grid, clusterId, footprintPair.Value, roomsById);
				allClustersCovered &= coverageComplete;
				string clusterFailure;
				clusterFailureReasons.TryGetValue(clusterId, out clusterFailure);
				clusterMetrics.Add(new ClusterSubdivisionMetrics(
					clusterId,
					clusterRooms.Count,
					footprintPair.Value.Count,
					assignedArea,
					clusterCleanupClaims,
					coverageComplete,
					clusterFailure));
			}

			clusterMetrics.Sort((first, second) => first.ClusterId.CompareTo(second.ClusterId));
			List<RoomSharedBoundary> roomBoundaries;
			List<RoomCorridorBoundary> corridorBoundaries;
			BuildBoundaryDiagnostics(
				grid,
				roomsById,
				out roomBoundaries,
				out corridorBoundaries);
			bool isComplete = requestedComplete && allClustersCovered && allRoomsConnected;
			string effectiveFailureReason = failureReason ?? string.Empty;
			if (requestedComplete && !isComplete && string.IsNullOrEmpty(effectiveFailureReason))
			{
				effectiveFailureReason = "Completed room growth did not satisfy coverage or connectivity invariants.";
			}

			return new RoomGrowthReport(
				phase,
				ordinaryGrowthIterations,
				successfulExpansions,
				cleanupClaims,
				safetyLimitReached,
				isComplete,
				effectiveFailureReason,
				rejections,
				roomMetrics,
				clusterMetrics,
				roomBoundaries,
				corridorBoundaries);
		}

		private static RoomGrowthMetrics BuildRoomMetrics(
			FloorRoom room,
			RoomGrowthSettings settings)
		{
			RectInt bounds = CalculateBounds(room.OwnedCells);
			bool connected = IsConnected(room.OwnedCells);
			int projections = CountOneCellProjections(room);
			float aspectRatio = bounds.width > 0 && bounds.height > 0
				? Math.Max(bounds.width, bounds.height) / (float)Math.Min(bounds.width, bounds.height)
				: 0f;
			float fillRatio = bounds.width > 0 && bounds.height > 0
				? room.CurrentArea / (float)(bounds.width * bounds.height)
				: 0f;
			List<string> warnings = new List<string>();
			if (!connected)
			{
				warnings.Add("Room footprint is not four-connected.");
			}

			if (projections > 0)
			{
				warnings.Add($"Room contains {projections} one-cell projection(s).");
			}

			if (aspectRatio >= 4f)
			{
				warnings.Add($"Bounding aspect ratio is elongated at {aspectRatio:0.##}:1.");
			}

			if (fillRatio < 0.35f)
			{
				warnings.Add($"Room occupies only {fillRatio * 100f:0.##}% of its bounding box.");
			}

			float targetDeviation = Math.Abs(room.CurrentArea - room.TargetArea) /
			                        (float)Math.Max(1, room.TargetArea);
			if (targetDeviation > 0.5f)
			{
				warnings.Add("Actual area differs from the planned target by more than 50%.");
			}

			if (room.CurrentArea < settings.MinimumRoomArea)
			{
				warnings.Add($"Actual area is below the configured minimum of {settings.MinimumRoomArea}.");
			}

			if (room.CurrentArea > settings.MaximumRoomArea)
			{
				warnings.Add($"Actual area exceeds the configured maximum of {settings.MaximumRoomArea}.");
			}

			return new RoomGrowthMetrics(
				room,
				bounds,
				connected,
				projections,
				aspectRatio,
				fillRatio,
				warnings);
		}

		private static bool IsFootprintFullyAssigned(
			FloorGrid grid,
			int clusterId,
			IReadOnlyList<Vector2Int> footprint,
			IReadOnlyDictionary<int, FloorRoom> roomsById)
		{
			for (int cellIndex = 0; cellIndex < footprint.Count; cellIndex++)
			{
				GridCell cell = grid.GetCell(footprint[cellIndex]);
				FloorRoom room;
				if (cell.Type != CellType.Room || cell.ClusterId != clusterId ||
				    !roomsById.TryGetValue(cell.RoomId, out room) || room.ClusterId != clusterId)
				{
					return false;
				}
			}

			return true;
		}

		private static RectInt CalculateBounds(IReadOnlyList<Vector2Int> cells)
		{
			if (cells.Count == 0)
			{
				return new RectInt();
			}

			int minimumX = int.MaxValue;
			int minimumY = int.MaxValue;
			int maximumX = int.MinValue;
			int maximumY = int.MinValue;
			for (int cellIndex = 0; cellIndex < cells.Count; cellIndex++)
			{
				minimumX = Math.Min(minimumX, cells[cellIndex].x);
				minimumY = Math.Min(minimumY, cells[cellIndex].y);
				maximumX = Math.Max(maximumX, cells[cellIndex].x);
				maximumY = Math.Max(maximumY, cells[cellIndex].y);
			}

			return new RectInt(
				minimumX,
				minimumY,
				maximumX - minimumX + 1,
				maximumY - minimumY + 1);
		}

		private static bool IsConnected(IReadOnlyList<Vector2Int> cells)
		{
			if (cells.Count == 0)
			{
				return false;
			}

			HashSet<Vector2Int> footprint = new HashSet<Vector2Int>(cells);
			HashSet<Vector2Int> visited = new HashSet<Vector2Int> { cells[0] };
			Queue<Vector2Int> queue = new Queue<Vector2Int>();
			queue.Enqueue(cells[0]);
			while (queue.Count > 0)
			{
				Vector2Int current = queue.Dequeue();
				TryEnqueue(current + Vector2Int.up, footprint, visited, queue);
				TryEnqueue(current + Vector2Int.right, footprint, visited, queue);
				TryEnqueue(current + Vector2Int.down, footprint, visited, queue);
				TryEnqueue(current + Vector2Int.left, footprint, visited, queue);
			}

			return visited.Count == footprint.Count;
		}

		private static int CountOneCellProjections(FloorRoom room)
		{
			if (room.CurrentArea <= 1)
			{
				return 0;
			}

			HashSet<Vector2Int> footprint = new HashSet<Vector2Int>(room.OwnedCells);
			int count = 0;
			for (int cellIndex = 0; cellIndex < room.OwnedCells.Count; cellIndex++)
			{
				Vector2Int cell = room.OwnedCells[cellIndex];
				int neighbors = 0;
				neighbors += footprint.Contains(cell + Vector2Int.up) ? 1 : 0;
				neighbors += footprint.Contains(cell + Vector2Int.right) ? 1 : 0;
				neighbors += footprint.Contains(cell + Vector2Int.down) ? 1 : 0;
				neighbors += footprint.Contains(cell + Vector2Int.left) ? 1 : 0;
				if (neighbors == 1)
				{
					count++;
				}
			}

			return count;
		}

		private static void BuildBoundaryDiagnostics(
			FloorGrid grid,
			IReadOnlyDictionary<int, FloorRoom> roomsById,
			out List<RoomSharedBoundary> roomBoundaries,
			out List<RoomCorridorBoundary> corridorBoundaries)
		{
			Dictionary<RoomPairKey, BoundaryAccumulator> roomAccumulators =
				new Dictionary<RoomPairKey, BoundaryAccumulator>();
			Dictionary<int, BoundaryAccumulator> corridorAccumulators =
				new Dictionary<int, BoundaryAccumulator>();

			foreach (GridCell cell in grid)
			{
				if (cell.Type != CellType.Room || !roomsById.ContainsKey(cell.RoomId))
				{
					continue;
				}

				for (int directionIndex = 0; directionIndex < Directions.Length; directionIndex++)
				{
					CardinalDirection direction = Directions[directionIndex];
					Vector2Int neighborCoordinate = cell.Coordinate + CorridorGenerator.ToVector(direction);
					if (!grid.IsInBounds(neighborCoordinate))
					{
						continue;
					}

					GridCell neighbor = grid.GetCell(neighborCoordinate);
					if (neighbor.Type == CellType.Room &&
					    neighbor.RoomId != cell.RoomId &&
					    cell.RoomId < neighbor.RoomId)
					{
						RoomPairKey key = new RoomPairKey(cell.RoomId, neighbor.RoomId);
						BoundaryAccumulator accumulator;
						if (!roomAccumulators.TryGetValue(key, out accumulator))
						{
							accumulator = new BoundaryAccumulator();
							roomAccumulators.Add(key, accumulator);
						}

						accumulator.EdgeCount++;
						accumulator.Sides.Add(direction);
					}
					else if (neighbor.Type == CellType.Corridor)
					{
						BoundaryAccumulator accumulator;
						if (!corridorAccumulators.TryGetValue(cell.RoomId, out accumulator))
						{
							accumulator = new BoundaryAccumulator();
							corridorAccumulators.Add(cell.RoomId, accumulator);
						}

						accumulator.EdgeCount++;
						accumulator.Sides.Add(direction);
					}
				}
			}

			roomBoundaries = new List<RoomSharedBoundary>();
			foreach (KeyValuePair<RoomPairKey, BoundaryAccumulator> pair in roomAccumulators)
			{
				roomBoundaries.Add(new RoomSharedBoundary(
					pair.Key.FirstRoomId,
					pair.Key.SecondRoomId,
					pair.Value.EdgeCount,
					SortedSides(pair.Value.Sides)));
			}

			roomBoundaries.Sort((first, second) =>
			{
				int firstComparison = first.FirstRoomId.CompareTo(second.FirstRoomId);
				return firstComparison != 0
					? firstComparison
					: first.SecondRoomId.CompareTo(second.SecondRoomId);
			});
			corridorBoundaries = new List<RoomCorridorBoundary>();
			foreach (KeyValuePair<int, BoundaryAccumulator> pair in corridorAccumulators)
			{
				corridorBoundaries.Add(new RoomCorridorBoundary(
					pair.Key,
					pair.Value.EdgeCount,
					SortedSides(pair.Value.Sides)));
			}

			corridorBoundaries.Sort((first, second) => first.RoomId.CompareTo(second.RoomId));
		}

		private static List<CardinalDirection> SortedSides(ISet<CardinalDirection> sides)
		{
			List<CardinalDirection> result = new List<CardinalDirection>(sides);
			result.Sort();
			return result;
		}

		private static void TryEnqueue(
			Vector2Int coordinate,
			ISet<Vector2Int> footprint,
			ISet<Vector2Int> visited,
			Queue<Vector2Int> queue)
		{
			if (footprint.Contains(coordinate) && visited.Add(coordinate))
			{
				queue.Enqueue(coordinate);
			}
		}

		private sealed class BoundaryAccumulator
		{
			public int EdgeCount;
			public readonly HashSet<CardinalDirection> Sides = new HashSet<CardinalDirection>();
		}

		private readonly struct RoomPairKey : IEquatable<RoomPairKey>
		{
			public int FirstRoomId { get; }
			public int SecondRoomId { get; }

			public RoomPairKey(int firstRoomId, int secondRoomId)
			{
				FirstRoomId = firstRoomId;
				SecondRoomId = secondRoomId;
			}

			public bool Equals(RoomPairKey other)
			{
				return FirstRoomId == other.FirstRoomId && SecondRoomId == other.SecondRoomId;
			}

			public override bool Equals(object obj)
			{
				return obj is RoomPairKey && Equals((RoomPairKey)obj);
			}

			public override int GetHashCode()
			{
				unchecked
				{
					return FirstRoomId * 397 ^ SecondRoomId;
				}
			}
		}
	}
}
