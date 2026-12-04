using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	public enum GrayboxBoundarySpaceKind
	{
		Room,
		CorridorComponent,
		Void,
		Exterior
	}

	public enum WallMeshOwnerKind
	{
		Room,
		Exterior
	}

	public enum WallSectionKind
	{
		FullHeight,
		Lintel
	}

	public sealed class GrayboxGeometryParameters
	{
		public float WallHeight { get; }
		public float WallThickness { get; }
		public float DoorwayHeight { get; }
		public float FloorElevation { get; }
		public float CeilingElevation { get; }
		public bool GenerateCeiling { get; }
		public bool CeilingVisible { get; }
		public bool GenerateColliders { get; }
		public bool GeometryVisible { get; }
		public Material FloorGrayboxMaterial { get; }
		public Material WallGrayboxMaterial { get; }
		public Material CeilingGrayboxMaterial { get; }
		public Material GrayboxMaterial => WallGrayboxMaterial;
		public PhysicMaterial FloorPhysicsMaterial { get; }
		public PhysicMaterial WallPhysicsMaterial { get; }
		public PhysicMaterial CeilingPhysicsMaterial { get; }
		public int FloorLayer { get; }
		public int WallLayer { get; }
		public int CeilingLayer { get; }
		public bool EnableWallSmoothing { get; }
		public float SmoothingProbability { get; }
		public int SmoothingSeed { get; }
		public int MinimumStairSpanCells { get; }
		public int MinimumStairLegCount { get; }
		public int MaximumStairLegCells { get; }
		public float MaximumSmoothingDeviationCells { get; }
		public int DoorwayKeepoutCells { get; }
		public float MinimumDiagonalAngle { get; }
		public float MinimumWallClearanceCells { get; }

		internal GrayboxGeometryParameters(GrayboxGeometrySettings settings)
		{
			WallHeight = settings.WallHeight;
			WallThickness = settings.WallThickness;
			DoorwayHeight = settings.DoorwayHeight;
			FloorElevation = settings.FloorElevation;
			CeilingElevation = settings.CeilingElevation;
			GenerateCeiling = settings.GenerateCeiling;
			CeilingVisible = settings.CeilingVisible;
			GenerateColliders = settings.GenerateColliders;
			GeometryVisible = settings.GeometryVisible;
			FloorGrayboxMaterial = settings.FloorGrayboxMaterial;
			WallGrayboxMaterial = settings.WallGrayboxMaterial;
			CeilingGrayboxMaterial = settings.CeilingGrayboxMaterial;
			FloorPhysicsMaterial = settings.FloorPhysicsMaterial;
			WallPhysicsMaterial = settings.WallPhysicsMaterial;
			CeilingPhysicsMaterial = settings.CeilingPhysicsMaterial;
			FloorLayer = settings.FloorLayer;
			WallLayer = settings.WallLayer;
			CeilingLayer = settings.CeilingLayer;
			EnableWallSmoothing = settings.EnableWallSmoothing;
			SmoothingProbability = settings.SmoothingProbability;
			SmoothingSeed = settings.SmoothingSeed;
			MinimumStairSpanCells = settings.MinimumStairSpanCells;
			MinimumStairLegCount = settings.MinimumStairLegCount;
			MaximumStairLegCells = settings.MaximumStairLegCells;
			MaximumSmoothingDeviationCells = settings.MaximumSmoothingDeviationCells;
			DoorwayKeepoutCells = settings.DoorwayKeepoutCells;
			MinimumDiagonalAngle = settings.MinimumDiagonalAngle;
			MinimumWallClearanceCells = settings.MinimumWallClearanceCells;
		}
	}

	public readonly struct GrayboxBoundarySpace : IEquatable<GrayboxBoundarySpace>
	{
		public GrayboxBoundarySpaceKind Kind { get; }
		public int Id { get; }

		internal GrayboxBoundarySpace(GrayboxBoundarySpaceKind kind, int id)
		{
			Kind = kind;
			Id = id;
		}

		public bool Equals(GrayboxBoundarySpace other) => Kind == other.Kind && Id == other.Id;
		public override bool Equals(object obj) => obj is GrayboxBoundarySpace && Equals((GrayboxBoundarySpace)obj);
		public override int GetHashCode() => ((int)Kind * 397) ^ Id;
		public override string ToString() => Kind == GrayboxBoundarySpaceKind.Room || Kind == GrayboxBoundarySpaceKind.CorridorComponent
			? $"{Kind} {Id}"
			: Kind.ToString();
	}

	public readonly struct WallMeshOwner : IEquatable<WallMeshOwner>
	{
		public WallMeshOwnerKind Kind { get; }
		public int RoomId { get; }

		internal WallMeshOwner(WallMeshOwnerKind kind, int roomId)
		{
			Kind = kind;
			RoomId = kind == WallMeshOwnerKind.Room ? roomId : -1;
		}

		public bool Equals(WallMeshOwner other) => Kind == other.Kind && RoomId == other.RoomId;
		public override bool Equals(object obj) => obj is WallMeshOwner && Equals((WallMeshOwner)obj);
		public override int GetHashCode() => ((int)Kind * 397) ^ RoomId;
		public override string ToString() => Kind == WallMeshOwnerKind.Room ? $"Room {RoomId}" : "Exterior";
	}

	public sealed class WallBoundaryEdge
	{
		public GridEdge Edge { get; }
		public GrayboxBoundarySpace FirstSpace { get; }
		public GrayboxBoundarySpace SecondSpace { get; }
		public WallMeshOwner Owner { get; }
		public int OpeningDoorwayId { get; }
		public bool IsDoorwayOpening => OpeningDoorwayId >= 0;

		internal WallBoundaryEdge(
			GridEdge edge,
			GrayboxBoundarySpace firstSpace,
			GrayboxBoundarySpace secondSpace,
			WallMeshOwner owner,
			int openingDoorwayId)
		{
			Edge = edge;
			FirstSpace = firstSpace;
			SecondSpace = secondSpace;
			Owner = owner;
			OpeningDoorwayId = openingDoorwayId;
		}
	}

	public sealed class MergedWallSection
	{
		public GridEdge StartEdge { get; }
		public int LengthInEdges { get; }
		public BoundaryOrientation Orientation => StartEdge.Orientation;
		public WallMeshOwner Owner { get; }
		public WallSectionKind Kind { get; }
		public int DoorwayId { get; }
		public bool IsLintel => Kind == WallSectionKind.Lintel;

		internal MergedWallSection(
			GridEdge startEdge,
			int lengthInEdges,
			WallMeshOwner owner,
			WallSectionKind kind,
			int doorwayId)
		{
			if (lengthInEdges <= 0)
				throw new ArgumentOutOfRangeException(nameof(lengthInEdges), lengthInEdges, "Wall-section length must be positive.");
			StartEdge = startEdge;
			LengthInEdges = lengthInEdges;
			Owner = owner;
			Kind = kind;
			DoorwayId = doorwayId;
		}
	}

	public sealed class WallPathSection
	{
		private readonly ReadOnlyCollection<Vector2> points;
		private readonly ReadOnlyCollection<GridEdge> sourceEdges;

		public IReadOnlyList<Vector2> Points => points;
		public IReadOnlyList<GridEdge> SourceEdges => sourceEdges;
		public GrayboxBoundarySpace FirstSpace { get; }
		public GrayboxBoundarySpace SecondSpace { get; }
		public WallMeshOwner Owner { get; }
		public WallSectionKind Kind { get; }
		public int DoorwayId { get; }
		public bool IsClosed { get; }
		public bool IsSmoothed { get; }
		public bool IsLintel => Kind == WallSectionKind.Lintel;
		public int SegmentCount => IsClosed ? points.Count : Math.Max(0, points.Count - 1);

		internal WallPathSection(
			IList<Vector2> points,
			IList<GridEdge> sourceEdges,
			GrayboxBoundarySpace firstSpace,
			GrayboxBoundarySpace secondSpace,
			WallMeshOwner owner,
			WallSectionKind kind,
			int doorwayId,
			bool isClosed,
			bool isSmoothed)
		{
			if (points == null) throw new ArgumentNullException(nameof(points));
			if (points.Count < 2) throw new ArgumentException("Wall paths require at least two points.", nameof(points));
			this.points = new List<Vector2>(points).AsReadOnly();
			this.sourceEdges = new List<GridEdge>(sourceEdges ?? throw new ArgumentNullException(nameof(sourceEdges))).AsReadOnly();
			FirstSpace = firstSpace;
			SecondSpace = secondSpace;
			Owner = owner;
			Kind = kind;
			DoorwayId = doorwayId;
			IsClosed = isClosed;
			IsSmoothed = isSmoothed;
		}
	}

	public sealed class InvalidDoorwayReference
	{
		private readonly ReadOnlyCollection<GridEdge> edges;

		public int DoorwayId { get; }
		public string Reason { get; }
		public IReadOnlyList<GridEdge> Edges => edges;

		internal InvalidDoorwayReference(int doorwayId, string reason, IList<GridEdge> edges)
		{
			DoorwayId = doorwayId;
			Reason = reason ?? string.Empty;
			this.edges = new List<GridEdge>(edges).AsReadOnly();
		}
	}

	public sealed class GrayboxGeometryReport
	{
		private readonly ReadOnlyCollection<InvalidDoorwayReference> invalidDoorways;
		private readonly ReadOnlyCollection<string> warnings;

		public int GridWidth { get; }
		public int GridHeight { get; }
		public float PhysicalWidth { get; }
		public float PhysicalDepth { get; }
		public int RoomCount { get; }
		public int DoorwayCount { get; }
		public int AcceptedDoorwayCount { get; }
		public int WallBoundaryCount { get; }
		public int OpeningEdgeCount { get; }
		public int FullHeightSectionCount { get; }
		public int LintelSectionCount { get; }
		public int WallGroupCount { get; }
		public int GeneratedMeshCount { get; }
		public int TotalVertices { get; }
		public int TotalTriangles { get; }
		public int ColliderCount { get; }
		public int WallPathCount { get; }
		public int SmoothingCandidateCount { get; }
		public int SmoothedSpanCount { get; }
		public int SmoothedSourceEdgeCount { get; }
		public int SmoothingDeviationRejectionCount { get; }
		public int SmoothingClearanceRejectionCount { get; }
		public int SmoothingSelectionRejectionCount { get; }
		public int SmoothingOverlapRejectionCount { get; }
		public IReadOnlyList<InvalidDoorwayReference> InvalidDoorways => invalidDoorways;
		public IReadOnlyList<string> Warnings => warnings;
		public bool HasWarnings => warnings.Count > 0 || invalidDoorways.Count > 0;

		internal GrayboxGeometryReport(
			int gridWidth,
			int gridHeight,
			float physicalWidth,
			float physicalDepth,
			int roomCount,
			int doorwayCount,
			int acceptedDoorwayCount,
			int wallBoundaryCount,
			int openingEdgeCount,
			int fullHeightSectionCount,
			int lintelSectionCount,
			int wallGroupCount,
			int generatedMeshCount,
			int totalVertices,
			int totalTriangles,
			int colliderCount,
			int wallPathCount,
			int smoothingCandidateCount,
			int smoothedSpanCount,
			int smoothedSourceEdgeCount,
			int smoothingDeviationRejectionCount,
			int smoothingClearanceRejectionCount,
			int smoothingSelectionRejectionCount,
			int smoothingOverlapRejectionCount,
			IList<InvalidDoorwayReference> invalidDoorways,
			IList<string> warnings)
		{
			GridWidth = gridWidth;
			GridHeight = gridHeight;
			PhysicalWidth = physicalWidth;
			PhysicalDepth = physicalDepth;
			RoomCount = roomCount;
			DoorwayCount = doorwayCount;
			AcceptedDoorwayCount = acceptedDoorwayCount;
			WallBoundaryCount = wallBoundaryCount;
			OpeningEdgeCount = openingEdgeCount;
			FullHeightSectionCount = fullHeightSectionCount;
			LintelSectionCount = lintelSectionCount;
			WallGroupCount = wallGroupCount;
			GeneratedMeshCount = generatedMeshCount;
			TotalVertices = totalVertices;
			TotalTriangles = totalTriangles;
			ColliderCount = colliderCount;
			WallPathCount = wallPathCount;
			SmoothingCandidateCount = smoothingCandidateCount;
			SmoothedSpanCount = smoothedSpanCount;
			SmoothedSourceEdgeCount = smoothedSourceEdgeCount;
			SmoothingDeviationRejectionCount = smoothingDeviationRejectionCount;
			SmoothingClearanceRejectionCount = smoothingClearanceRejectionCount;
			SmoothingSelectionRejectionCount = smoothingSelectionRejectionCount;
			SmoothingOverlapRejectionCount = smoothingOverlapRejectionCount;
			this.invalidDoorways = new List<InvalidDoorwayReference>(invalidDoorways).AsReadOnly();
			this.warnings = new List<string>(warnings).AsReadOnly();
		}
	}

	public sealed class GrayboxGeometryPlan
	{
		private readonly ReadOnlyCollection<WallBoundaryEdge> boundaries;
		private readonly ReadOnlyCollection<MergedWallSection> sections;
		private readonly ReadOnlyCollection<WallPathSection> wallPaths;
		private readonly ReadOnlyCollection<WallMeshOwner> wallOwners;

		public DoorwayLayout SourceLayout { get; }
		public FloorGrid Grid => SourceLayout.Grid;
		public GrayboxGeometryParameters Settings { get; }
		public IReadOnlyList<WallBoundaryEdge> Boundaries => boundaries;
		public IReadOnlyList<MergedWallSection> Sections => sections;
		public IReadOnlyList<WallPathSection> WallPaths => wallPaths;
		public IReadOnlyList<WallMeshOwner> WallOwners => wallOwners;
		public GrayboxGeometryReport Report { get; }

		internal GrayboxGeometryPlan(
			DoorwayLayout sourceLayout,
			GrayboxGeometryParameters settings,
			IList<WallBoundaryEdge> boundaries,
			IList<MergedWallSection> sections,
			IList<WallPathSection> wallPaths,
			IList<WallMeshOwner> wallOwners,
			GrayboxGeometryReport report)
		{
			SourceLayout = sourceLayout ?? throw new ArgumentNullException(nameof(sourceLayout));
			Settings = settings ?? throw new ArgumentNullException(nameof(settings));
			this.boundaries = new List<WallBoundaryEdge>(boundaries).AsReadOnly();
			this.sections = new List<MergedWallSection>(sections).AsReadOnly();
			this.wallPaths = new List<WallPathSection>(wallPaths).AsReadOnly();
			this.wallOwners = new List<WallMeshOwner>(wallOwners).AsReadOnly();
			Report = report ?? throw new ArgumentNullException(nameof(report));
		}
	}
}
