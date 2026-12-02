using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	public enum BoundaryOrientation
	{
		Horizontal,
		Vertical
	}

	public enum NavigationSpaceKind
	{
		Room,
		CorridorComponent
	}

	public enum DoorwayPurpose
	{
		InternalClusterBackbone,
		GlobalBackbone,
		RequiredEntrance,
		CorridorFrontage,
		LocalLoop,
		LongShortcut
	}

	public enum DoorwayPlacementPhase
	{
		InternalClusterConnectivity,
		GlobalConnectivity,
		MinimumEntrances,
		CorridorFrontage,
		OptionalConnections,
		Completed,
		Failed
	}

	public enum DoorwayGenerationStatus
	{
		InProgress,
		Successful,
		Unsuccessful,
		Failed
	}

	public enum DoorwayConstraintFailureKind
	{
		GeometryImpossible,
		ConfigurationConflict,
		BoundedSearchExhausted
	}

	public readonly struct GridEdge : IEquatable<GridEdge>
	{
		public Vector2Int LowerLeft { get; }
		public BoundaryOrientation Orientation { get; }

		public GridEdge(Vector2Int lowerLeft, BoundaryOrientation orientation)
		{
			LowerLeft = lowerLeft;
			Orientation = orientation;
		}

		public bool Equals(GridEdge other)
		{
			return LowerLeft == other.LowerLeft && Orientation == other.Orientation;
		}

		public override bool Equals(object obj)
		{
			return obj is GridEdge && Equals((GridEdge)obj);
		}

		public override int GetHashCode()
		{
			unchecked
			{
				return (LowerLeft.GetHashCode() * 397) ^ (int)Orientation;
			}
		}

		public override string ToString()
		{
			return $"{Orientation} edge at {LowerLeft}";
		}
	}

	public readonly struct NavigationSpace : IEquatable<NavigationSpace>
	{
		public NavigationSpaceKind Kind { get; }
		public int Id { get; }

		public NavigationSpace(NavigationSpaceKind kind, int id)
		{
			if (id < 0)
			{
				throw new ArgumentOutOfRangeException(nameof(id), id, "Navigation space IDs cannot be negative.");
			}

			Kind = kind;
			Id = id;
		}

		public bool Equals(NavigationSpace other)
		{
			return Kind == other.Kind && Id == other.Id;
		}

		public override bool Equals(object obj)
		{
			return obj is NavigationSpace && Equals((NavigationSpace)obj);
		}

		public override int GetHashCode()
		{
			return ((int)Kind * 397) ^ Id;
		}

		public override string ToString()
		{
			return Kind == NavigationSpaceKind.Room ? $"Room {Id}" : $"Corridor component {Id}";
		}
	}

	public sealed class DoorwayEdge
	{
		public GridEdge Edge { get; }
		public Vector2Int FirstCell { get; }
		public Vector2Int SecondCell { get; }

		internal DoorwayEdge(GridEdge edge, Vector2Int firstCell, Vector2Int secondCell)
		{
			Edge = edge;
			FirstCell = firstCell;
			SecondCell = secondCell;
		}
	}

	public sealed class CorridorComponent
	{
		private readonly ReadOnlyCollection<Vector2Int> cells;

		public int Id { get; }
		public IReadOnlyList<Vector2Int> Cells => cells;

		internal CorridorComponent(int id, IList<Vector2Int> cells)
		{
			Id = id;
			this.cells = new List<Vector2Int>(cells).AsReadOnly();
		}
	}

	public sealed class RoomCorridorFrontage
	{
		private readonly ReadOnlyCollection<int> corridorComponentIds;

		public int RoomId { get; }
		public int TotalPerimeterEdges { get; }
		public int CorridorAdjacentEdges { get; }
		public float FrontageProportion { get; }
		public int UsableCorridorEdges { get; }
		public int CorridorSegmentCount { get; }
		public int MaximumNonconflictingDoorCapacity { get; }
		public IReadOnlyList<int> CorridorComponentIds => corridorComponentIds;

		internal RoomCorridorFrontage(
			int roomId,
			int totalPerimeterEdges,
			int corridorAdjacentEdges,
			int usableCorridorEdges,
			int corridorSegmentCount,
			int maximumNonconflictingDoorCapacity,
			IList<int> corridorComponentIds)
		{
			RoomId = roomId;
			TotalPerimeterEdges = totalPerimeterEdges;
			CorridorAdjacentEdges = corridorAdjacentEdges;
			FrontageProportion = totalPerimeterEdges == 0
				? 0f
				: corridorAdjacentEdges / (float)totalPerimeterEdges;
			UsableCorridorEdges = usableCorridorEdges;
			CorridorSegmentCount = corridorSegmentCount;
			MaximumNonconflictingDoorCapacity = maximumNonconflictingDoorCapacity;
			this.corridorComponentIds = new List<int>(corridorComponentIds).AsReadOnly();
		}
	}

	public sealed class SharedBoundarySegment
	{
		private readonly ReadOnlyCollection<DoorwayEdge> edges;

		public int Id { get; }
		public NavigationSpace FirstSpace { get; }
		public NavigationSpace SecondSpace { get; }
		public BoundaryOrientation Orientation { get; }
		public GridEdge StartEdge => edges[0].Edge;
		public GridEdge EndEdge => edges[edges.Count - 1].Edge;
		public int Length => edges.Count;
		public CardinalDirection? SideOnFirstRoom { get; }
		public CardinalDirection? SideOnSecondRoom { get; }
		public IReadOnlyList<DoorwayEdge> Edges => edges;

		internal SharedBoundarySegment(
			int id,
			NavigationSpace firstSpace,
			NavigationSpace secondSpace,
			BoundaryOrientation orientation,
			CardinalDirection? sideOnFirstRoom,
			CardinalDirection? sideOnSecondRoom,
			IList<DoorwayEdge> edges)
		{
			Id = id;
			FirstSpace = firstSpace;
			SecondSpace = secondSpace;
			Orientation = orientation;
			SideOnFirstRoom = sideOnFirstRoom;
			SideOnSecondRoom = sideOnSecondRoom;
			this.edges = new List<DoorwayEdge>(edges).AsReadOnly();
		}
	}

	public sealed class DoorwayCandidate
	{
		private readonly ReadOnlyCollection<DoorwayEdge> edges;

		public int Id { get; }
		public int ConnectionId { get; internal set; }
		public int BoundarySegmentId { get; }
		public NavigationSpace FirstSpace { get; }
		public NavigationSpace SecondSpace { get; }
		public GridEdge StartEdge => edges[0].Edge;
		public BoundaryOrientation Orientation => StartEdge.Orientation;
		public int WidthCells => edges.Count;
		public CardinalDirection? SideOnFirstRoom { get; }
		public CardinalDirection? SideOnSecondRoom { get; }
		public float EndpointClearanceQuality { get; }
		public float LocalClearanceQuality { get; }
		public int ProjectionCellCount { get; }
		public IReadOnlyList<DoorwayEdge> Edges => edges;

		internal DoorwayCandidate(
			int id,
			int boundarySegmentId,
			NavigationSpace firstSpace,
			NavigationSpace secondSpace,
			CardinalDirection? sideOnFirstRoom,
			CardinalDirection? sideOnSecondRoom,
			float endpointClearanceQuality,
			float localClearanceQuality,
			int projectionCellCount,
			IList<DoorwayEdge> edges)
		{
			Id = id;
			ConnectionId = -1;
			BoundarySegmentId = boundarySegmentId;
			FirstSpace = firstSpace;
			SecondSpace = secondSpace;
			SideOnFirstRoom = sideOnFirstRoom;
			SideOnSecondRoom = sideOnSecondRoom;
			EndpointClearanceQuality = endpointClearanceQuality;
			LocalClearanceQuality = localClearanceQuality;
			ProjectionCellCount = projectionCellCount;
			this.edges = new List<DoorwayEdge>(edges).AsReadOnly();
		}
	}

	public sealed class PotentialDoorwayConnection
	{
		private readonly ReadOnlyCollection<DoorwayCandidate> candidates;

		public int Id { get; }
		public NavigationSpace FirstSpace { get; }
		public NavigationSpace SecondSpace { get; }
		public IReadOnlyList<DoorwayCandidate> Candidates => candidates;

		internal PotentialDoorwayConnection(
			int id,
			NavigationSpace firstSpace,
			NavigationSpace secondSpace,
			IList<DoorwayCandidate> candidates)
		{
			Id = id;
			FirstSpace = firstSpace;
			SecondSpace = secondSpace;
			this.candidates = new List<DoorwayCandidate>(candidates).AsReadOnly();
			for (int i = 0; i < candidates.Count; i++)
			{
				candidates[i].ConnectionId = id;
			}
		}
	}

	public sealed class PlacedDoorway
	{
		public int Id { get; }
		public DoorwayCandidate Candidate { get; }
		public DoorwayPurpose Purpose { get; }
		public int ExistingRouteLength { get; }
		public int ShortcutSavings { get; }
		public NavigationSpace FirstSpace => Candidate.FirstSpace;
		public NavigationSpace SecondSpace => Candidate.SecondSpace;
		public GridEdge StartEdge => Candidate.StartEdge;
		public BoundaryOrientation Orientation => Candidate.Orientation;
		public int WidthCells => Candidate.WidthCells;
		public int BoundarySegmentId => Candidate.BoundarySegmentId;
		public int CandidateId => Candidate.Id;

		internal PlacedDoorway(
			int id,
			DoorwayCandidate candidate,
			DoorwayPurpose purpose,
			int existingRouteLength,
			int shortcutSavings)
		{
			Id = id;
			Candidate = candidate;
			Purpose = purpose;
			ExistingRouteLength = existingRouteLength;
			ShortcutSavings = shortcutSavings;
		}
	}

	public sealed class DoorwayAnalysis
	{
		private readonly ReadOnlyCollection<CorridorComponent> corridorComponents;
		private readonly ReadOnlyCollection<SharedBoundarySegment> boundarySegments;
		private readonly ReadOnlyCollection<PotentialDoorwayConnection> connections;
		private readonly ReadOnlyCollection<DoorwayCandidate> candidates;
		private readonly ReadOnlyCollection<RoomCorridorFrontage> roomFrontages;
		private readonly Dictionary<int, RoomCorridorFrontage> frontageByRoom =
			new Dictionary<int, RoomCorridorFrontage>();

		public RoomSubdivisionLayout SourceLayout { get; }
		public FloorGrid Grid => SourceLayout.Grid;
		public IReadOnlyList<FloorRoom> Rooms => SourceLayout.Rooms;
		public IReadOnlyList<CorridorComponent> CorridorComponents => corridorComponents;
		public IReadOnlyList<SharedBoundarySegment> BoundarySegments => boundarySegments;
		public IReadOnlyList<PotentialDoorwayConnection> Connections => connections;
		public IReadOnlyList<DoorwayCandidate> Candidates => candidates;
		public IReadOnlyList<RoomCorridorFrontage> RoomFrontages => roomFrontages;
		public int WidthRejections { get; }
		public int CornerClearanceRejections { get; }

		internal DoorwayAnalysis(
			RoomSubdivisionLayout sourceLayout,
			IList<CorridorComponent> corridorComponents,
			IList<SharedBoundarySegment> boundarySegments,
			IList<PotentialDoorwayConnection> connections,
			IList<DoorwayCandidate> candidates,
			IList<RoomCorridorFrontage> roomFrontages,
			int widthRejections,
			int cornerClearanceRejections)
		{
			SourceLayout = sourceLayout ?? throw new ArgumentNullException(nameof(sourceLayout));
			this.corridorComponents = new List<CorridorComponent>(corridorComponents).AsReadOnly();
			this.boundarySegments = new List<SharedBoundarySegment>(boundarySegments).AsReadOnly();
			this.connections = new List<PotentialDoorwayConnection>(connections).AsReadOnly();
			this.candidates = new List<DoorwayCandidate>(candidates).AsReadOnly();
			this.roomFrontages = new List<RoomCorridorFrontage>(roomFrontages).AsReadOnly();
			for (int i = 0; i < roomFrontages.Count; i++)
			{
				frontageByRoom.Add(roomFrontages[i].RoomId, roomFrontages[i]);
			}
			WidthRejections = widthRejections;
			CornerClearanceRejections = cornerClearanceRejections;
		}

		public bool TryGetRoomFrontage(int roomId, out RoomCorridorFrontage frontage)
		{
			return frontageByRoom.TryGetValue(roomId, out frontage);
		}
	}
}
