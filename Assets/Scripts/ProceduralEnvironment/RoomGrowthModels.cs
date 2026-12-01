using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	public enum RoomGrowthPhase
	{
		OrdinaryGrowth,
		CoverageCleanup,
		Completed,
		Failed
	}

	public sealed class RoomExpansionPatch
	{
		private readonly ReadOnlyCollection<Vector2Int> cells;
		private readonly ReadOnlyCollection<Vector2Int> addedCells;

		public int RoomId { get; }
		public int ClusterId { get; }
		public CardinalDirection Direction { get; }
		public int Width { get; }
		public int Depth { get; }
		public IReadOnlyList<Vector2Int> Cells => cells;
		public IReadOnlyList<Vector2Int> AddedCells => addedCells;
		public int SharedExistingEdges { get; }
		public float CompactnessComponent { get; }
		public float NeckResistanceComponent { get; }
		public float TargetFitComponent { get; }
		public float OvershootComponent { get; }
		public float StrandingComponent { get; }
		public float TotalScore { get; }
		public bool IsCleanupClaim { get; }

		internal RoomExpansionPatch(
			int roomId,
			int clusterId,
			CardinalDirection direction,
			int width,
			int depth,
			IList<Vector2Int> cells,
			IList<Vector2Int> addedCells,
			int sharedExistingEdges,
			float compactnessComponent,
			float neckResistanceComponent,
			float targetFitComponent,
			float overshootComponent,
			float strandingComponent,
			float totalScore,
			bool isCleanupClaim)
		{
			RoomId = roomId;
			ClusterId = clusterId;
			Direction = direction;
			Width = width;
			Depth = depth;
			this.cells = new List<Vector2Int>(cells).AsReadOnly();
			this.addedCells = new List<Vector2Int>(addedCells).AsReadOnly();
			SharedExistingEdges = sharedExistingEdges;
			CompactnessComponent = compactnessComponent;
			NeckResistanceComponent = neckResistanceComponent;
			TargetFitComponent = targetFitComponent;
			OvershootComponent = overshootComponent;
			StrandingComponent = strandingComponent;
			TotalScore = totalScore;
			IsCleanupClaim = isCleanupClaim;
		}
	}

	public sealed class RoomGrowthRejectionSummary
	{
		public int OutOfBounds { get; }
		public int Corridor { get; }
		public int ForeignCluster { get; }
		public int OtherRoom { get; }
		public int OtherOccupied { get; }
		public int NoNewTerritory { get; }
		public int NoExistingContact { get; }
		public int Duplicate { get; }
		public int CommitInvalidated { get; }
		public int Total => OutOfBounds + Corridor + ForeignCluster + OtherRoom +
		                    OtherOccupied + NoNewTerritory + NoExistingContact +
		                    Duplicate + CommitInvalidated;

		internal RoomGrowthRejectionSummary(RoomGrowthRejectionCounter source)
		{
			OutOfBounds = source.OutOfBounds;
			Corridor = source.Corridor;
			ForeignCluster = source.ForeignCluster;
			OtherRoom = source.OtherRoom;
			OtherOccupied = source.OtherOccupied;
			NoNewTerritory = source.NoNewTerritory;
			NoExistingContact = source.NoExistingContact;
			Duplicate = source.Duplicate;
			CommitInvalidated = source.CommitInvalidated;
		}
	}

	public sealed class RoomGrowthMetrics
	{
		private readonly ReadOnlyCollection<string> warnings;

		public int RoomId { get; }
		public int ClusterId { get; }
		public int TargetArea { get; }
		public int ActualArea { get; }
		public int AreaDifference => ActualArea - TargetArea;
		public int SuccessfulExpansions { get; }
		public int CleanupClaims { get; }
		public RectInt Bounds { get; }
		public bool IsConnected { get; }
		public int OneCellProjectionCount { get; }
		public float BoundingAspectRatio { get; }
		public float BoundingFillRatio { get; }
		public RoomGrowthStatus Status { get; }
		public IReadOnlyList<string> Warnings => warnings;

		internal RoomGrowthMetrics(
			FloorRoom room,
			RectInt bounds,
			bool isConnected,
			int oneCellProjectionCount,
			float boundingAspectRatio,
			float boundingFillRatio,
			IList<string> warnings)
		{
			RoomId = room.Id;
			ClusterId = room.ClusterId;
			TargetArea = room.TargetArea;
			ActualArea = room.CurrentArea;
			SuccessfulExpansions = room.SuccessfulExpansions;
			CleanupClaims = room.CleanupClaims;
			Bounds = bounds;
			IsConnected = isConnected;
			OneCellProjectionCount = oneCellProjectionCount;
			BoundingAspectRatio = boundingAspectRatio;
			BoundingFillRatio = boundingFillRatio;
			Status = room.GrowthStatus;
			this.warnings = new List<string>(warnings).AsReadOnly();
		}
	}

	public sealed class ClusterSubdivisionMetrics
	{
		public int ClusterId { get; }
		public int RoomCount { get; }
		public int OriginalArea { get; }
		public int AssignedRoomArea { get; }
		public int CleanupClaims { get; }
		public int RemainingClusterCells => Math.Max(0, OriginalArea - AssignedRoomArea);
		public bool CoverageComplete { get; }
		public string FailureReason { get; }

		internal ClusterSubdivisionMetrics(
			int clusterId,
			int roomCount,
			int originalArea,
			int assignedRoomArea,
			int cleanupClaims,
			bool coverageComplete,
			string failureReason)
		{
			ClusterId = clusterId;
			RoomCount = roomCount;
			OriginalArea = originalArea;
			AssignedRoomArea = assignedRoomArea;
			CleanupClaims = cleanupClaims;
			CoverageComplete = coverageComplete;
			FailureReason = failureReason ?? string.Empty;
		}
	}

	public sealed class RoomSharedBoundary
	{
		private readonly ReadOnlyCollection<CardinalDirection> sidesOnFirstRoom;

		public int FirstRoomId { get; }
		public int SecondRoomId { get; }
		public int SharedEdgeCount { get; }
		public IReadOnlyList<CardinalDirection> SidesOnFirstRoom => sidesOnFirstRoom;

		internal RoomSharedBoundary(
			int firstRoomId,
			int secondRoomId,
			int sharedEdgeCount,
			IList<CardinalDirection> sides)
		{
			FirstRoomId = firstRoomId;
			SecondRoomId = secondRoomId;
			SharedEdgeCount = sharedEdgeCount;
			sidesOnFirstRoom = new List<CardinalDirection>(sides).AsReadOnly();
		}
	}

	public sealed class RoomCorridorBoundary
	{
		private readonly ReadOnlyCollection<CardinalDirection> roomSides;

		public int RoomId { get; }
		public int SharedEdgeCount { get; }
		public IReadOnlyList<CardinalDirection> RoomSides => roomSides;

		internal RoomCorridorBoundary(
			int roomId,
			int sharedEdgeCount,
			IList<CardinalDirection> sides)
		{
			RoomId = roomId;
			SharedEdgeCount = sharedEdgeCount;
			roomSides = new List<CardinalDirection>(sides).AsReadOnly();
		}
	}

	public sealed class RoomGrowthReport
	{
		private readonly ReadOnlyCollection<RoomGrowthMetrics> roomMetrics;
		private readonly ReadOnlyCollection<ClusterSubdivisionMetrics> clusterMetrics;
		private readonly ReadOnlyCollection<RoomSharedBoundary> roomBoundaries;
		private readonly ReadOnlyCollection<RoomCorridorBoundary> corridorBoundaries;

		public RoomGrowthPhase Phase { get; }
		public int OrdinaryGrowthIterations { get; }
		public int SuccessfulExpansions { get; }
		public int CleanupClaims { get; }
		public bool SafetyLimitReached { get; }
		public bool IsComplete { get; }
		public string FailureReason { get; }
		public RoomGrowthRejectionSummary Rejections { get; }
		public IReadOnlyList<RoomGrowthMetrics> RoomMetrics => roomMetrics;
		public IReadOnlyList<ClusterSubdivisionMetrics> ClusterMetrics => clusterMetrics;
		public IReadOnlyList<RoomSharedBoundary> RoomBoundaries => roomBoundaries;
		public IReadOnlyList<RoomCorridorBoundary> CorridorBoundaries => corridorBoundaries;

		internal RoomGrowthReport(
			RoomGrowthPhase phase,
			int ordinaryGrowthIterations,
			int successfulExpansions,
			int cleanupClaims,
			bool safetyLimitReached,
			bool isComplete,
			string failureReason,
			RoomGrowthRejectionSummary rejections,
			IList<RoomGrowthMetrics> roomMetrics,
			IList<ClusterSubdivisionMetrics> clusterMetrics,
			IList<RoomSharedBoundary> roomBoundaries,
			IList<RoomCorridorBoundary> corridorBoundaries)
		{
			Phase = phase;
			OrdinaryGrowthIterations = ordinaryGrowthIterations;
			SuccessfulExpansions = successfulExpansions;
			CleanupClaims = cleanupClaims;
			SafetyLimitReached = safetyLimitReached;
			IsComplete = isComplete;
			FailureReason = failureReason ?? string.Empty;
			Rejections = rejections;
			this.roomMetrics = new List<RoomGrowthMetrics>(roomMetrics).AsReadOnly();
			this.clusterMetrics = new List<ClusterSubdivisionMetrics>(clusterMetrics).AsReadOnly();
			this.roomBoundaries = new List<RoomSharedBoundary>(roomBoundaries).AsReadOnly();
			this.corridorBoundaries = new List<RoomCorridorBoundary>(corridorBoundaries).AsReadOnly();
		}
	}

	public sealed class RoomSubdivisionLayout
	{
		private readonly ReadOnlyCollection<FloorRoom> rooms;

		public RoomPlanningLayout RoomPlanningLayout { get; }
		public FloorGrid Grid => RoomPlanningLayout.Grid;
		public IReadOnlyList<FloorCorridor> Corridors => RoomPlanningLayout.Corridors;
		public IReadOnlyList<FloorCluster> Clusters => RoomPlanningLayout.Clusters;
		public IReadOnlyList<FloorRoom> Rooms => rooms;
		public RoomGrowthReport Report { get; }

		internal RoomSubdivisionLayout(
			RoomPlanningLayout roomPlanningLayout,
			IList<FloorRoom> rooms,
			RoomGrowthReport report)
		{
			RoomPlanningLayout = roomPlanningLayout ??
			                     throw new ArgumentNullException(nameof(roomPlanningLayout));
			this.rooms = new List<FloorRoom>(rooms).AsReadOnly();
			Report = report ?? throw new ArgumentNullException(nameof(report));
		}
	}

	internal sealed class RoomGrowthRejectionCounter
	{
		public int OutOfBounds;
		public int Corridor;
		public int ForeignCluster;
		public int OtherRoom;
		public int OtherOccupied;
		public int NoNewTerritory;
		public int NoExistingContact;
		public int Duplicate;
		public int CommitInvalidated;
	}
}
