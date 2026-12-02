using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	public static class DoorwayAnalyzer
	{
		public static DoorwayAnalysis Analyze(
			RoomSubdivisionLayout layout,
			FloorGenerationConfig configuration)
		{
			if (layout == null)
			{
				throw new ArgumentNullException(nameof(layout));
			}

			if (configuration == null)
			{
				throw new ArgumentNullException(nameof(configuration));
			}

			configuration.Validate();
			DoorwaySettings settings = new DoorwaySettings(configuration);
			Dictionary<int, FloorRoom> roomsById = ValidateCompletedLayout(layout);
			Dictionary<Vector2Int, int> corridorComponentByCell;
			List<CorridorComponent> corridorComponents = FindCorridorComponents(
				layout.Grid,
				out corridorComponentByCell);

			List<RawBoundaryEdge> rawEdges = CollectEligibleEdges(
				layout.Grid,
				corridorComponentByCell);
			List<SharedBoundarySegment> segments = BuildSegments(rawEdges);
			int widthRejections;
			int cornerRejections;
			List<DoorwayCandidate> candidates = BuildCandidates(
				layout.Grid,
				segments,
				settings,
				roomsById,
				out widthRejections,
				out cornerRejections);
			List<PotentialDoorwayConnection> connections = BuildConnections(candidates);
			List<RoomCorridorFrontage> frontages = BuildRoomFrontages(
				layout,
				segments,
				candidates,
				settings);

			return new DoorwayAnalysis(
				layout,
				corridorComponents,
				segments,
				connections,
				candidates,
				frontages,
				widthRejections,
				cornerRejections);
		}

		private static List<RoomCorridorFrontage> BuildRoomFrontages(
			RoomSubdivisionLayout layout,
			IReadOnlyList<SharedBoundarySegment> segments,
			IReadOnlyList<DoorwayCandidate> candidates,
			DoorwaySettings settings)
		{
			List<FloorRoom> rooms = new List<FloorRoom>(layout.Rooms);
			rooms.Sort((first, second) => first.Id.CompareTo(second.Id));
			List<RoomCorridorFrontage> result = new List<RoomCorridorFrontage>();
			for (int roomIndex = 0; roomIndex < rooms.Count; roomIndex++)
			{
				FloorRoom room = rooms[roomIndex];
				int perimeter = 0;
				int corridorEdges = 0;
				for (int cellIndex = 0; cellIndex < room.OwnedCells.Count; cellIndex++)
				{
					Vector2Int cell = room.OwnedCells[cellIndex];
					Vector2Int[] directions =
					{
						Vector2Int.up,
						Vector2Int.right,
						Vector2Int.down,
						Vector2Int.left
					};
					for (int directionIndex = 0; directionIndex < directions.Length; directionIndex++)
					{
						Vector2Int neighbor = cell + directions[directionIndex];
						if (!layout.Grid.IsInBounds(neighbor))
						{
							perimeter++;
							continue;
						}

						GridCell neighborCell = layout.Grid.GetCell(neighbor);
						if (neighborCell.Type == CellType.Room && neighborCell.RoomId == room.Id)
						{
							continue;
						}

						perimeter++;
						if (neighborCell.Type == CellType.Corridor)
						{
							corridorEdges++;
						}
					}
				}

				HashSet<GridEdge> usableEdges = new HashSet<GridEdge>();
				HashSet<int> corridorComponents = new HashSet<int>();
				int segmentCount = 0;
				for (int segmentIndex = 0; segmentIndex < segments.Count; segmentIndex++)
				{
					SharedBoundarySegment segment = segments[segmentIndex];
					NavigationSpace corridorSpace;
					if (!TryGetRoomCorridorPair(segment.FirstSpace, segment.SecondSpace, room.Id, out corridorSpace))
					{
						continue;
					}

					segmentCount++;
				}

				Dictionary<FrontageLineKey, List<FrontageInterval>> intervalsByLine =
					new Dictionary<FrontageLineKey, List<FrontageInterval>>();
				for (int candidateIndex = 0; candidateIndex < candidates.Count; candidateIndex++)
				{
					DoorwayCandidate candidate = candidates[candidateIndex];
					NavigationSpace corridorSpace;
					if (!TryGetRoomCorridorPair(candidate.FirstSpace, candidate.SecondSpace, room.Id, out corridorSpace))
					{
						continue;
					}
					corridorComponents.Add(corridorSpace.Id);

					for (int edgeIndex = 0; edgeIndex < candidate.Edges.Count; edgeIndex++)
					{
						usableEdges.Add(candidate.Edges[edgeIndex].Edge);
					}

					FrontageLineKey key = new FrontageLineKey(candidate);
					List<FrontageInterval> intervals;
					if (!intervalsByLine.TryGetValue(key, out intervals))
					{
						intervals = new List<FrontageInterval>();
						intervalsByLine.Add(key, intervals);
					}

					intervals.Add(new FrontageInterval(candidate));
				}

				int capacity = 0;
				foreach (KeyValuePair<FrontageLineKey, List<FrontageInterval>> pair in intervalsByLine)
				{
					List<FrontageInterval> intervals = pair.Value;
					intervals.Sort((first, second) =>
					{
						int end = first.End.CompareTo(second.End);
						return end != 0 ? end : first.Start.CompareTo(second.Start);
					});
					int lastEnd = int.MinValue / 2;
					for (int intervalIndex = 0; intervalIndex < intervals.Count; intervalIndex++)
					{
						FrontageInterval interval = intervals[intervalIndex];
						if (interval.Start - lastEnd - 1 < settings.MinimumSpacing)
						{
							continue;
						}

						capacity++;
						lastEnd = interval.End;
					}
				}

				List<int> componentIds = new List<int>(corridorComponents);
				componentIds.Sort();
				result.Add(new RoomCorridorFrontage(
					room.Id,
					perimeter,
					corridorEdges,
					usableEdges.Count,
					segmentCount,
					capacity,
					componentIds));
			}

			return result;
		}

		private static bool TryGetRoomCorridorPair(
			NavigationSpace first,
			NavigationSpace second,
			int roomId,
			out NavigationSpace corridor)
		{
			if (first.Kind == NavigationSpaceKind.Room && first.Id == roomId &&
			    second.Kind == NavigationSpaceKind.CorridorComponent)
			{
				corridor = second;
				return true;
			}

			if (second.Kind == NavigationSpaceKind.Room && second.Id == roomId &&
			    first.Kind == NavigationSpaceKind.CorridorComponent)
			{
				corridor = first;
				return true;
			}

			corridor = default(NavigationSpace);
			return false;
		}

		private static Dictionary<int, FloorRoom> ValidateCompletedLayout(RoomSubdivisionLayout layout)
		{
			if (!layout.Report.IsComplete || layout.Report.Phase != RoomGrowthPhase.Completed)
			{
				throw new InvalidOperationException("Doorway analysis requires a completed room subdivision.");
			}

			Dictionary<int, FloorRoom> roomsById = new Dictionary<int, FloorRoom>();
			Dictionary<int, HashSet<Vector2Int>> expectedCells =
				new Dictionary<int, HashSet<Vector2Int>>();
			for (int roomIndex = 0; roomIndex < layout.Rooms.Count; roomIndex++)
			{
				FloorRoom room = layout.Rooms[roomIndex];
				if (roomsById.ContainsKey(room.Id))
				{
					throw new InvalidOperationException($"Completed subdivision contains duplicate room ID {room.Id}.");
				}

				HashSet<Vector2Int> cells = new HashSet<Vector2Int>(room.OwnedCells);
				if (cells.Count != room.OwnedCells.Count || cells.Count == 0)
				{
					throw new InvalidOperationException($"Room {room.Id} has an empty or duplicate-filled footprint.");
				}

				EnsureConnected(room.Id, cells, room.OwnedCells[0]);
				roomsById.Add(room.Id, room);
				expectedCells.Add(room.Id, cells);
			}

			Dictionary<int, int> observedCounts = new Dictionary<int, int>();
			foreach (GridCell cell in layout.Grid)
			{
				if (cell.Type == CellType.Corridor)
				{
					if (cell.ClusterId != -1 || cell.RoomId != -1)
					{
						throw new InvalidOperationException($"Corridor cell {cell.Coordinate} has unexpected ownership.");
					}

					continue;
				}

				FloorRoom room;
				if (cell.Type != CellType.Room ||
				    !roomsById.TryGetValue(cell.RoomId, out room) ||
				    room.ClusterId != cell.ClusterId ||
				    !expectedCells[cell.RoomId].Contains(cell.Coordinate))
				{
					throw new InvalidOperationException(
						$"Cell {cell.Coordinate} is not valid completed room or corridor territory.");
				}

				int count;
				observedCounts.TryGetValue(cell.RoomId, out count);
				observedCounts[cell.RoomId] = count + 1;
			}

			foreach (KeyValuePair<int, FloorRoom> pair in roomsById)
			{
				int observed;
				observedCounts.TryGetValue(pair.Key, out observed);
				if (observed != pair.Value.OwnedCells.Count)
				{
					throw new InvalidOperationException(
						$"Room {pair.Key} grid ownership does not match its recorded footprint.");
				}
			}

			return roomsById;
		}

		private static List<CorridorComponent> FindCorridorComponents(
			FloorGrid grid,
			out Dictionary<Vector2Int, int> componentByCell)
		{
			componentByCell = new Dictionary<Vector2Int, int>();
			List<CorridorComponent> components = new List<CorridorComponent>();
			foreach (GridCell cell in grid)
			{
				if (cell.Type != CellType.Corridor || componentByCell.ContainsKey(cell.Coordinate))
				{
					continue;
				}

				int componentId = components.Count;
				List<Vector2Int> cells = new List<Vector2Int>();
				Queue<Vector2Int> queue = new Queue<Vector2Int>();
				componentByCell.Add(cell.Coordinate, componentId);
				queue.Enqueue(cell.Coordinate);
				while (queue.Count > 0)
				{
					Vector2Int current = queue.Dequeue();
					cells.Add(current);
					foreach (Vector2Int neighbor in grid.GetNeighbors(current))
					{
						if (grid.GetCell(neighbor).Type == CellType.Corridor &&
						    !componentByCell.ContainsKey(neighbor))
						{
							componentByCell.Add(neighbor, componentId);
							queue.Enqueue(neighbor);
						}
					}
				}

				cells.Sort(CompareCoordinates);
				components.Add(new CorridorComponent(componentId, cells));
			}

			return components;
		}

		private static List<RawBoundaryEdge> CollectEligibleEdges(
			FloorGrid grid,
			IReadOnlyDictionary<Vector2Int, int> corridorComponentByCell)
		{
			List<RawBoundaryEdge> edges = new List<RawBoundaryEdge>();
			foreach (GridCell cell in grid)
			{
				Vector2Int east = cell.Coordinate + Vector2Int.right;
				if (grid.IsInBounds(east))
				{
					TryAddRawEdge(
						cell,
						grid.GetCell(east),
						new GridEdge(new Vector2Int(cell.Coordinate.x + 1, cell.Coordinate.y), BoundaryOrientation.Vertical),
						CardinalDirection.East,
						CardinalDirection.West,
						corridorComponentByCell,
						edges);
				}

				Vector2Int north = cell.Coordinate + Vector2Int.up;
				if (grid.IsInBounds(north))
				{
					TryAddRawEdge(
						cell,
						grid.GetCell(north),
						new GridEdge(new Vector2Int(cell.Coordinate.x, cell.Coordinate.y + 1), BoundaryOrientation.Horizontal),
						CardinalDirection.North,
						CardinalDirection.South,
						corridorComponentByCell,
						edges);
				}
			}

			return edges;
		}

		private static void TryAddRawEdge(
			GridCell firstCell,
			GridCell secondCell,
			GridEdge edge,
			CardinalDirection firstSide,
			CardinalDirection secondSide,
			IReadOnlyDictionary<Vector2Int, int> corridorComponentByCell,
			ICollection<RawBoundaryEdge> output)
		{
			NavigationSpace firstSpace;
			NavigationSpace secondSpace;
			if (!TryGetSpace(firstCell, corridorComponentByCell, out firstSpace) ||
			    !TryGetSpace(secondCell, corridorComponentByCell, out secondSpace) ||
			    firstSpace.Equals(secondSpace) ||
			    (firstSpace.Kind == NavigationSpaceKind.CorridorComponent &&
			     secondSpace.Kind == NavigationSpaceKind.CorridorComponent))
			{
				return;
			}

			CardinalDirection? sideOnFirst = firstSpace.Kind == NavigationSpaceKind.Room
				? (CardinalDirection?)firstSide
				: null;
			CardinalDirection? sideOnSecond = secondSpace.Kind == NavigationSpaceKind.Room
				? (CardinalDirection?)secondSide
				: null;
			Vector2Int firstCoordinate = firstCell.Coordinate;
			Vector2Int secondCoordinate = secondCell.Coordinate;
			if (CompareSpaces(firstSpace, secondSpace) > 0)
			{
				NavigationSpace spaceSwap = firstSpace;
				firstSpace = secondSpace;
				secondSpace = spaceSwap;
				CardinalDirection? sideSwap = sideOnFirst;
				sideOnFirst = sideOnSecond;
				sideOnSecond = sideSwap;
				Vector2Int coordinateSwap = firstCoordinate;
				firstCoordinate = secondCoordinate;
				secondCoordinate = coordinateSwap;
			}

			output.Add(new RawBoundaryEdge
			{
				Edge = edge,
				FirstSpace = firstSpace,
				SecondSpace = secondSpace,
				FirstCell = firstCoordinate,
				SecondCell = secondCoordinate,
				SideOnFirstRoom = sideOnFirst,
				SideOnSecondRoom = sideOnSecond
			});
		}

		private static bool TryGetSpace(
			GridCell cell,
			IReadOnlyDictionary<Vector2Int, int> corridorComponentByCell,
			out NavigationSpace space)
		{
			if (cell.Type == CellType.Room)
			{
				space = new NavigationSpace(NavigationSpaceKind.Room, cell.RoomId);
				return true;
			}

			int componentId;
			if (cell.Type == CellType.Corridor && corridorComponentByCell.TryGetValue(cell.Coordinate, out componentId))
			{
				space = new NavigationSpace(NavigationSpaceKind.CorridorComponent, componentId);
				return true;
			}

			space = default(NavigationSpace);
			return false;
		}

		private static List<SharedBoundarySegment> BuildSegments(List<RawBoundaryEdge> rawEdges)
		{
			Dictionary<SegmentKey, List<RawBoundaryEdge>> groups =
				new Dictionary<SegmentKey, List<RawBoundaryEdge>>();
			for (int edgeIndex = 0; edgeIndex < rawEdges.Count; edgeIndex++)
			{
				RawBoundaryEdge edge = rawEdges[edgeIndex];
				SegmentKey key = new SegmentKey(edge);
				List<RawBoundaryEdge> group;
				if (!groups.TryGetValue(key, out group))
				{
					group = new List<RawBoundaryEdge>();
					groups.Add(key, group);
				}

				group.Add(edge);
			}

			List<SegmentKey> keys = new List<SegmentKey>(groups.Keys);
			keys.Sort(CompareSegmentKeys);
			List<SharedBoundarySegment> segments = new List<SharedBoundarySegment>();
			for (int keyIndex = 0; keyIndex < keys.Count; keyIndex++)
			{
				SegmentKey key = keys[keyIndex];
				List<RawBoundaryEdge> group = groups[key];
				group.Sort(CompareRawEdgesAlongLine);
				int start = 0;
				for (int edgeIndex = 1; edgeIndex <= group.Count; edgeIndex++)
				{
					if (edgeIndex < group.Count && EdgePosition(group[edgeIndex]) == EdgePosition(group[edgeIndex - 1]) + 1)
					{
						continue;
					}

					List<DoorwayEdge> segmentEdges = new List<DoorwayEdge>();
					for (int memberIndex = start; memberIndex < edgeIndex; memberIndex++)
					{
						RawBoundaryEdge member = group[memberIndex];
						segmentEdges.Add(new DoorwayEdge(member.Edge, member.FirstCell, member.SecondCell));
					}

					segments.Add(new SharedBoundarySegment(
						segments.Count,
						key.FirstSpace,
						key.SecondSpace,
						key.Orientation,
						key.SideOnFirstRoom,
						key.SideOnSecondRoom,
						segmentEdges));
					start = edgeIndex;
				}
			}

			return segments;
		}

		private static List<DoorwayCandidate> BuildCandidates(
			FloorGrid grid,
			IReadOnlyList<SharedBoundarySegment> segments,
			DoorwaySettings settings,
			IReadOnlyDictionary<int, FloorRoom> roomsById,
			out int widthRejections,
			out int cornerRejections)
		{
			List<DoorwayCandidate> candidates = new List<DoorwayCandidate>();
			widthRejections = 0;
			cornerRejections = 0;
			for (int segmentIndex = 0; segmentIndex < segments.Count; segmentIndex++)
			{
				SharedBoundarySegment segment = segments[segmentIndex];
				if (segment.Length < settings.MinimumWidth)
				{
					widthRejections++;
					continue;
				}

				int maximumWidth = Math.Min(settings.PreferredWidth, segment.Length);
				bool producedCandidate = false;
				for (int width = maximumWidth; width >= settings.MinimumWidth; width--)
				{
					int firstStart = settings.MinimumCornerClearance;
					int finalStart = segment.Length - settings.MinimumCornerClearance - width;
					if (finalStart < firstStart)
					{
						continue;
					}

					for (int start = firstStart; start <= finalStart; start++)
					{
						List<DoorwayEdge> edges = new List<DoorwayEdge>(width);
						for (int offset = 0; offset < width; offset++)
						{
							edges.Add(segment.Edges[start + offset]);
						}

						int leftClearance = start;
						int rightClearance = segment.Length - start - width;
						float endpointQuality = Mathf.Clamp01(
							(Math.Min(leftClearance, rightClearance) - settings.MinimumCornerClearance) /
							(float)Math.Max(1, settings.PreferredWidth));
						int projectionCells;
						float localQuality = CalculateLocalClearance(
							grid,
							edges,
							segment.FirstSpace,
							segment.SecondSpace,
							roomsById,
							endpointQuality,
							out projectionCells);
						candidates.Add(new DoorwayCandidate(
							candidates.Count,
							segment.Id,
							segment.FirstSpace,
							segment.SecondSpace,
							segment.SideOnFirstRoom,
							segment.SideOnSecondRoom,
							endpointQuality,
							localQuality,
							projectionCells,
							edges));
						producedCandidate = true;
					}
				}

				if (!producedCandidate)
				{
					cornerRejections++;
				}
			}

			return candidates;
		}

		private static float CalculateLocalClearance(
			FloorGrid grid,
			IReadOnlyList<DoorwayEdge> edges,
			NavigationSpace firstSpace,
			NavigationSpace secondSpace,
			IReadOnlyDictionary<int, FloorRoom> roomsById,
			float endpointQuality,
			out int projectionCells)
		{
			float neighborQuality = 0f;
			projectionCells = 0;
			for (int edgeIndex = 0; edgeIndex < edges.Count; edgeIndex++)
			{
				int firstNeighbors = CountNeighborsInSpace(grid, edges[edgeIndex].FirstCell, firstSpace, roomsById);
				int secondNeighbors = CountNeighborsInSpace(grid, edges[edgeIndex].SecondCell, secondSpace, roomsById);
				neighborQuality += Mathf.Clamp01(firstNeighbors / 3f);
				neighborQuality += Mathf.Clamp01(secondNeighbors / 3f);
				projectionCells += firstNeighbors <= 1 ? 1 : 0;
				projectionCells += secondNeighbors <= 1 ? 1 : 0;
			}

			neighborQuality /= Math.Max(1, edges.Count * 2);
			float projectionPenalty = projectionCells / (float)Math.Max(1, edges.Count * 2) * 0.3f;
			return Mathf.Clamp01(neighborQuality * 0.65f + endpointQuality * 0.35f - projectionPenalty);
		}

		private static int CountNeighborsInSpace(
			FloorGrid grid,
			Vector2Int coordinate,
			NavigationSpace space,
			IReadOnlyDictionary<int, FloorRoom> roomsById)
		{
			int count = 0;
			foreach (Vector2Int neighbor in grid.GetNeighbors(coordinate))
			{
				GridCell cell = grid.GetCell(neighbor);
				if (space.Kind == NavigationSpaceKind.Room)
				{
					if (cell.Type == CellType.Room && cell.RoomId == space.Id)
					{
						count++;
					}
				}
				else if (cell.Type == CellType.Corridor)
				{
					count++;
				}
			}

			return count;
		}

		private static List<PotentialDoorwayConnection> BuildConnections(
			IReadOnlyList<DoorwayCandidate> candidates)
		{
			Dictionary<SpacePair, List<DoorwayCandidate>> groups =
				new Dictionary<SpacePair, List<DoorwayCandidate>>();
			for (int candidateIndex = 0; candidateIndex < candidates.Count; candidateIndex++)
			{
				DoorwayCandidate candidate = candidates[candidateIndex];
				SpacePair key = new SpacePair(candidate.FirstSpace, candidate.SecondSpace);
				List<DoorwayCandidate> group;
				if (!groups.TryGetValue(key, out group))
				{
					group = new List<DoorwayCandidate>();
					groups.Add(key, group);
				}

				group.Add(candidate);
			}

			List<SpacePair> keys = new List<SpacePair>(groups.Keys);
			keys.Sort((first, second) =>
			{
				int comparison = CompareSpaces(first.First, second.First);
				return comparison != 0 ? comparison : CompareSpaces(first.Second, second.Second);
			});
			List<PotentialDoorwayConnection> connections = new List<PotentialDoorwayConnection>();
			for (int keyIndex = 0; keyIndex < keys.Count; keyIndex++)
			{
				SpacePair pair = keys[keyIndex];
				connections.Add(new PotentialDoorwayConnection(
					connections.Count,
					pair.First,
					pair.Second,
					groups[pair]));
			}

			return connections;
		}

		private static void EnsureConnected(int roomId, ISet<Vector2Int> cells, Vector2Int start)
		{
			HashSet<Vector2Int> visited = new HashSet<Vector2Int> { start };
			Queue<Vector2Int> queue = new Queue<Vector2Int>();
			queue.Enqueue(start);
			while (queue.Count > 0)
			{
				Vector2Int current = queue.Dequeue();
				TryEnqueue(current + Vector2Int.up, cells, visited, queue);
				TryEnqueue(current + Vector2Int.right, cells, visited, queue);
				TryEnqueue(current + Vector2Int.down, cells, visited, queue);
				TryEnqueue(current + Vector2Int.left, cells, visited, queue);
			}

			if (visited.Count != cells.Count)
			{
				throw new InvalidOperationException($"Room {roomId} footprint is not four-connected.");
			}
		}

		private static void TryEnqueue(
			Vector2Int coordinate,
			ISet<Vector2Int> cells,
			ISet<Vector2Int> visited,
			Queue<Vector2Int> queue)
		{
			if (cells.Contains(coordinate) && visited.Add(coordinate))
			{
				queue.Enqueue(coordinate);
			}
		}

		private static int CompareSpaces(NavigationSpace first, NavigationSpace second)
		{
			int kindComparison = first.Kind.CompareTo(second.Kind);
			return kindComparison != 0 ? kindComparison : first.Id.CompareTo(second.Id);
		}

		private static int CompareCoordinates(Vector2Int first, Vector2Int second)
		{
			int yComparison = first.y.CompareTo(second.y);
			return yComparison != 0 ? yComparison : first.x.CompareTo(second.x);
		}

		private static int CompareSegmentKeys(SegmentKey first, SegmentKey second)
		{
			int orientation = first.Orientation.CompareTo(second.Orientation);
			if (orientation != 0) return orientation;
			int line = first.Line.CompareTo(second.Line);
			if (line != 0) return line;
			int firstSpace = CompareSpaces(first.FirstSpace, second.FirstSpace);
			if (firstSpace != 0) return firstSpace;
			int secondSpace = CompareSpaces(first.SecondSpace, second.SecondSpace);
			if (secondSpace != 0) return secondSpace;
			int firstSide = Nullable.Compare(first.SideOnFirstRoom, second.SideOnFirstRoom);
			return firstSide != 0
				? firstSide
				: Nullable.Compare(first.SideOnSecondRoom, second.SideOnSecondRoom);
		}

		private static int CompareRawEdgesAlongLine(RawBoundaryEdge first, RawBoundaryEdge second)
		{
			return EdgePosition(first).CompareTo(EdgePosition(second));
		}

		private static int EdgePosition(RawBoundaryEdge edge)
		{
			return edge.Edge.Orientation == BoundaryOrientation.Horizontal
				? edge.Edge.LowerLeft.x
				: edge.Edge.LowerLeft.y;
		}

		private sealed class RawBoundaryEdge
		{
			public GridEdge Edge;
			public NavigationSpace FirstSpace;
			public NavigationSpace SecondSpace;
			public Vector2Int FirstCell;
			public Vector2Int SecondCell;
			public CardinalDirection? SideOnFirstRoom;
			public CardinalDirection? SideOnSecondRoom;
		}

		private readonly struct SegmentKey : IEquatable<SegmentKey>
		{
			public NavigationSpace FirstSpace { get; }
			public NavigationSpace SecondSpace { get; }
			public BoundaryOrientation Orientation { get; }
			public int Line { get; }
			public CardinalDirection? SideOnFirstRoom { get; }
			public CardinalDirection? SideOnSecondRoom { get; }

			public SegmentKey(RawBoundaryEdge edge)
			{
				FirstSpace = edge.FirstSpace;
				SecondSpace = edge.SecondSpace;
				Orientation = edge.Edge.Orientation;
				Line = Orientation == BoundaryOrientation.Horizontal
					? edge.Edge.LowerLeft.y
					: edge.Edge.LowerLeft.x;
				SideOnFirstRoom = edge.SideOnFirstRoom;
				SideOnSecondRoom = edge.SideOnSecondRoom;
			}

			public bool Equals(SegmentKey other)
			{
				return FirstSpace.Equals(other.FirstSpace) &&
				       SecondSpace.Equals(other.SecondSpace) &&
				       Orientation == other.Orientation &&
				       Line == other.Line &&
				       SideOnFirstRoom == other.SideOnFirstRoom &&
				       SideOnSecondRoom == other.SideOnSecondRoom;
			}

			public override bool Equals(object obj)
			{
				return obj is SegmentKey && Equals((SegmentKey)obj);
			}

			public override int GetHashCode()
			{
				unchecked
				{
					int hash = FirstSpace.GetHashCode();
					hash = hash * 397 ^ SecondSpace.GetHashCode();
					hash = hash * 397 ^ (int)Orientation;
					hash = hash * 397 ^ Line;
					hash = hash * 397 ^ (SideOnFirstRoom.HasValue ? (int)SideOnFirstRoom.Value + 1 : 0);
					hash = hash * 397 ^ (SideOnSecondRoom.HasValue ? (int)SideOnSecondRoom.Value + 1 : 0);
					return hash;
				}
			}
		}

		private readonly struct SpacePair : IEquatable<SpacePair>
		{
			public NavigationSpace First { get; }
			public NavigationSpace Second { get; }

			public SpacePair(NavigationSpace first, NavigationSpace second)
			{
				First = first;
				Second = second;
			}

			public bool Equals(SpacePair other)
			{
				return First.Equals(other.First) && Second.Equals(other.Second);
			}

			public override bool Equals(object obj)
			{
				return obj is SpacePair && Equals((SpacePair)obj);
			}

			public override int GetHashCode()
			{
				return (First.GetHashCode() * 397) ^ Second.GetHashCode();
			}
		}

		private readonly struct FrontageLineKey : IEquatable<FrontageLineKey>
		{
			private readonly BoundaryOrientation orientation;
			private readonly int line;

			public FrontageLineKey(DoorwayCandidate candidate)
			{
				orientation = candidate.Orientation;
				line = orientation == BoundaryOrientation.Horizontal
					? candidate.StartEdge.LowerLeft.y
					: candidate.StartEdge.LowerLeft.x;
			}

			public bool Equals(FrontageLineKey other)
			{
				return orientation == other.orientation && line == other.line;
			}

			public override bool Equals(object obj)
			{
				return obj is FrontageLineKey && Equals((FrontageLineKey)obj);
			}

			public override int GetHashCode()
			{
				return ((int)orientation * 397) ^ line;
			}
		}

		private readonly struct FrontageInterval
		{
			public int Start { get; }
			public int End { get; }

			public FrontageInterval(DoorwayCandidate candidate)
			{
				Start = candidate.Orientation == BoundaryOrientation.Horizontal
					? candidate.StartEdge.LowerLeft.x
					: candidate.StartEdge.LowerLeft.y;
				End = Start + candidate.WidthCells - 1;
			}
		}
	}
}
