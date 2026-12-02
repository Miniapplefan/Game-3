using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Game3.ProceduralEnvironment
{
	public sealed class DoorwayRejectionSummary
	{
		public int SpacingConflicts { get; }
		public int EntranceLimitConflicts { get; }
		public int RepeatedConnectionConflicts { get; }
		public int MissingExistingRoute { get; }
		public int UnavailableCandidates { get; }
		public int FutureCapacityConflicts { get; }
		public int ConnectivityPreservationConflicts { get; }
		public int Total => SpacingConflicts + EntranceLimitConflicts +
		                    RepeatedConnectionConflicts + MissingExistingRoute +
		                    UnavailableCandidates + FutureCapacityConflicts +
		                    ConnectivityPreservationConflicts;

		internal DoorwayRejectionSummary(DoorwayRejectionCounter source)
		{
			SpacingConflicts = source.SpacingConflicts;
			EntranceLimitConflicts = source.EntranceLimitConflicts;
			RepeatedConnectionConflicts = source.RepeatedConnectionConflicts;
			MissingExistingRoute = source.MissingExistingRoute;
			UnavailableCandidates = source.UnavailableCandidates;
			FutureCapacityConflicts = source.FutureCapacityConflicts;
			ConnectivityPreservationConflicts = source.ConnectivityPreservationConflicts;
		}
	}

	public sealed class DoorwayConstraintFailure
	{
		public DoorwayConstraintFailureKind Kind { get; }
		public int RoomId { get; }
		public int ClusterId { get; }
		public string Message { get; }

		internal DoorwayConstraintFailure(DoorwayConstraintFailureKind kind, int roomId, int clusterId, string message)
		{
			Kind = kind;
			RoomId = roomId;
			ClusterId = clusterId;
			Message = message ?? string.Empty;
		}
	}

	public sealed class RoomDoorwayMetrics
	{
		private readonly ReadOnlyCollection<NavigationSpace> distinctNeighbors;
		private readonly ReadOnlyCollection<CardinalDirection> doorwaySides;
		private readonly ReadOnlyCollection<int> reachedCorridorComponents;
		private readonly ReadOnlyCollection<string> warnings;

		public int RoomId { get; }
		public int ClusterId { get; }
		public int DoorwayCount { get; }
		public int InternalRoomConnections { get; }
		public int CrossClusterConnections { get; }
		public int CorridorConnections { get; }
		public IReadOnlyList<NavigationSpace> DistinctNeighbors => distinctNeighbors;
		public IReadOnlyList<CardinalDirection> DoorwaySides => doorwaySides;
		public IReadOnlyList<int> ReachedCorridorComponents => reachedCorridorComponents;
		public bool HasCorridorAccess => CorridorConnections > 0;
		public int MinimumEntranceDeficit { get; }
		public int TargetEntranceDeficit { get; }
		public bool MeetsMinimumEntrances => MinimumEntranceDeficit == 0;
		public int RemainingPhysicalDoorCapacity { get; }
		public int TotalPerimeterEdges { get; }
		public int CorridorFrontageEdges { get; }
		public float CorridorFrontageProportion { get; }
		public int UsableCorridorFrontageEdges { get; }
		public int DesiredCorridorDoors { get; }
		public bool MeetsCorridorPreference => CorridorConnections >= DesiredCorridorDoors;
		public IReadOnlyList<string> Warnings => warnings;

		internal RoomDoorwayMetrics(
			int roomId,
			int clusterId,
			int doorwayCount,
			int internalRoomConnections,
			int crossClusterConnections,
			int corridorConnections,
			IList<NavigationSpace> distinctNeighbors,
			IList<CardinalDirection> doorwaySides,
			IList<int> reachedCorridorComponents,
			int minimumEntranceDeficit,
			int targetEntranceDeficit,
			int remainingPhysicalDoorCapacity,
			RoomCorridorFrontage frontage,
			int desiredCorridorDoors,
			IList<string> warnings)
		{
			RoomId = roomId;
			ClusterId = clusterId;
			DoorwayCount = doorwayCount;
			InternalRoomConnections = internalRoomConnections;
			CrossClusterConnections = crossClusterConnections;
			CorridorConnections = corridorConnections;
			this.distinctNeighbors = new List<NavigationSpace>(distinctNeighbors).AsReadOnly();
			this.doorwaySides = new List<CardinalDirection>(doorwaySides).AsReadOnly();
			this.reachedCorridorComponents = new List<int>(reachedCorridorComponents).AsReadOnly();
			MinimumEntranceDeficit = minimumEntranceDeficit;
			TargetEntranceDeficit = targetEntranceDeficit;
			RemainingPhysicalDoorCapacity = remainingPhysicalDoorCapacity;
			TotalPerimeterEdges = frontage.TotalPerimeterEdges;
			CorridorFrontageEdges = frontage.CorridorAdjacentEdges;
			CorridorFrontageProportion = frontage.FrontageProportion;
			UsableCorridorFrontageEdges = frontage.UsableCorridorEdges;
			DesiredCorridorDoors = desiredCorridorDoors;
			this.warnings = new List<string>(warnings).AsReadOnly();
		}
	}

	public sealed class ClusterDoorwayMetrics
	{
		public int ClusterId { get; }
		public int RoomCount { get; }
		public bool IsInternallyConnected { get; }
		public int InternalComponentCount { get; }
		public int InternalDoorways { get; }
		public int CrossClusterDoorways { get; }
		public int CorridorDoorways { get; }
		public int RoomsBelowMinimum { get; }

		internal ClusterDoorwayMetrics(int clusterId, int roomCount, bool isInternallyConnected,
			int internalComponentCount, int internalDoorways, int crossClusterDoorways,
			int corridorDoorways, int roomsBelowMinimum)
		{
			ClusterId = clusterId;
			RoomCount = roomCount;
			IsInternallyConnected = isInternallyConnected;
			InternalComponentCount = internalComponentCount;
			InternalDoorways = internalDoorways;
			CrossClusterDoorways = crossClusterDoorways;
			CorridorDoorways = corridorDoorways;
			RoomsBelowMinimum = roomsBelowMinimum;
		}
	}

	public sealed class DoorwayPlacementMetrics
	{
		public int DoorwayId { get; }
		public int CandidateId { get; }
		public DoorwayPurpose Purpose { get; }
		public NavigationSpace FirstSpace { get; }
		public NavigationSpace SecondSpace { get; }
		public int WidthCells { get; }
		public int ExistingRouteLength { get; }
		public int ShortcutSavings { get; }

		internal DoorwayPlacementMetrics(PlacedDoorway doorway)
		{
			DoorwayId = doorway.Id;
			CandidateId = doorway.Candidate.Id;
			Purpose = doorway.Purpose;
			FirstSpace = doorway.FirstSpace;
			SecondSpace = doorway.SecondSpace;
			WidthCells = doorway.WidthCells;
			ExistingRouteLength = doorway.ExistingRouteLength;
			ShortcutSavings = doorway.ShortcutSavings;
		}
	}

	public sealed class DoorwayGenerationReport
	{
		private readonly ReadOnlyCollection<RoomDoorwayMetrics> roomMetrics;
		private readonly ReadOnlyCollection<ClusterDoorwayMetrics> clusterMetrics;
		private readonly ReadOnlyCollection<DoorwayPlacementMetrics> doorwayMetrics;
		private readonly ReadOnlyCollection<DoorwayConstraintFailure> constraintFailures;
		private readonly ReadOnlyCollection<string> warnings;

		public DoorwayPlacementPhase Phase { get; }
		public DoorwayGenerationStatus Status { get; }
		public bool IsComplete => Status == DoorwayGenerationStatus.Successful || Status == DoorwayGenerationStatus.Unsuccessful;
		public bool IsSuccessful => Status == DoorwayGenerationStatus.Successful;
		public string FailureReason { get; }
		public int RoomCount { get; }
		public int CorridorComponentCount { get; }
		public int BoundarySegmentCount { get; }
		public int PotentialConnectionCount { get; }
		public int CandidateCount { get; }
		public int InitialRegionCount { get; }
		public int PotentialGraphRegionCount { get; }
		public int RegionsAfterConnectivity { get; }
		public int FinalRegionCount { get; }
		public int RoomsOutsideMainComponent { get; }
		public int MainComponentRoomCount { get; }
		public int TotalDoorways { get; }
		public int InternalBackboneDoorways { get; }
		public int GlobalBackboneDoorways { get; }
		public int RequiredEntranceDoorways { get; }
		public int FrontageDoorways { get; }
		public int LocalLoopDoorways { get; }
		public int ShortLoopDoorways { get; }
		public int ModerateLoopDoorways { get; }
		public int LongShortcutDoorways { get; }
		public int RoomToRoomDoorways { get; }
		public int RoomToCorridorDoorways { get; }
		public int CrossClusterDoorways { get; }
		public int RoomsBelowMinimum { get; }
		public int RoomsWithOneDistinctNeighbor { get; }
		public int InternallyDisconnectedClusters { get; }
		public int RoomsMeetingCorridorPreference { get; }
		public int RoomsWithCorridorFrontage { get; }
		public int RoomsWithZeroEntrances { get; }
		public int RoomsWithOneEntrance { get; }
		public int RoomsWithTwoEntrances { get; }
		public int RoomsWithThreeOrMoreEntrances { get; }
		public int RoomsWithMultipleEntranceSides { get; }
		public int AdditionalConnectionBudget { get; }
		public int AdditionalConnectionsPlaced { get; }
		public int DoorwayRelocations { get; }
		public int GeometryImpossibleFailures { get; }
		public int ConfigurationConflictFailures { get; }
		public int BoundedSearchFailures { get; }
		public int WidthRejections { get; }
		public int CornerClearanceRejections { get; }
		public DoorwayRejectionSummary Rejections { get; }
		public IReadOnlyList<RoomDoorwayMetrics> RoomMetrics => roomMetrics;
		public IReadOnlyList<ClusterDoorwayMetrics> ClusterMetrics => clusterMetrics;
		public IReadOnlyList<DoorwayPlacementMetrics> DoorwayMetrics => doorwayMetrics;
		public IReadOnlyList<DoorwayConstraintFailure> ConstraintFailures => constraintFailures;
		public IReadOnlyList<string> Warnings => warnings;

		internal DoorwayGenerationReport(
			DoorwayPlacementPhase phase, DoorwayGenerationStatus status, string failureReason,
			int roomCount, int corridorComponentCount, int boundarySegmentCount,
			int potentialConnectionCount, int candidateCount, int initialRegionCount,
			int potentialGraphRegionCount, int regionsAfterConnectivity, int finalRegionCount,
			int roomsOutsideMainComponent, int mainComponentRoomCount, int totalDoorways,
			int internalBackboneDoorways, int globalBackboneDoorways, int requiredEntranceDoorways,
			int frontageDoorways, int localLoopDoorways, int shortLoopDoorways,
			int moderateLoopDoorways, int longShortcutDoorways, int roomToRoomDoorways,
			int roomToCorridorDoorways, int crossClusterDoorways, int roomsBelowMinimum,
			int roomsWithOneDistinctNeighbor, int internallyDisconnectedClusters,
			int roomsMeetingCorridorPreference, int roomsWithCorridorFrontage,
			int roomsWithZeroEntrances, int roomsWithOneEntrance, int roomsWithTwoEntrances,
			int roomsWithThreeOrMoreEntrances, int roomsWithMultipleEntranceSides,
			int additionalConnectionBudget, int additionalConnectionsPlaced, int doorwayRelocations,
			int widthRejections, int cornerClearanceRejections, DoorwayRejectionSummary rejections,
			IList<RoomDoorwayMetrics> roomMetrics, IList<ClusterDoorwayMetrics> clusterMetrics,
			IList<DoorwayPlacementMetrics> doorwayMetrics,
			IList<DoorwayConstraintFailure> constraintFailures, IList<string> warnings)
		{
			Phase = phase; Status = status; FailureReason = failureReason ?? string.Empty;
			RoomCount = roomCount; CorridorComponentCount = corridorComponentCount;
			BoundarySegmentCount = boundarySegmentCount; PotentialConnectionCount = potentialConnectionCount;
			CandidateCount = candidateCount; InitialRegionCount = initialRegionCount;
			PotentialGraphRegionCount = potentialGraphRegionCount; RegionsAfterConnectivity = regionsAfterConnectivity;
			FinalRegionCount = finalRegionCount; RoomsOutsideMainComponent = roomsOutsideMainComponent;
			MainComponentRoomCount = mainComponentRoomCount; TotalDoorways = totalDoorways;
			InternalBackboneDoorways = internalBackboneDoorways; GlobalBackboneDoorways = globalBackboneDoorways;
			RequiredEntranceDoorways = requiredEntranceDoorways; FrontageDoorways = frontageDoorways;
			LocalLoopDoorways = localLoopDoorways; ShortLoopDoorways = shortLoopDoorways;
			ModerateLoopDoorways = moderateLoopDoorways; LongShortcutDoorways = longShortcutDoorways;
			RoomToRoomDoorways = roomToRoomDoorways; RoomToCorridorDoorways = roomToCorridorDoorways;
			CrossClusterDoorways = crossClusterDoorways; RoomsBelowMinimum = roomsBelowMinimum;
			RoomsWithOneDistinctNeighbor = roomsWithOneDistinctNeighbor;
			InternallyDisconnectedClusters = internallyDisconnectedClusters;
			RoomsMeetingCorridorPreference = roomsMeetingCorridorPreference;
			RoomsWithCorridorFrontage = roomsWithCorridorFrontage;
			RoomsWithZeroEntrances = roomsWithZeroEntrances; RoomsWithOneEntrance = roomsWithOneEntrance;
			RoomsWithTwoEntrances = roomsWithTwoEntrances; RoomsWithThreeOrMoreEntrances = roomsWithThreeOrMoreEntrances;
			RoomsWithMultipleEntranceSides = roomsWithMultipleEntranceSides;
			AdditionalConnectionBudget = additionalConnectionBudget;
			AdditionalConnectionsPlaced = additionalConnectionsPlaced; DoorwayRelocations = doorwayRelocations;
			WidthRejections = widthRejections; CornerClearanceRejections = cornerClearanceRejections;
			Rejections = rejections;
			this.roomMetrics = new List<RoomDoorwayMetrics>(roomMetrics).AsReadOnly();
			this.clusterMetrics = new List<ClusterDoorwayMetrics>(clusterMetrics).AsReadOnly();
			this.doorwayMetrics = new List<DoorwayPlacementMetrics>(doorwayMetrics).AsReadOnly();
			this.constraintFailures = new List<DoorwayConstraintFailure>(constraintFailures).AsReadOnly();
			this.warnings = new List<string>(warnings).AsReadOnly();
			int geometryFailures = 0;
			int configurationFailures = 0;
			int searchFailures = 0;
			for (int i = 0; i < constraintFailures.Count; i++)
			{
				switch (constraintFailures[i].Kind)
				{
					case DoorwayConstraintFailureKind.GeometryImpossible:
						geometryFailures++;
						break;
					case DoorwayConstraintFailureKind.ConfigurationConflict:
						configurationFailures++;
						break;
					case DoorwayConstraintFailureKind.BoundedSearchExhausted:
						searchFailures++;
						break;
				}
			}
			GeometryImpossibleFailures = geometryFailures;
			ConfigurationConflictFailures = configurationFailures;
			BoundedSearchFailures = searchFailures;
		}
	}

	public sealed class DoorwayLayout
	{
		private readonly ReadOnlyCollection<PlacedDoorway> doorways;
		public DoorwayAnalysis Analysis { get; }
		public RoomSubdivisionLayout RoomSubdivisionLayout => Analysis.SourceLayout;
		public FloorGrid Grid => Analysis.Grid;
		public IReadOnlyList<FloorRoom> Rooms => RoomSubdivisionLayout.Rooms;
		public IReadOnlyList<FloorCluster> Clusters => RoomSubdivisionLayout.Clusters;
		public IReadOnlyList<FloorCorridor> Corridors => RoomSubdivisionLayout.Corridors;
		public IReadOnlyList<PlacedDoorway> Doorways => doorways;
		public DoorwayGenerationReport Report { get; }

		internal DoorwayLayout(DoorwayAnalysis analysis, IList<PlacedDoorway> doorways, DoorwayGenerationReport report)
		{
			Analysis = analysis ?? throw new ArgumentNullException(nameof(analysis));
			this.doorways = new List<PlacedDoorway>(doorways).AsReadOnly();
			Report = report ?? throw new ArgumentNullException(nameof(report));
		}
	}

	internal sealed class DoorwayRejectionCounter
	{
		public int SpacingConflicts;
		public int EntranceLimitConflicts;
		public int RepeatedConnectionConflicts;
		public int MissingExistingRoute;
		public int UnavailableCandidates;
		public int FutureCapacityConflicts;
		public int ConnectivityPreservationConflicts;

		public void Clear()
		{
			SpacingConflicts = 0; EntranceLimitConflicts = 0; RepeatedConnectionConflicts = 0;
			MissingExistingRoute = 0; UnavailableCandidates = 0;
			FutureCapacityConflicts = 0; ConnectivityPreservationConflicts = 0;
		}
	}
}
