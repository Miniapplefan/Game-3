using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	public static class GrayboxGeometryPlanner
	{
		private const int NoDoorway = -1;

		public static GrayboxGeometryPlan Create(
			DoorwayLayout layout,
			GrayboxGeometrySettings settings)
		{
			if (layout == null) throw new ArgumentNullException(nameof(layout));
			if (settings == null) throw new ArgumentNullException(nameof(settings));
			GrayboxGeometrySettings snapshot = settings.Snapshot();
			snapshot.Validate(layout.Grid.CellSize);
			GrayboxGeometryParameters parameters = new GrayboxGeometryParameters(snapshot);

			Dictionary<int, FloorRoom> roomsById;
			Dictionary<Vector2Int, int> corridorComponents;
			ValidateSourceLayout(layout, out roomsById, out corridorComponents);

			Dictionary<GridEdge, BoundaryRecord> boundaryByEdge = BuildBoundaries(
				layout.Grid,
				corridorComponents);
			List<InvalidDoorwayReference> invalidDoorways = new List<InvalidDoorwayReference>();
			List<MergedWallSection> lintels = new List<MergedWallSection>();
			int acceptedDoorways = ApplyDoorways(
				layout,
				boundaryByEdge,
				invalidDoorways,
				lintels);

			List<WallBoundaryEdge> boundaries = CreateBoundaryModels(boundaryByEdge);
			List<MergedWallSection> sections = MergeSolidSections(boundaryByEdge);
			sections.AddRange(lintels);
			sections.Sort(CompareSections);
			List<WallMeshOwner> owners = CollectOwners(sections);
			WallPathPlanningResult pathResult = WallPathPlanner.Create(boundaries, lintels, parameters);

			List<string> warnings = new List<string>();
			snapshot.AddWarnings(layout.Grid.CellSize, warnings);
			if (!layout.Report.IsSuccessful)
				warnings.Add("The source doorway layout is complete but architecturally unsuccessful; its retained doorway metadata was used without alteration.");
			for (int i = 0; i < invalidDoorways.Count; i++)
				warnings.Add($"Doorway {invalidDoorways[i].DoorwayId} was left solid: {invalidDoorways[i].Reason}");

			int fullHeightSections = 0;
			int lintelSections = 0;
			for (int i = 0; i < sections.Count; i++)
			{
				if (sections[i].Kind == WallSectionKind.FullHeight) fullHeightSections++;
				else lintelSections++;
			}
			int openingEdges = 0;
			for (int i = 0; i < boundaries.Count; i++) if (boundaries[i].IsDoorwayOpening) openingEdges++;

			int planeCount = 1 + (snapshot.GenerateCeiling ? 1 : 0);
			int meshCount = owners.Count + planeCount;
			int totalVertices = sections.Count * 24 + planeCount * 4;
			int totalTriangles = sections.Count * 12 + planeCount * 2;
			if (snapshot.EnableWallSmoothing)
			{
				totalVertices = planeCount * 4;
				totalTriangles = planeCount * 2;
				for (int i = 0; i < pathResult.Paths.Count; i++)
				{
					WallPathSection path = pathResult.Paths[i];
					totalVertices += path.SegmentCount * 16 + (path.IsClosed ? 0 : 8);
					totalTriangles += path.SegmentCount * 8 + (path.IsClosed ? 0 : 4);
				}
			}
			GrayboxGeometryReport report = new GrayboxGeometryReport(
				layout.Grid.Width,
				layout.Grid.Height,
				layout.Grid.Width * layout.Grid.CellSize,
				layout.Grid.Height * layout.Grid.CellSize,
				roomsById.Count,
				layout.Doorways.Count,
				acceptedDoorways,
				boundaries.Count,
				openingEdges,
				fullHeightSections,
				lintelSections,
				owners.Count,
				meshCount,
				totalVertices,
				totalTriangles,
				snapshot.GenerateColliders ? meshCount : 0,
				pathResult.Paths.Count,
				pathResult.CandidateCount,
				pathResult.AcceptedCount,
				pathResult.SmoothedSourceEdgeCount,
				pathResult.DeviationRejectionCount,
				pathResult.ClearanceRejectionCount,
				pathResult.SelectionRejectionCount,
				pathResult.OverlapRejectionCount,
				invalidDoorways,
				warnings);

			return new GrayboxGeometryPlan(layout, parameters, boundaries, sections, pathResult.Paths, owners, report);
		}

		private static void ValidateSourceLayout(
			DoorwayLayout layout,
			out Dictionary<int, FloorRoom> roomsById,
			out Dictionary<Vector2Int, int> corridorComponents)
		{
			if (!layout.Report.IsComplete ||
			    layout.Report.Status == DoorwayGenerationStatus.InProgress ||
			    layout.Report.Status == DoorwayGenerationStatus.Failed)
				throw new InvalidOperationException("Graybox geometry requires a completed successful or unsuccessful doorway layout.");

			roomsById = new Dictionary<int, FloorRoom>();
			Dictionary<int, HashSet<Vector2Int>> gridRoomCells = new Dictionary<int, HashSet<Vector2Int>>();
			for (int i = 0; i < layout.Rooms.Count; i++)
			{
				FloorRoom room = layout.Rooms[i];
				if (roomsById.ContainsKey(room.Id))
					throw new InvalidOperationException($"Room ID {room.Id} is duplicated in the source layout.");
				roomsById.Add(room.Id, room);
				gridRoomCells.Add(room.Id, new HashSet<Vector2Int>());
			}

			corridorComponents = new Dictionary<Vector2Int, int>();
			for (int componentIndex = 0; componentIndex < layout.Analysis.CorridorComponents.Count; componentIndex++)
			{
				CorridorComponent component = layout.Analysis.CorridorComponents[componentIndex];
				for (int cellIndex = 0; cellIndex < component.Cells.Count; cellIndex++)
				{
					Vector2Int coordinate = component.Cells[cellIndex];
					if (!layout.Grid.IsInBounds(coordinate) || layout.Grid.GetCell(coordinate).Type != CellType.Corridor)
						throw new InvalidOperationException($"Corridor component {component.Id} references invalid cell {coordinate}.");
					if (corridorComponents.ContainsKey(coordinate))
						throw new InvalidOperationException($"Corridor cell {coordinate} belongs to more than one component.");
					corridorComponents.Add(coordinate, component.Id);
				}
			}

			foreach (GridCell cell in layout.Grid)
			{
				switch (cell.Type)
				{
					case CellType.Room:
						FloorRoom room;
						if (!roomsById.TryGetValue(cell.RoomId, out room) || room.ClusterId != cell.ClusterId)
							throw new InvalidOperationException($"Grid room ownership is invalid at {cell.Coordinate}.");
						if (!gridRoomCells[cell.RoomId].Add(cell.Coordinate))
							throw new InvalidOperationException($"Room cell {cell.Coordinate} appears more than once.");
						break;
					case CellType.Corridor:
						if (!corridorComponents.ContainsKey(cell.Coordinate))
							throw new InvalidOperationException($"Corridor cell {cell.Coordinate} is missing from doorway corridor-component analysis.");
						break;
					case CellType.Void:
						break;
					case CellType.Unclaimed:
					case CellType.Cluster:
						throw new InvalidOperationException($"Completed geometry source contains unexpected {cell.Type} cell at {cell.Coordinate}.");
					default:
						throw new ArgumentOutOfRangeException(nameof(cell.Type), cell.Type, "Unknown grid cell classification.");
				}
			}

			foreach (KeyValuePair<int, FloorRoom> pair in roomsById)
			{
				HashSet<Vector2Int> expected = gridRoomCells[pair.Key];
				if (expected.Count != pair.Value.OwnedCells.Count)
					throw new InvalidOperationException($"Room {pair.Key} owned-cell count does not match the grid.");
				for (int i = 0; i < pair.Value.OwnedCells.Count; i++)
					if (!expected.Contains(pair.Value.OwnedCells[i]))
						throw new InvalidOperationException($"Room {pair.Key} owned-cell collection does not match the grid.");
			}
		}

		private static Dictionary<GridEdge, BoundaryRecord> BuildBoundaries(
			FloorGrid grid,
			IReadOnlyDictionary<Vector2Int, int> corridorComponents)
		{
			Dictionary<GridEdge, BoundaryRecord> result = new Dictionary<GridEdge, BoundaryRecord>();
			for (int y = 0; y < grid.Height; y++)
			{
				for (int x = 0; x < grid.Width; x++)
				{
					Vector2Int coordinate = new Vector2Int(x, y);
					GridCell cell = grid.GetCell(coordinate);
					if (x == 0)
						TryAddBoundary(cell, null, new GridEdge(new Vector2Int(0, y), BoundaryOrientation.Vertical), corridorComponents, result);
					if (y == 0)
						TryAddBoundary(cell, null, new GridEdge(new Vector2Int(x, 0), BoundaryOrientation.Horizontal), corridorComponents, result);
					GridCell? east = x + 1 < grid.Width ? grid.GetCell(new Vector2Int(x + 1, y)) : (GridCell?)null;
					TryAddBoundary(cell, east, new GridEdge(new Vector2Int(x + 1, y), BoundaryOrientation.Vertical), corridorComponents, result);
					GridCell? north = y + 1 < grid.Height ? grid.GetCell(new Vector2Int(x, y + 1)) : (GridCell?)null;
					TryAddBoundary(cell, north, new GridEdge(new Vector2Int(x, y + 1), BoundaryOrientation.Horizontal), corridorComponents, result);
				}
			}
			return result;
		}

		private static void TryAddBoundary(
			GridCell firstCell,
			GridCell? secondCell,
			GridEdge edge,
			IReadOnlyDictionary<Vector2Int, int> corridorComponents,
			IDictionary<GridEdge, BoundaryRecord> output)
		{
			GrayboxBoundarySpace first = ToBoundarySpace(firstCell, corridorComponents);
			GrayboxBoundarySpace second = secondCell.HasValue
				? ToBoundarySpace(secondCell.Value, corridorComponents)
				: new GrayboxBoundarySpace(GrayboxBoundarySpaceKind.Exterior, -1);
			if (!RequiresWall(first, second)) return;
			if (output.ContainsKey(edge))
				throw new InvalidOperationException($"Wall boundary {edge} was enumerated more than once.");
			output.Add(edge, new BoundaryRecord(edge, first, second, DetermineOwner(first, second)));
		}

		private static GrayboxBoundarySpace ToBoundarySpace(
			GridCell cell,
			IReadOnlyDictionary<Vector2Int, int> corridorComponents)
		{
			if (cell.Type == CellType.Room)
				return new GrayboxBoundarySpace(GrayboxBoundarySpaceKind.Room, cell.RoomId);
			if (cell.Type == CellType.Corridor)
				return new GrayboxBoundarySpace(GrayboxBoundarySpaceKind.CorridorComponent, corridorComponents[cell.Coordinate]);
			return new GrayboxBoundarySpace(GrayboxBoundarySpaceKind.Void, -1);
		}

		private static bool RequiresWall(GrayboxBoundarySpace first, GrayboxBoundarySpace second)
		{
			bool firstWalkable = IsWalkable(first);
			bool secondWalkable = IsWalkable(second);
			if (!firstWalkable && !secondWalkable) return false;
			if (first.Kind == GrayboxBoundarySpaceKind.CorridorComponent && second.Kind == GrayboxBoundarySpaceKind.CorridorComponent) return false;
			if (first.Kind == GrayboxBoundarySpaceKind.Room && second.Kind == GrayboxBoundarySpaceKind.Room && first.Id == second.Id) return false;
			return true;
		}

		private static bool IsWalkable(GrayboxBoundarySpace space)
		{
			return space.Kind == GrayboxBoundarySpaceKind.Room || space.Kind == GrayboxBoundarySpaceKind.CorridorComponent;
		}

		private static WallMeshOwner DetermineOwner(GrayboxBoundarySpace first, GrayboxBoundarySpace second)
		{
			if (first.Kind == GrayboxBoundarySpaceKind.Room && second.Kind == GrayboxBoundarySpaceKind.Room)
				return new WallMeshOwner(WallMeshOwnerKind.Room, Math.Min(first.Id, second.Id));
			if (first.Kind == GrayboxBoundarySpaceKind.Room)
				return new WallMeshOwner(WallMeshOwnerKind.Room, first.Id);
			if (second.Kind == GrayboxBoundarySpaceKind.Room)
				return new WallMeshOwner(WallMeshOwnerKind.Room, second.Id);
			return new WallMeshOwner(WallMeshOwnerKind.Exterior, -1);
		}

		private static int ApplyDoorways(
			DoorwayLayout layout,
			IReadOnlyDictionary<GridEdge, BoundaryRecord> boundaryByEdge,
			ICollection<InvalidDoorwayReference> invalidDoorways,
			ICollection<MergedWallSection> lintels)
		{
			List<PlacedDoorway> ordered = new List<PlacedDoorway>(layout.Doorways);
			ordered.Sort((a, b) => a.Id.CompareTo(b.Id));
			HashSet<GridEdge> claimedEdges = new HashSet<GridEdge>();
			int accepted = 0;
			for (int i = 0; i < ordered.Count; i++)
			{
				PlacedDoorway doorway = ordered[i];
				List<GridEdge> edges = new List<GridEdge>();
				for (int edgeIndex = 0; edgeIndex < doorway.Candidate.Edges.Count; edgeIndex++)
					edges.Add(doorway.Candidate.Edges[edgeIndex].Edge);
				string failure;
				List<BoundaryRecord> records;
				if (!TryValidateDoorway(doorway, edges, boundaryByEdge, claimedEdges, out records, out failure))
				{
					invalidDoorways.Add(new InvalidDoorwayReference(doorway.Id, failure, edges));
					continue;
				}

				for (int edgeIndex = 0; edgeIndex < records.Count; edgeIndex++)
				{
					records[edgeIndex].OpeningDoorwayId = doorway.Id;
					claimedEdges.Add(records[edgeIndex].Edge);
				}
				lintels.Add(CreateLintel(doorway.Id, records));
				accepted++;
			}
			return accepted;
		}

		private static bool TryValidateDoorway(
			PlacedDoorway doorway,
			IList<GridEdge> edges,
			IReadOnlyDictionary<GridEdge, BoundaryRecord> boundaryByEdge,
			ISet<GridEdge> claimedEdges,
			out List<BoundaryRecord> records,
			out string failure)
		{
			records = new List<BoundaryRecord>();
			failure = string.Empty;
			if (edges.Count == 0 || edges.Count != doorway.WidthCells)
			{
				failure = "stored opening width does not match its edge collection";
				return false;
			}
			HashSet<GridEdge> unique = new HashSet<GridEdge>();
			for (int i = 0; i < edges.Count; i++)
			{
				BoundaryRecord boundary;
				if (!DoorwayCellsMatchEdge(doorway.Candidate.Edges[i]))
				{
					failure = $"stored adjacent cells do not match edge {edges[i]}";
					return false;
				}
				if (!unique.Add(edges[i]))
				{
					failure = $"edge {edges[i]} is duplicated within the doorway";
					return false;
				}
				if (!boundaryByEdge.TryGetValue(edges[i], out boundary))
				{
					failure = $"edge {edges[i]} is not a required wall boundary";
					return false;
				}
				if (!SpacesMatch(boundary, doorway.FirstSpace, doorway.SecondSpace))
				{
					failure = $"edge {edges[i]} does not separate {doorway.FirstSpace} and {doorway.SecondSpace}";
					return false;
				}
				if (claimedEdges.Contains(edges[i]))
				{
					failure = $"edge {edges[i]} overlaps an earlier accepted doorway";
					return false;
				}
				records.Add(boundary);
			}

			BoundaryOrientation orientation = records[0].Edge.Orientation;
			int line = EdgeLine(records[0].Edge);
			WallMeshOwner owner = records[0].Owner;
			records.Sort((a, b) => EdgePosition(a.Edge).CompareTo(EdgePosition(b.Edge)));
			for (int i = 0; i < records.Count; i++)
			{
				if (records[i].Edge.Orientation != orientation || EdgeLine(records[i].Edge) != line || !records[i].Owner.Equals(owner))
				{
					failure = "opening edges do not share one orientation, grid line, and wall owner";
					return false;
				}
				if (i > 0 && EdgePosition(records[i].Edge) != EdgePosition(records[i - 1].Edge) + 1)
				{
					failure = "opening edges are not one contiguous interval";
					return false;
				}
			}
			return true;
		}

		private static bool DoorwayCellsMatchEdge(DoorwayEdge doorwayEdge)
		{
			GridEdge edge = doorwayEdge.Edge;
			Vector2Int firstExpected;
			Vector2Int secondExpected;
			if (edge.Orientation == BoundaryOrientation.Horizontal)
			{
				firstExpected = new Vector2Int(edge.LowerLeft.x, edge.LowerLeft.y - 1);
				secondExpected = edge.LowerLeft;
			}
			else
			{
				firstExpected = new Vector2Int(edge.LowerLeft.x - 1, edge.LowerLeft.y);
				secondExpected = edge.LowerLeft;
			}
			return (doorwayEdge.FirstCell == firstExpected && doorwayEdge.SecondCell == secondExpected) ||
			       (doorwayEdge.FirstCell == secondExpected && doorwayEdge.SecondCell == firstExpected);
		}

		private static bool SpacesMatch(BoundaryRecord boundary, NavigationSpace first, NavigationSpace second)
		{
			return (Matches(boundary.FirstSpace, first) && Matches(boundary.SecondSpace, second)) ||
			       (Matches(boundary.FirstSpace, second) && Matches(boundary.SecondSpace, first));
		}

		private static bool Matches(GrayboxBoundarySpace boundary, NavigationSpace navigation)
		{
			return navigation.Kind == NavigationSpaceKind.Room
				? boundary.Kind == GrayboxBoundarySpaceKind.Room && boundary.Id == navigation.Id
				: boundary.Kind == GrayboxBoundarySpaceKind.CorridorComponent && boundary.Id == navigation.Id;
		}

		private static MergedWallSection CreateLintel(int doorwayId, IList<BoundaryRecord> records)
		{
			return new MergedWallSection(
				records[0].Edge,
				records.Count,
				records[0].Owner,
				WallSectionKind.Lintel,
				doorwayId);
		}

		private static List<WallBoundaryEdge> CreateBoundaryModels(
			IReadOnlyDictionary<GridEdge, BoundaryRecord> boundaryByEdge)
		{
			List<BoundaryRecord> records = new List<BoundaryRecord>(boundaryByEdge.Values);
			records.Sort(CompareBoundaryRecords);
			List<WallBoundaryEdge> result = new List<WallBoundaryEdge>(records.Count);
			for (int i = 0; i < records.Count; i++)
			{
				BoundaryRecord record = records[i];
				result.Add(new WallBoundaryEdge(record.Edge, record.FirstSpace, record.SecondSpace, record.Owner, record.OpeningDoorwayId));
			}
			return result;
		}

		private static List<MergedWallSection> MergeSolidSections(
			IReadOnlyDictionary<GridEdge, BoundaryRecord> boundaryByEdge)
		{
			Dictionary<SectionLineKey, List<int>> positionsByLine = new Dictionary<SectionLineKey, List<int>>();
			foreach (BoundaryRecord record in boundaryByEdge.Values)
			{
				if (record.OpeningDoorwayId != NoDoorway) continue;
				SectionLineKey key = new SectionLineKey(record.Owner, record.Edge.Orientation, EdgeLine(record.Edge));
				List<int> positions;
				if (!positionsByLine.TryGetValue(key, out positions))
				{
					positions = new List<int>();
					positionsByLine.Add(key, positions);
				}
				positions.Add(EdgePosition(record.Edge));
			}

			List<MergedWallSection> sections = new List<MergedWallSection>();
			foreach (KeyValuePair<SectionLineKey, List<int>> pair in positionsByLine)
			{
				List<int> positions = pair.Value;
				positions.Sort();
				int start = positions[0];
				int previous = start;
				for (int i = 1; i <= positions.Count; i++)
				{
					if (i < positions.Count && positions[i] == previous + 1)
					{
						previous = positions[i];
						continue;
					}
					Vector2Int lowerLeft = pair.Key.Orientation == BoundaryOrientation.Horizontal
						? new Vector2Int(start, pair.Key.Line)
						: new Vector2Int(pair.Key.Line, start);
					sections.Add(new MergedWallSection(
						new GridEdge(lowerLeft, pair.Key.Orientation),
						previous - start + 1,
						pair.Key.Owner,
						WallSectionKind.FullHeight,
						NoDoorway));
					if (i < positions.Count)
					{
						start = positions[i];
						previous = start;
					}
				}
			}
			return sections;
		}

		private static List<WallMeshOwner> CollectOwners(IReadOnlyList<MergedWallSection> sections)
		{
			HashSet<WallMeshOwner> unique = new HashSet<WallMeshOwner>();
			for (int i = 0; i < sections.Count; i++) unique.Add(sections[i].Owner);
			List<WallMeshOwner> owners = new List<WallMeshOwner>(unique);
			owners.Sort(CompareOwners);
			return owners;
		}

		private static int CompareBoundaryRecords(BoundaryRecord a, BoundaryRecord b)
		{
			int orientation = a.Edge.Orientation.CompareTo(b.Edge.Orientation);
			if (orientation != 0) return orientation;
			int line = EdgeLine(a.Edge).CompareTo(EdgeLine(b.Edge));
			return line != 0 ? line : EdgePosition(a.Edge).CompareTo(EdgePosition(b.Edge));
		}

		private static int CompareSections(MergedWallSection a, MergedWallSection b)
		{
			int owner = CompareOwners(a.Owner, b.Owner);
			if (owner != 0) return owner;
			int orientation = a.Orientation.CompareTo(b.Orientation);
			if (orientation != 0) return orientation;
			int line = EdgeLine(a.StartEdge).CompareTo(EdgeLine(b.StartEdge));
			if (line != 0) return line;
			int position = EdgePosition(a.StartEdge).CompareTo(EdgePosition(b.StartEdge));
			return position != 0 ? position : a.Kind.CompareTo(b.Kind);
		}

		private static int CompareOwners(WallMeshOwner a, WallMeshOwner b)
		{
			int kind = a.Kind.CompareTo(b.Kind);
			return kind != 0 ? kind : a.RoomId.CompareTo(b.RoomId);
		}

		private static int EdgeLine(GridEdge edge) => edge.Orientation == BoundaryOrientation.Horizontal ? edge.LowerLeft.y : edge.LowerLeft.x;
		private static int EdgePosition(GridEdge edge) => edge.Orientation == BoundaryOrientation.Horizontal ? edge.LowerLeft.x : edge.LowerLeft.y;

		private sealed class BoundaryRecord
		{
			public GridEdge Edge { get; }
			public GrayboxBoundarySpace FirstSpace { get; }
			public GrayboxBoundarySpace SecondSpace { get; }
			public WallMeshOwner Owner { get; }
			public int OpeningDoorwayId { get; set; }

			public BoundaryRecord(GridEdge edge, GrayboxBoundarySpace firstSpace, GrayboxBoundarySpace secondSpace, WallMeshOwner owner)
			{
				Edge = edge;
				FirstSpace = firstSpace;
				SecondSpace = secondSpace;
				Owner = owner;
				OpeningDoorwayId = NoDoorway;
			}
		}

		private readonly struct SectionLineKey : IEquatable<SectionLineKey>
		{
			public WallMeshOwner Owner { get; }
			public BoundaryOrientation Orientation { get; }
			public int Line { get; }

			public SectionLineKey(WallMeshOwner owner, BoundaryOrientation orientation, int line)
			{
				Owner = owner;
				Orientation = orientation;
				Line = line;
			}

			public bool Equals(SectionLineKey other) => Owner.Equals(other.Owner) && Orientation == other.Orientation && Line == other.Line;
			public override bool Equals(object obj) => obj is SectionLineKey && Equals((SectionLineKey)obj);
			public override int GetHashCode() => ((Owner.GetHashCode() * 397) ^ (int)Orientation) * 397 ^ Line;
		}
	}
}
