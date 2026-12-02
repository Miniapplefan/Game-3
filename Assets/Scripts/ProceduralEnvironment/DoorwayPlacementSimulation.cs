using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using Random = System.Random;

namespace Game3.ProceduralEnvironment
{
	public sealed class DoorwayPlacementSimulation
	{
		private const int MaximumDoorwaysPerSpacePair = 2;
		private const int MinimumOptionalRepeatedRoute = 6;
		private const int MaximumRelocationEvaluations = 64;

		private readonly DoorwayAnalysis analysis;
		private readonly DoorwaySettings settings;
		private readonly int randomSeed;
		private readonly GridCell[] sourceCells;
		private readonly List<PlacedDoorway> doorways = new List<PlacedDoorway>();
		private readonly ReadOnlyCollection<PlacedDoorway> readOnlyDoorways;
		private readonly Dictionary<int, FloorRoom> roomsById = new Dictionary<int, FloorRoom>();
		private readonly Dictionary<int, List<FloorRoom>> roomsByCluster = new Dictionary<int, List<FloorRoom>>();
		private readonly List<int> orderedClusterIds = new List<int>();
		private readonly List<NavigationSpace> orderedSpaces = new List<NavigationSpace>();
		private readonly Dictionary<NavigationSpace, int> spaceIndices = new Dictionary<NavigationSpace, int>();
		private readonly Dictionary<int, int> entranceCounts = new Dictionary<int, int>();
		private readonly Dictionary<int, HashSet<CardinalDirection>> entranceSides = new Dictionary<int, HashSet<CardinalDirection>>();
		private readonly Dictionary<int, HashSet<NavigationSpace>> roomNeighbors = new Dictionary<int, HashSet<NavigationSpace>>();
		private readonly Dictionary<int, int> initialDoorCapacity = new Dictionary<int, int>();
		private readonly Dictionary<int, int> doorwaysByConnection = new Dictionary<int, int>();
		private readonly Dictionary<int, List<PlacedDoorway>> placedByConnection = new Dictionary<int, List<PlacedDoorway>>();
		private readonly HashSet<int> placedCandidateIds = new HashSet<int>();
		private readonly HashSet<CellPair> openDoorEdges = new HashSet<CellPair>();
		private readonly HashSet<int> minimumExhaustedRooms = new HashSet<int>();
		private readonly HashSet<int> frontageExhaustedRooms = new HashSet<int>();
		private readonly Dictionary<int, int> corridorDoorTargets = new Dictionary<int, int>();
		private readonly Dictionary<int, int> relocationEvaluationsByRoom = new Dictionary<int, int>();
		private readonly HashSet<int> initiallyInternallyFeasibleClusters = new HashSet<int>();
		private readonly List<DoorwayConstraintFailure> constraintFailures = new List<DoorwayConstraintFailure>();
		private readonly HashSet<string> failureKeys = new HashSet<string>();
		private readonly DoorwayRejectionCounter rejections = new DoorwayRejectionCounter();

		private Random random;
		private DisjointSet regions;
		private int currentClusterIndex;
		private int potentialGraphRegionCount;
		private int regionsAfterConnectivity;
		private int longShortcutBudget;

		public DoorwayAnalysis Analysis => analysis;
		public FloorGrid Grid => analysis.Grid;
		public RoomSubdivisionLayout RoomSubdivisionLayout => analysis.SourceLayout;
		public IReadOnlyList<PlacedDoorway> Doorways => readOnlyDoorways;
		public DoorwayPlacementPhase Phase { get; private set; }
		public DoorwayGenerationStatus Status { get; private set; }
		public PlacedDoorway LastPlacedDoorway { get; private set; }
		public int AdditionalConnectionBudget { get; private set; }
		public int AdditionalConnectionsPlaced { get; private set; }
		public int InternalBackboneDoorwaysPlaced { get; private set; }
		public int GlobalBackboneDoorwaysPlaced { get; private set; }
		public int RequiredEntranceDoorwaysPlaced { get; private set; }
		public int FrontageDoorwaysPlaced { get; private set; }
		public int BackboneDoorwaysPlaced => InternalBackboneDoorwaysPlaced + GlobalBackboneDoorwaysPlaced;
		public int LongShortcutsPlaced { get; private set; }
		public int DoorwayRelocations { get; private set; }
		public string FailureReason { get; private set; }
		public bool IsComplete => Phase == DoorwayPlacementPhase.Completed;
		public bool HasFailed => Phase == DoorwayPlacementPhase.Failed;

		internal DoorwayPlacementSimulation(DoorwayAnalysis analysis, FloorGenerationConfig configuration, int randomSeed)
		{
			this.analysis = analysis ?? throw new ArgumentNullException(nameof(analysis));
			if (configuration == null) throw new ArgumentNullException(nameof(configuration));
			configuration.Validate();
			settings = new DoorwaySettings(configuration);
			this.randomSeed = randomSeed;
			sourceCells = CaptureSourceCells();
			readOnlyDoorways = doorways.AsReadOnly();
			BuildStableIndexes();
			AnalyzeInitialFeasibility();
			Reset();
		}

		public bool AdvanceOneStep()
		{
			if (!EnsureSourceStateUnchanged()) return false;
			while (!IsComplete && !HasFailed)
			{
				switch (Phase)
				{
					case DoorwayPlacementPhase.InternalClusterConnectivity:
						if (AdvanceInternalConnectivity()) return true;
						continue;
					case DoorwayPlacementPhase.GlobalConnectivity:
						if (AdvanceGlobalConnectivity()) return true;
						continue;
					case DoorwayPlacementPhase.MinimumEntrances:
						if (AdvanceMinimumEntrances()) return true;
						continue;
					case DoorwayPlacementPhase.CorridorFrontage:
						if (AdvanceCorridorFrontage()) return true;
						continue;
					case DoorwayPlacementPhase.OptionalConnections:
						if (AdvanceOptionalConnections()) return true;
						continue;
					default:
						return false;
				}
			}

			return false;
		}

		public void RunConnectivityToCompletion()
		{
			if (!EnsureSourceStateUnchanged()) return;
			while (Phase == DoorwayPlacementPhase.InternalClusterConnectivity && !HasFailed)
			{
				AdvanceInternalConnectivity();
			}
			while (Phase == DoorwayPlacementPhase.GlobalConnectivity && !HasFailed)
			{
				AdvanceGlobalConnectivity();
			}
		}

		public void RunBackboneToCompletion()
		{
			RunConnectivityToCompletion();
		}

		public void RunToCompletion()
		{
			while (!IsComplete && !HasFailed) AdvanceOneStep();
		}

		public void Reset()
		{
			doorways.Clear();
			constraintFailures.Clear();
			failureKeys.Clear();
			minimumExhaustedRooms.Clear();
			frontageExhaustedRooms.Clear();
			corridorDoorTargets.Clear();
			relocationEvaluationsByRoom.Clear();
			random = new Random(randomSeed);
			Phase = DoorwayPlacementPhase.InternalClusterConnectivity;
			Status = DoorwayGenerationStatus.InProgress;
			FailureReason = string.Empty;
			LastPlacedDoorway = null;
			currentClusterIndex = 0;
			regionsAfterConnectivity = orderedSpaces.Count;
			AdditionalConnectionBudget = 0;
			AdditionalConnectionsPlaced = 0;
			InternalBackboneDoorwaysPlaced = 0;
			GlobalBackboneDoorwaysPlaced = 0;
			RequiredEntranceDoorwaysPlaced = 0;
			FrontageDoorwaysPlaced = 0;
			LongShortcutsPlaced = 0;
			DoorwayRelocations = 0;
			rejections.Clear();
			RebuildBookkeeping();
			EnsureSourceStateUnchanged();
		}

		public DoorwayLayout CreateLayout()
		{
			EnsureSourceStateUnchanged();
			return new DoorwayLayout(analysis, doorways, BuildReport());
		}

		public int GetEntranceCount(int roomId)
		{
			int count;
			if (!entranceCounts.TryGetValue(roomId, out count))
				throw new ArgumentOutOfRangeException(nameof(roomId), roomId, "Unknown room ID.");
			return count;
		}

		public bool TryGetRoom(int roomId, out FloorRoom room)
		{
			return roomsById.TryGetValue(roomId, out room);
		}

		public int GetDistinctNeighborCount(int roomId)
		{
			HashSet<NavigationSpace> neighbors;
			return roomNeighbors.TryGetValue(roomId, out neighbors) ? neighbors.Count : 0;
		}

		public bool IsCandidateAvailable(int candidateId)
		{
			if (candidateId < 0 || candidateId >= analysis.Candidates.Count) return false;
			DoorwayCandidate candidate = analysis.Candidates[candidateId];
			return IsPhysicallyAvailable(candidate, -1, false) && !WouldExceedEntranceLimit(candidate, false);
		}

		public int GetInternalComponentCount(int clusterId)
		{
			List<FloorRoom> rooms;
			if (!roomsByCluster.TryGetValue(clusterId, out rooms)) return 0;
			if (rooms.Count <= 1) return rooms.Count;
			Dictionary<int, int> indices = new Dictionary<int, int>();
			for (int i = 0; i < rooms.Count; i++) indices.Add(rooms[i].Id, i);
			DisjointSet set = new DisjointSet(rooms.Count);
			for (int i = 0; i < doorways.Count; i++)
			{
				PlacedDoorway door = doorways[i];
				if (door.FirstSpace.Kind != NavigationSpaceKind.Room || door.SecondSpace.Kind != NavigationSpaceKind.Room) continue;
				FloorRoom first = roomsById[door.FirstSpace.Id];
				FloorRoom second = roomsById[door.SecondSpace.Id];
				if (first.ClusterId == clusterId && second.ClusterId == clusterId)
					set.Union(indices[first.Id], indices[second.Id]);
			}
			return set.CountRoots();
		}

		private bool AdvanceInternalConnectivity()
		{
			while (currentClusterIndex < orderedClusterIds.Count)
			{
				int clusterId = orderedClusterIds[currentClusterIndex];
				if (GetInternalComponentCount(clusterId) <= 1)
				{
					currentClusterIndex++;
					continue;
				}

				List<WeightedCandidate> options = BuildInternalConnectionOptions(clusterId);
				if (options.Count == 0)
				{
					RecordClusterConnectivityFailure(clusterId);
					currentClusterIndex++;
					continue;
				}

				return Commit(SelectWeighted(options).Candidate, DoorwayPurpose.InternalClusterBackbone, -1);
			}

			Phase = DoorwayPlacementPhase.GlobalConnectivity;
			return false;
		}

		private bool AdvanceGlobalConnectivity()
		{
			List<WeightedCandidate> options = new List<WeightedCandidate>();
			for (int i = 0; i < analysis.Candidates.Count; i++)
			{
				DoorwayCandidate candidate = analysis.Candidates[i];
				if (regions.Find(spaceIndices[candidate.FirstSpace]) == regions.Find(spaceIndices[candidate.SecondSpace])) continue;
				if (!IsEssentialCandidateValid(candidate)) continue;
				options.Add(new WeightedCandidate(candidate, CalculateConnectivityWeight(candidate), -1));
			}

			if (options.Count > 0)
				return Commit(SelectWeighted(options).Candidate, DoorwayPurpose.GlobalBackbone, -1);

			regionsAfterConnectivity = regions.CountRoots();
			if (regionsAfterConnectivity > potentialGraphRegionCount)
				RecordGlobalConnectivityFailure();
			Phase = DoorwayPlacementPhase.MinimumEntrances;
			return false;
		}

		private bool AdvanceMinimumEntrances()
		{
			FloorRoom room = SelectMostConstrainedRoomBelowMinimum();
			if (room == null)
			{
				SnapshotCorridorDoorTargets();
				Phase = DoorwayPlacementPhase.CorridorFrontage;
				return false;
			}

			List<WeightedCandidate> options = new List<WeightedCandidate>();
			for (int i = 0; i < analysis.Candidates.Count; i++)
			{
				DoorwayCandidate candidate = analysis.Candidates[i];
				if (!TouchesRoom(candidate, room.Id) || !IsHardRequirementCandidateValid(candidate)) continue;
				options.Add(new WeightedCandidate(candidate, CalculateRequiredEntranceWeight(candidate, room.Id), -1));
			}

			if (options.Count > 0)
				return Commit(SelectWeighted(options).Candidate, DoorwayPurpose.RequiredEntrance, -1);

			if (TryRelocateDoorwayForRoom(room.Id)) return true;
			minimumExhaustedRooms.Add(room.Id);
			RecordRoomMinimumFailure(room);
			return false;
		}

		private bool AdvanceCorridorFrontage()
		{
			FloorRoom room = SelectLargestFrontageDeficitRoom();
			if (room == null)
			{
				BeginOptionalConnections();
				return false;
			}

			List<WeightedCandidate> options = new List<WeightedCandidate>();
			for (int i = 0; i < analysis.Candidates.Count; i++)
			{
				DoorwayCandidate candidate = analysis.Candidates[i];
				if (!IsRoomCorridorCandidateForRoom(candidate, room.Id) ||
				    !IsPhysicallyAvailable(candidate, -1, true) || WouldExceedEntranceLimit(candidate, true)) continue;
				options.Add(new WeightedCandidate(candidate, CalculateFrontageWeight(candidate, room.Id), -1));
			}

			if (options.Count > 0)
				return Commit(SelectWeighted(options).Candidate, DoorwayPurpose.CorridorFrontage, -1);
			frontageExhaustedRooms.Add(room.Id);
			return false;
		}

		private bool AdvanceOptionalConnections()
		{
			if (AdditionalConnectionsPlaced >= AdditionalConnectionBudget)
			{
				CompleteGeneration();
				return false;
			}

			List<WeightedCandidate> options = new List<WeightedCandidate>();
			for (int i = 0; i < analysis.Candidates.Count; i++)
			{
				DoorwayCandidate candidate = analysis.Candidates[i];
				if (!IsPhysicallyAvailable(candidate, -1, true) || WouldExceedEntranceLimit(candidate, true)) continue;
				int routeLength = FindExistingRouteLength(candidate);
				if (routeLength < MinimumOptionalRepeatedRoute)
				{
					rejections.MissingExistingRoute++;
					continue;
				}
				if (doorwaysByConnection[candidate.ConnectionId] > 0 && !IsMeaningfulOptionalRepeat(candidate, routeLength)) continue;
				if (routeLength > 64 && LongShortcutsPlaced >= longShortcutBudget) continue;
				options.Add(new WeightedCandidate(candidate, CalculateOptionalWeight(candidate, routeLength), routeLength));
			}

			if (options.Count == 0)
			{
				CompleteGeneration();
				return false;
			}

			WeightedCandidate selected = SelectWeighted(options);
			DoorwayPurpose purpose = selected.RouteLength > 64 ? DoorwayPurpose.LongShortcut : DoorwayPurpose.LocalLoop;
			return Commit(selected.Candidate, purpose, selected.RouteLength);
		}

		private List<WeightedCandidate> BuildInternalConnectionOptions(int clusterId)
		{
			List<FloorRoom> rooms = roomsByCluster[clusterId];
			Dictionary<int, int> indices = new Dictionary<int, int>();
			for (int i = 0; i < rooms.Count; i++) indices.Add(rooms[i].Id, i);
			DisjointSet current = new DisjointSet(rooms.Count);
			for (int i = 0; i < doorways.Count; i++)
			{
				PlacedDoorway door = doorways[i];
				if (door.FirstSpace.Kind == NavigationSpaceKind.Room && door.SecondSpace.Kind == NavigationSpaceKind.Room &&
				    indices.ContainsKey(door.FirstSpace.Id) && indices.ContainsKey(door.SecondSpace.Id))
					current.Union(indices[door.FirstSpace.Id], indices[door.SecondSpace.Id]);
			}

			List<WeightedCandidate> options = new List<WeightedCandidate>();
			for (int i = 0; i < analysis.Candidates.Count; i++)
			{
				DoorwayCandidate candidate = analysis.Candidates[i];
				if (!IsSameClusterRoomConnection(candidate, clusterId)) continue;
				if (current.Find(indices[candidate.FirstSpace.Id]) == current.Find(indices[candidate.SecondSpace.Id])) continue;
				if (!IsEssentialCandidateValid(candidate)) continue;
				options.Add(new WeightedCandidate(candidate, CalculateConnectivityWeight(candidate), -1));
			}
			return options;
		}

		private bool IsEssentialCandidateValid(DoorwayCandidate candidate)
		{
			if (!IsHardRequirementCandidateValid(candidate)) return false;
			if (!PreservesFutureConnectivity(candidate))
			{
				rejections.ConnectivityPreservationConflicts++;
				return false;
			}
			return true;
		}

		private bool IsHardRequirementCandidateValid(DoorwayCandidate candidate)
		{
			if (!IsPhysicallyAvailable(candidate, -1, true) || WouldExceedEntranceLimit(candidate, true)) return false;
			if (!PreservesMinimumCapacity(candidate))
			{
				rejections.FutureCapacityConflicts++;
				return false;
			}
			return true;
		}

		private bool PreservesMinimumCapacity(DoorwayCandidate hypothetical)
		{
			HashSet<int> affectedRooms = new HashSet<int>();
			AddRoom(hypothetical.FirstSpace, affectedRooms);
			AddRoom(hypothetical.SecondSpace, affectedRooms);
			for (int candidateIndex = 0; candidateIndex < analysis.Candidates.Count; candidateIndex++)
			{
				DoorwayCandidate candidate = analysis.Candidates[candidateIndex];
				if (!IntervalsConflict(candidate, hypothetical)) continue;
				AddRoom(candidate.FirstSpace, affectedRooms);
				AddRoom(candidate.SecondSpace, affectedRooms);
			}

			foreach (int roomId in affectedRooms)
			{
				if (!RoomCanStillReachMinimum(roomId, hypothetical)) return false;
			}
			return true;
		}

		private bool RoomCanStillReachMinimum(int roomId, DoorwayCandidate hypothetical)
		{
			// Do not sacrifice otherwise useful connectivity for a room whose source
			// geometry/configuration could never satisfy the minimum in the first place.
			if (initialDoorCapacity[roomId] < settings.MinimumEntrancesPerRoom) return true;
			int afterCount = entranceCounts[roomId] + (TouchesRoom(hypothetical, roomId) ? 1 : 0);
			if (afterCount >= settings.MinimumEntrancesPerRoom) return true;
			return afterCount + CalculateRemainingDoorCapacity(roomId, hypothetical, -1) >= settings.MinimumEntrancesPerRoom;
		}

		private static void AddRoom(NavigationSpace space, ISet<int> roomIds)
		{
			if (space.Kind == NavigationSpaceKind.Room) roomIds.Add(space.Id);
		}

		private int CalculateRemainingDoorCapacity(int roomId, DoorwayCandidate hypothetical, int ignoredDoorwayIndex)
		{
			Dictionary<LineKey, List<Interval>> lines = new Dictionary<LineKey, List<Interval>>();
			for (int i = 0; i < analysis.Candidates.Count; i++)
			{
				DoorwayCandidate candidate = analysis.Candidates[i];
				if (!TouchesRoom(candidate, roomId) || (hypothetical != null && candidate.Id == hypothetical.Id)) continue;
				if (!IsPhysicallyAvailable(candidate, ignoredDoorwayIndex, false, hypothetical)) continue;
				LineKey key = new LineKey(candidate);
				List<Interval> intervals;
				if (!lines.TryGetValue(key, out intervals))
				{
					intervals = new List<Interval>();
					lines.Add(key, intervals);
				}
				intervals.Add(new Interval(candidate));
			}

			int capacity = 0;
			foreach (KeyValuePair<LineKey, List<Interval>> pair in lines)
			{
				pair.Value.Sort((first, second) => first.End != second.End ? first.End.CompareTo(second.End) : first.Start.CompareTo(second.Start));
				int lastEnd = int.MinValue / 2;
				for (int i = 0; i < pair.Value.Count; i++)
				{
					Interval interval = pair.Value[i];
					if (interval.Start - lastEnd - 1 < settings.MinimumSpacing) continue;
					capacity++;
					lastEnd = interval.End;
				}
			}

			int afterCount = entranceCounts[roomId] + (hypothetical != null && TouchesRoom(hypothetical, roomId) ? 1 : 0);
			return Math.Min(capacity, Math.Max(0, settings.MaximumEntrancesPerRoom - afterCount));
		}

		private bool PreservesFutureConnectivity(DoorwayCandidate hypothetical)
		{
			for (int i = 0; i < orderedClusterIds.Count; i++)
			{
				int clusterId = orderedClusterIds[i];
				if (!initiallyInternallyFeasibleClusters.Contains(clusterId)) continue;
				if (CountPossibleInternalComponents(clusterId, hypothetical) > 1) return false;
			}
			return CountPossibleGlobalComponents(hypothetical) == potentialGraphRegionCount;
		}

		private int CountPossibleInternalComponents(int clusterId, DoorwayCandidate hypothetical)
		{
			List<FloorRoom> rooms = roomsByCluster[clusterId];
			if (rooms.Count <= 1) return rooms.Count;
			Dictionary<int, int> indices = new Dictionary<int, int>();
			for (int i = 0; i < rooms.Count; i++) indices.Add(rooms[i].Id, i);
			DisjointSet set = new DisjointSet(rooms.Count);
			UnionPlacedInternal(set, indices);
			if (hypothetical != null && IsSameClusterRoomConnection(hypothetical, clusterId))
				set.Union(indices[hypothetical.FirstSpace.Id], indices[hypothetical.SecondSpace.Id]);
			for (int i = 0; i < analysis.Candidates.Count; i++)
			{
				DoorwayCandidate candidate = analysis.Candidates[i];
				if (!IsSameClusterRoomConnection(candidate, clusterId) ||
				    !IsPhysicallyAvailable(candidate, -1, false, hypothetical) ||
				    WouldExceedLimitAfterHypothetical(candidate, hypothetical)) continue;
				set.Union(indices[candidate.FirstSpace.Id], indices[candidate.SecondSpace.Id]);
			}
			return set.CountRoots();
		}

		private int CountPossibleGlobalComponents(DoorwayCandidate hypothetical)
		{
			DisjointSet set = new DisjointSet(orderedSpaces.Count);
			for (int i = 0; i < doorways.Count; i++)
				set.Union(spaceIndices[doorways[i].FirstSpace], spaceIndices[doorways[i].SecondSpace]);
			if (hypothetical != null) set.Union(spaceIndices[hypothetical.FirstSpace], spaceIndices[hypothetical.SecondSpace]);
			for (int i = 0; i < analysis.Candidates.Count; i++)
			{
				DoorwayCandidate candidate = analysis.Candidates[i];
				if (!IsPhysicallyAvailable(candidate, -1, false, hypothetical) ||
				    WouldExceedLimitAfterHypothetical(candidate, hypothetical)) continue;
				set.Union(spaceIndices[candidate.FirstSpace], spaceIndices[candidate.SecondSpace]);
			}
			return set.CountRoots();
		}

		private void UnionPlacedInternal(DisjointSet set, IReadOnlyDictionary<int, int> indices)
		{
			for (int i = 0; i < doorways.Count; i++)
			{
				PlacedDoorway door = doorways[i];
				if (door.FirstSpace.Kind == NavigationSpaceKind.Room && door.SecondSpace.Kind == NavigationSpaceKind.Room &&
				    indices.ContainsKey(door.FirstSpace.Id) && indices.ContainsKey(door.SecondSpace.Id))
					set.Union(indices[door.FirstSpace.Id], indices[door.SecondSpace.Id]);
			}
		}

		private FloorRoom SelectMostConstrainedRoomBelowMinimum()
		{
			FloorRoom best = null;
			int bestSlack = int.MaxValue;
			foreach (KeyValuePair<int, FloorRoom> pair in roomsById)
			{
				FloorRoom room = pair.Value;
				if (entranceCounts[room.Id] >= settings.MinimumEntrancesPerRoom || minimumExhaustedRooms.Contains(room.Id)) continue;
				int slack = entranceCounts[room.Id] + CalculateRemainingDoorCapacity(room.Id, null, -1) - settings.MinimumEntrancesPerRoom;
				if (best == null || slack < bestSlack || (slack == bestSlack && room.Id < best.Id))
				{
					best = room;
					bestSlack = slack;
				}
			}
			return best;
		}

		private FloorRoom SelectLargestFrontageDeficitRoom()
		{
			FloorRoom best = null;
			int bestDeficit = 0;
			foreach (KeyValuePair<int, FloorRoom> pair in roomsById)
			{
				FloorRoom room = pair.Value;
				if (frontageExhaustedRooms.Contains(room.Id)) continue;
				int deficit = GetCorridorDoorTarget(room.Id) - CountCorridorDoors(room.Id);
				if (deficit > bestDeficit || (deficit == bestDeficit && deficit > 0 && (best == null || room.Id < best.Id)))
				{
					best = room;
					bestDeficit = deficit;
				}
			}
			return best;
		}

		private int CalculateDesiredCorridorDoors(int roomId)
		{
			RoomCorridorFrontage frontage;
			if (!analysis.TryGetRoomFrontage(roomId, out frontage) || settings.MaximumPreferredCorridorDoorsPerRoom == 0) return 0;
			float denominator = Math.Max(1, settings.MaximumPreferredCorridorDoorsPerRoom * (settings.PreferredWidth + settings.MinimumSpacing));
			float score = 0.5f * frontage.FrontageProportion +
			              0.5f * Mathf.Clamp01(frontage.UsableCorridorEdges / denominator);
			int desired = Mathf.RoundToInt(settings.CorridorFrontageInfluence * score * settings.MaximumPreferredCorridorDoorsPerRoom);
			int existingCorridorDoors = CountCorridorDoors(roomId);
			int remainingEntranceCapacity = Math.Max(0, settings.MaximumEntrancesPerRoom - entranceCounts[roomId]);
			int attainableCorridorDoors = existingCorridorDoors + remainingEntranceCapacity;
			return Math.Min(desired, Math.Min(frontage.MaximumNonconflictingDoorCapacity, attainableCorridorDoors));
		}

		private void SnapshotCorridorDoorTargets()
		{
			corridorDoorTargets.Clear();
			foreach (KeyValuePair<int, FloorRoom> pair in roomsById)
			{
				corridorDoorTargets.Add(pair.Key, CalculateDesiredCorridorDoors(pair.Key));
			}
		}

		private int GetCorridorDoorTarget(int roomId)
		{
			int target;
			return corridorDoorTargets.TryGetValue(roomId, out target)
				? target
				: CalculateDesiredCorridorDoors(roomId);
		}

		private float CalculateConnectivityWeight(DoorwayCandidate candidate)
		{
			float weight = 1f + 0.75f * Mathf.Clamp01(candidate.WidthCells / (float)settings.PreferredWidth) + candidate.LocalClearanceQuality;
			AddConnectivityRoomScore(candidate.FirstSpace, candidate.SideOnFirstRoom, ref weight);
			AddConnectivityRoomScore(candidate.SecondSpace, candidate.SideOnSecondRoom, ref weight);
			return Math.Max(0.01f, weight);
		}

		private void AddConnectivityRoomScore(NavigationSpace space, CardinalDirection? side, ref float weight)
		{
			if (space.Kind != NavigationSpaceKind.Room) return;
			int count = entranceCounts[space.Id];
			if (count < settings.MinimumEntrancesPerRoom) weight += 1.5f;
			int slack = count + CalculateRemainingDoorCapacity(space.Id, null, -1) - settings.MinimumEntrancesPerRoom;
			weight += 1f / Math.Max(1, slack + 1);
			if (side.HasValue && !entranceSides[space.Id].Contains(side.Value))
			{
				weight += 0.5f;
				if (HasPerpendicularSide(entranceSides[space.Id], side.Value)) weight += 0.5f;
			}
			weight -= 0.75f * Mathf.Clamp01(count / (float)settings.MaximumEntrancesPerRoom);
		}

		private float CalculateRequiredEntranceWeight(DoorwayCandidate candidate, int requiredRoomId)
		{
			float weight = 1f + candidate.LocalClearanceQuality;
			NavigationSpace neighbor = candidate.FirstSpace.Kind == NavigationSpaceKind.Room && candidate.FirstSpace.Id == requiredRoomId
				? candidate.SecondSpace : candidate.FirstSpace;
			if (!roomNeighbors[requiredRoomId].Contains(neighbor)) weight += 3f;
			else weight -= 1.5f;
			CardinalDirection? side = GetRoomSide(candidate, requiredRoomId);
			if (side.HasValue && !entranceSides[requiredRoomId].Contains(side.Value))
			{
				weight += 1.5f;
				if (HasPerpendicularSide(entranceSides[requiredRoomId], side.Value)) weight += 0.75f;
			}
			if (neighbor.Kind == NavigationSpaceKind.CorridorComponent)
			{
				RoomCorridorFrontage frontage;
				if (analysis.TryGetRoomFrontage(requiredRoomId, out frontage))
					weight += settings.CorridorFrontageInfluence * frontage.FrontageProportion;
			}
			return Math.Max(0.01f, weight);
		}

		private float CalculateFrontageWeight(DoorwayCandidate candidate, int roomId)
		{
			RoomCorridorFrontage frontage;
			analysis.TryGetRoomFrontage(roomId, out frontage);
			NavigationSpace corridor = candidate.FirstSpace.Kind == NavigationSpaceKind.CorridorComponent ? candidate.FirstSpace : candidate.SecondSpace;
			float score = 1f + candidate.LocalClearanceQuality;
			score += settings.CorridorFrontageInfluence * (frontage.FrontageProportion +
			         Mathf.Clamp01(frontage.UsableCorridorEdges / (float)Math.Max(1, frontage.TotalPerimeterEdges)));
			if (!roomNeighbors[roomId].Contains(corridor)) score += 1.5f;
			score += Mathf.Clamp01(
				(settings.TargetEntrancesPerRoom - entranceCounts[roomId]) /
				(float)settings.TargetEntrancesPerRoom);
			CardinalDirection? side = GetRoomSide(candidate, roomId);
			if (side.HasValue && !entranceSides[roomId].Contains(side.Value)) score += 0.5f;
			if (side.HasValue && HasPerpendicularSide(entranceSides[roomId], side.Value)) score += 0.5f;
			score += CalculateCorridorDoorSeparation(candidate, roomId);
			return Math.Max(0.01f, score);
		}

		private float CalculateCorridorDoorSeparation(DoorwayCandidate candidate, int roomId)
		{
			float best = float.MaxValue;
			Vector2 candidateMid = CandidateMidpoint(candidate);
			for (int i = 0; i < doorways.Count; i++)
			{
				PlacedDoorway door = doorways[i];
				if (!TouchesRoom(door.Candidate, roomId) ||
				    (door.FirstSpace.Kind != NavigationSpaceKind.CorridorComponent && door.SecondSpace.Kind != NavigationSpaceKind.CorridorComponent)) continue;
				Vector2 other = CandidateMidpoint(door.Candidate);
				best = Math.Min(best, Math.Abs(candidateMid.x - other.x) + Math.Abs(candidateMid.y - other.y));
			}
			if (best == float.MaxValue) return 1f;
			return Mathf.Clamp01(best / Math.Max(1f, 2f * (settings.PreferredWidth + settings.MinimumSpacing)));
		}

		private float CalculateOptionalWeight(DoorwayCandidate candidate, int routeLength)
		{
			float weight = 1f + 3f * CalculateLocalLoopQuality(routeLength);
			weight += 0.75f * Mathf.Clamp01((Math.Max(0, routeLength - 1) - 4f) / 60f);
			weight += 1.5f * CalculateEntranceDeficit(candidate);
			if (AddsNewNeighbor(candidate)) weight += 0.75f;
			weight += CalculateOptionalSideScore(candidate.FirstSpace, candidate.SideOnFirstRoom);
			weight += CalculateOptionalSideScore(candidate.SecondSpace, candidate.SideOnSecondRoom);
			weight += 0.5f * candidate.LocalClearanceQuality;
			if (doorwaysByConnection[candidate.ConnectionId] > 0) weight -= 1.5f;
			if (routeLength > 64) weight *= 0.35f;
			return Math.Max(0.01f, weight);
		}

		private static float CalculateLocalLoopQuality(int routeLength)
		{
			if (routeLength < 6) return 0f;
			if (routeLength <= 16) return Mathf.Lerp(0.65f, 1f, (routeLength - 6f) / 10f);
			if (routeLength <= 32) return Mathf.Lerp(1f, 0.4f, (routeLength - 16f) / 16f);
			if (routeLength <= 64) return Mathf.Lerp(0.4f, 0.1f, (routeLength - 32f) / 32f);
			return 0f;
		}

		private float CalculateEntranceDeficit(DoorwayCandidate candidate)
		{
			float total = 0f; int count = 0;
			AddDeficit(candidate.FirstSpace, ref total, ref count);
			AddDeficit(candidate.SecondSpace, ref total, ref count);
			return count == 0 ? 0f : total / count;
		}

		private void AddDeficit(NavigationSpace space, ref float total, ref int count)
		{
			if (space.Kind != NavigationSpaceKind.Room) return;
			total += Mathf.Clamp01((settings.TargetEntrancesPerRoom - entranceCounts[space.Id]) / (float)settings.TargetEntrancesPerRoom);
			count++;
		}

		private float CalculateOptionalSideScore(NavigationSpace space, CardinalDirection? side)
		{
			if (space.Kind != NavigationSpaceKind.Room || !side.HasValue || entranceSides[space.Id].Contains(side.Value)) return 0f;
			return 0.35f + (HasPerpendicularSide(entranceSides[space.Id], side.Value) ? 0.4f : 0f);
		}

		private bool TryRelocateDoorwayForRoom(int roomId)
		{
			int priorEvaluations;
			relocationEvaluationsByRoom.TryGetValue(roomId, out priorEvaluations);
			if (priorEvaluations >= MaximumRelocationEvaluations) return false;
			int originalCapacity = CalculateRemainingDoorCapacity(roomId, null, -1);
			List<RelocationOption> options = new List<RelocationOption>();
			int evaluations = 0;
			int remainingEvaluations = MaximumRelocationEvaluations - priorEvaluations;
			for (int doorwayIndex = 0; doorwayIndex < doorways.Count && evaluations < remainingEvaluations; doorwayIndex++)
			{
				PlacedDoorway original = doorways[doorwayIndex];
				if (!TouchesRoom(original.Candidate, roomId)) continue;
				PotentialDoorwayConnection connection = analysis.Connections[original.Candidate.ConnectionId];
				for (int candidateIndex = 0; candidateIndex < connection.Candidates.Count && evaluations < remainingEvaluations; candidateIndex++)
				{
					DoorwayCandidate alternative = connection.Candidates[candidateIndex];
					if (alternative.Id == original.Candidate.Id) continue;
					evaluations++;
					if (!IsPhysicallyAvailable(alternative, doorwayIndex, false)) continue;
					PlacedDoorway replacement = new PlacedDoorway(original.Id, alternative, original.Purpose,
						original.ExistingRouteLength, original.ShortcutSavings);
					doorways[doorwayIndex] = replacement;
					RebuildBookkeeping();
					int capacity = CalculateRemainingDoorCapacity(roomId, null, -1);
					bool valid = capacity > originalCapacity && AllEstablishedConnectivityIsPreserved();
					doorways[doorwayIndex] = original;
					RebuildBookkeeping();
					if (valid) options.Add(new RelocationOption(doorwayIndex, alternative, 1f + capacity + alternative.LocalClearanceQuality));
				}
			}
			relocationEvaluationsByRoom[roomId] = priorEvaluations + evaluations;

			if (options.Count == 0) return false;
			RelocationOption selected = SelectRelocation(options);
			PlacedDoorway old = doorways[selected.DoorwayIndex];
			PlacedDoorway moved = new PlacedDoorway(old.Id, selected.Candidate, old.Purpose, old.ExistingRouteLength, old.ShortcutSavings);
			doorways[selected.DoorwayIndex] = moved;
			DoorwayRelocations++;
			LastPlacedDoorway = moved;
			RebuildBookkeeping();
			return true;
		}

		private bool AllEstablishedConnectivityIsPreserved()
		{
			for (int i = 0; i < currentClusterIndex && i < orderedClusterIds.Count; i++)
				if (GetInternalComponentCount(orderedClusterIds[i]) > 1) return false;
			return Phase == DoorwayPlacementPhase.MinimumEntrances ? regions.CountRoots() <= regionsAfterConnectivity : true;
		}

		private bool Commit(DoorwayCandidate candidate, DoorwayPurpose purpose, int existingRouteLength)
		{
			if (!IsPhysicallyAvailable(candidate, -1, false) || WouldExceedEntranceLimit(candidate, false))
			{
				Fail($"Doorway candidate {candidate.Id} became invalid before commit.");
				return false;
			}
			PlacedDoorway doorway = new PlacedDoorway(doorways.Count, candidate, purpose, existingRouteLength,
				existingRouteLength < 0 ? 0 : Math.Max(0, existingRouteLength - 1));
			doorways.Add(doorway);
			LastPlacedDoorway = doorway;
			if (purpose == DoorwayPurpose.InternalClusterBackbone) InternalBackboneDoorwaysPlaced++;
			else if (purpose == DoorwayPurpose.GlobalBackbone) GlobalBackboneDoorwaysPlaced++;
			else if (purpose == DoorwayPurpose.RequiredEntrance) RequiredEntranceDoorwaysPlaced++;
			else if (purpose == DoorwayPurpose.CorridorFrontage) FrontageDoorwaysPlaced++;
			else
			{
				AdditionalConnectionsPlaced++;
				if (purpose == DoorwayPurpose.LongShortcut) LongShortcutsPlaced++;
			}
			RebuildBookkeeping();
			return true;
		}

		private void RebuildBookkeeping()
		{
			entranceCounts.Clear(); entranceSides.Clear(); roomNeighbors.Clear();
			placedCandidateIds.Clear(); openDoorEdges.Clear(); doorwaysByConnection.Clear(); placedByConnection.Clear();
			foreach (KeyValuePair<int, FloorRoom> pair in roomsById)
			{
				entranceCounts.Add(pair.Key, 0); entranceSides.Add(pair.Key, new HashSet<CardinalDirection>());
				roomNeighbors.Add(pair.Key, new HashSet<NavigationSpace>());
			}
			for (int i = 0; i < analysis.Connections.Count; i++)
			{
				doorwaysByConnection.Add(analysis.Connections[i].Id, 0);
				placedByConnection.Add(analysis.Connections[i].Id, new List<PlacedDoorway>());
			}
			regions = new DisjointSet(orderedSpaces.Count);
			for (int i = 0; i < doorways.Count; i++)
			{
				PlacedDoorway door = doorways[i]; DoorwayCandidate candidate = door.Candidate;
				placedCandidateIds.Add(candidate.Id); doorwaysByConnection[candidate.ConnectionId]++;
				placedByConnection[candidate.ConnectionId].Add(door);
				for (int e = 0; e < candidate.Edges.Count; e++) openDoorEdges.Add(new CellPair(candidate.Edges[e].FirstCell, candidate.Edges[e].SecondCell));
				RecordRoomEntrance(candidate.FirstSpace, candidate.SecondSpace, candidate.SideOnFirstRoom);
				RecordRoomEntrance(candidate.SecondSpace, candidate.FirstSpace, candidate.SideOnSecondRoom);
				regions.Union(spaceIndices[candidate.FirstSpace], spaceIndices[candidate.SecondSpace]);
			}
		}

		private void RecordRoomEntrance(NavigationSpace room, NavigationSpace neighbor, CardinalDirection? side)
		{
			if (room.Kind != NavigationSpaceKind.Room) return;
			entranceCounts[room.Id]++; roomNeighbors[room.Id].Add(neighbor);
			if (side.HasValue) entranceSides[room.Id].Add(side.Value);
		}

		private bool IsPhysicallyAvailable(DoorwayCandidate candidate, int ignoredDoorwayIndex, bool track, DoorwayCandidate hypothetical = null)
		{
			if ((placedCandidateIds.Contains(candidate.Id) && !IsCandidateOnIgnoredDoor(candidate.Id, ignoredDoorwayIndex)) || !CandidateMatchesGrid(candidate))
			{
				if (track) rejections.UnavailableCandidates++;
				return false;
			}
			int pairCount = doorwaysByConnection.ContainsKey(candidate.ConnectionId) ? doorwaysByConnection[candidate.ConnectionId] : 0;
			if (ignoredDoorwayIndex >= 0 && doorways[ignoredDoorwayIndex].Candidate.ConnectionId == candidate.ConnectionId) pairCount--;
			if (hypothetical != null && hypothetical.ConnectionId == candidate.ConnectionId) pairCount++;
			if (pairCount >= MaximumDoorwaysPerSpacePair)
			{
				if (track) rejections.RepeatedConnectionConflicts++;
				return false;
			}
			for (int i = 0; i < doorways.Count; i++)
			{
				if (i == ignoredDoorwayIndex) continue;
				if (IntervalsConflict(candidate, doorways[i].Candidate))
				{
					if (track) rejections.SpacingConflicts++;
					return false;
				}
			}
			if (hypothetical != null && hypothetical.Id != candidate.Id && IntervalsConflict(candidate, hypothetical)) return false;
			return true;
		}

		private bool IsCandidateOnIgnoredDoor(int candidateId, int ignoredDoorwayIndex)
		{
			return ignoredDoorwayIndex >= 0 && doorways[ignoredDoorwayIndex].Candidate.Id == candidateId;
		}

		private bool WouldExceedEntranceLimit(DoorwayCandidate candidate, bool track)
		{
			bool exceeds = (candidate.FirstSpace.Kind == NavigationSpaceKind.Room && entranceCounts[candidate.FirstSpace.Id] >= settings.MaximumEntrancesPerRoom) ||
			               (candidate.SecondSpace.Kind == NavigationSpaceKind.Room && entranceCounts[candidate.SecondSpace.Id] >= settings.MaximumEntrancesPerRoom);
			if (exceeds && track) rejections.EntranceLimitConflicts++;
			return exceeds;
		}

		private bool WouldExceedLimitAfterHypothetical(
			DoorwayCandidate candidate,
			DoorwayCandidate hypothetical)
		{
			if (candidate.FirstSpace.Kind == NavigationSpaceKind.Room)
			{
				int count = entranceCounts[candidate.FirstSpace.Id];
				if (hypothetical != null && TouchesRoom(hypothetical, candidate.FirstSpace.Id)) count++;
				if (count >= settings.MaximumEntrancesPerRoom) return true;
			}
			if (candidate.SecondSpace.Kind == NavigationSpaceKind.Room)
			{
				int count = entranceCounts[candidate.SecondSpace.Id];
				if (hypothetical != null && TouchesRoom(hypothetical, candidate.SecondSpace.Id)) count++;
				if (count >= settings.MaximumEntrancesPerRoom) return true;
			}
			return false;
		}

		private bool IsMeaningfulOptionalRepeat(DoorwayCandidate candidate, int routeLength)
		{
			List<PlacedDoorway> existing = placedByConnection[candidate.ConnectionId];
			bool differentSegment = true;
			for (int i = 0; i < existing.Count; i++) if (existing[i].Candidate.BoundarySegmentId == candidate.BoundarySegmentId) differentSegment = false;
			bool newSide = (candidate.FirstSpace.Kind == NavigationSpaceKind.Room && candidate.SideOnFirstRoom.HasValue && !entranceSides[candidate.FirstSpace.Id].Contains(candidate.SideOnFirstRoom.Value)) ||
			               (candidate.SecondSpace.Kind == NavigationSpaceKind.Room && candidate.SideOnSecondRoom.HasValue && !entranceSides[candidate.SecondSpace.Id].Contains(candidate.SideOnSecondRoom.Value));
			if (differentSegment && newSide && routeLength >= MinimumOptionalRepeatedRoute) return true;
			rejections.RepeatedConnectionConflicts++;
			return false;
		}

		private void BeginOptionalConnections()
		{
			Phase = DoorwayPlacementPhase.OptionalConnections;
			int opportunities = 0;
			for (int i = 0; i < analysis.Connections.Count; i++)
			{
				PotentialDoorwayConnection connection = analysis.Connections[i];
				for (int c = 0; c < connection.Candidates.Count; c++)
				{
					DoorwayCandidate candidate = connection.Candidates[c];
					if (!IsPhysicallyAvailable(candidate, -1, false) || WouldExceedEntranceLimit(candidate, false)) continue;
					int route = FindExistingRouteLength(candidate);
					if (route >= MinimumOptionalRepeatedRoute && (doorwaysByConnection[connection.Id] == 0 || IsMeaningfulOptionalRepeat(candidate, route)))
					{
						opportunities++; break;
					}
				}
			}
			double raw = settings.AdditionalConnectionProbability * opportunities;
			AdditionalConnectionBudget = (int)Math.Floor(raw);
			if (random.NextDouble() < raw - AdditionalConnectionBudget) AdditionalConnectionBudget++;
			longShortcutBudget = AdditionalConnectionBudget == 0 ? 0 : Math.Max(1, (int)Math.Floor(AdditionalConnectionBudget * 0.25f));
			if (AdditionalConnectionBudget == 0) CompleteGeneration();
		}

		private int FindExistingRouteLength(DoorwayCandidate candidate)
		{
			HashSet<Vector2Int> targets = new HashSet<Vector2Int>(); Queue<Vector2Int> queue = new Queue<Vector2Int>();
			Dictionary<Vector2Int, int> distance = new Dictionary<Vector2Int, int>();
			for (int i = 0; i < candidate.Edges.Count; i++)
			{
				Vector2Int start = candidate.Edges[i].FirstCell; targets.Add(candidate.Edges[i].SecondCell);
				if (!distance.ContainsKey(start)) { distance.Add(start, 0); queue.Enqueue(start); }
			}
			while (queue.Count > 0)
			{
				Vector2Int current = queue.Dequeue(); int currentDistance = distance[current];
				if (targets.Contains(current)) return currentDistance;
				foreach (Vector2Int neighbor in Grid.GetNeighbors(current))
				{
					if (distance.ContainsKey(neighbor) || !CanTraverse(current, neighbor)) continue;
					distance.Add(neighbor, currentDistance + 1); queue.Enqueue(neighbor);
				}
			}
			return -1;
		}

		private bool CanTraverse(Vector2Int first, Vector2Int second)
		{
			GridCell a = Grid.GetCell(first); GridCell b = Grid.GetCell(second);
			if (a.Type == CellType.Room && b.Type == CellType.Room && a.RoomId == b.RoomId) return true;
			if (a.Type == CellType.Corridor && b.Type == CellType.Corridor) return true;
			return openDoorEdges.Contains(new CellPair(first, second));
		}

		private void CompleteGeneration()
		{
			constraintFailures.Clear();
			failureKeys.Clear();
			AuditFinalRequirements();
			if (HasFailed) return;
			Phase = DoorwayPlacementPhase.Completed;
			Status = constraintFailures.Count == 0 ? DoorwayGenerationStatus.Successful : DoorwayGenerationStatus.Unsuccessful;
		}

		private void AuditFinalRequirements()
		{
			foreach (KeyValuePair<int, FloorRoom> pair in roomsById)
				if (entranceCounts[pair.Key] < settings.MinimumEntrancesPerRoom) RecordRoomMinimumFailure(pair.Value);
			for (int i = 0; i < orderedClusterIds.Count; i++) if (GetInternalComponentCount(orderedClusterIds[i]) > 1) RecordClusterConnectivityFailure(orderedClusterIds[i]);
			if (regions.CountRoots() > potentialGraphRegionCount) RecordGlobalConnectivityFailure();
			for (int i = 0; i < doorways.Count; i++)
			{
				if (!CandidateMatchesGrid(doorways[i].Candidate))
				{
					Fail($"Committed doorway {doorways[i].Id} no longer matches the completed floor grid."); return;
				}
				for (int j = i + 1; j < doorways.Count; j++)
					if (IntervalsConflict(doorways[i].Candidate, doorways[j].Candidate))
					{
						Fail($"Committed doorways {doorways[i].Id} and {doorways[j].Id} violate spacing."); return;
					}
			}
		}

		private void RecordRoomMinimumFailure(FloorRoom room)
		{
			DoorwayConstraintFailureKind kind = ClassifyRoomFailure(room.Id);
			RecordConstraint(kind, room.Id, room.ClusterId,
				$"Room {room.Id} has {entranceCounts[room.Id]} of {settings.MinimumEntrancesPerRoom} required physical doorways.");
		}

		private DoorwayConstraintFailureKind ClassifyRoomFailure(int roomId)
		{
			int rawEdges = 0;
			for (int i = 0; i < analysis.BoundarySegments.Count; i++)
			{
				SharedBoundarySegment segment = analysis.BoundarySegments[i];
				if ((segment.FirstSpace.Kind == NavigationSpaceKind.Room && segment.FirstSpace.Id == roomId) ||
				    (segment.SecondSpace.Kind == NavigationSpaceKind.Room && segment.SecondSpace.Id == roomId)) rawEdges += segment.Length;
			}
			if (rawEdges < settings.MinimumEntrancesPerRoom) return DoorwayConstraintFailureKind.GeometryImpossible;
			int initialCapacity = CalculateStaticCandidateCapacity(roomId);
			if (initialCapacity < settings.MinimumEntrancesPerRoom) return DoorwayConstraintFailureKind.ConfigurationConflict;
			return DoorwayConstraintFailureKind.BoundedSearchExhausted;
		}

		private int CalculateStaticCandidateCapacity(int roomId)
		{
			Dictionary<LineKey, List<Interval>> lines = new Dictionary<LineKey, List<Interval>>();
			for (int i = 0; i < analysis.Candidates.Count; i++)
			{
				DoorwayCandidate candidate = analysis.Candidates[i]; if (!TouchesRoom(candidate, roomId)) continue;
				LineKey key = new LineKey(candidate); List<Interval> intervals;
				if (!lines.TryGetValue(key, out intervals)) { intervals = new List<Interval>(); lines.Add(key, intervals); }
				intervals.Add(new Interval(candidate));
			}
			int count = 0;
			foreach (KeyValuePair<LineKey, List<Interval>> pair in lines)
			{
				pair.Value.Sort((a, b) => a.End != b.End ? a.End.CompareTo(b.End) : a.Start.CompareTo(b.Start)); int end = int.MinValue / 2;
				for (int i = 0; i < pair.Value.Count; i++) if (pair.Value[i].Start - end - 1 >= settings.MinimumSpacing) { count++; end = pair.Value[i].End; }
			}
			return Math.Min(count, settings.MaximumEntrancesPerRoom);
		}

		private void RecordClusterConnectivityFailure(int clusterId)
		{
			DoorwayConstraintFailureKind kind = initiallyInternallyFeasibleClusters.Contains(clusterId)
				? DoorwayConstraintFailureKind.BoundedSearchExhausted : ClassifyClusterGeometry(clusterId);
			RecordConstraint(kind, -1, clusterId,
				$"Cluster {clusterId} retains {GetInternalComponentCount(clusterId)} internal room components.");
		}

		private DoorwayConstraintFailureKind ClassifyClusterGeometry(int clusterId)
		{
			List<FloorRoom> rooms = roomsByCluster[clusterId]; if (rooms.Count <= 1) return DoorwayConstraintFailureKind.BoundedSearchExhausted;
			Dictionary<int, int> indices = new Dictionary<int, int>(); for (int i = 0; i < rooms.Count; i++) indices.Add(rooms[i].Id, i);
			DisjointSet raw = new DisjointSet(rooms.Count);
			for (int i = 0; i < analysis.BoundarySegments.Count; i++)
			{
				SharedBoundarySegment s = analysis.BoundarySegments[i];
				if (s.FirstSpace.Kind == NavigationSpaceKind.Room && s.SecondSpace.Kind == NavigationSpaceKind.Room &&
				    indices.ContainsKey(s.FirstSpace.Id) && indices.ContainsKey(s.SecondSpace.Id)) raw.Union(indices[s.FirstSpace.Id], indices[s.SecondSpace.Id]);
			}
			return raw.CountRoots() > 1 ? DoorwayConstraintFailureKind.GeometryImpossible : DoorwayConstraintFailureKind.ConfigurationConflict;
		}

		private void RecordGlobalConnectivityFailure()
		{
			DoorwayConstraintFailureKind kind = DoorwayConstraintFailureKind.BoundedSearchExhausted;
			for (int i = 0; i < analysis.Candidates.Count; i++)
			{
				DoorwayCandidate candidate = analysis.Candidates[i];
				if (regions.Find(spaceIndices[candidate.FirstSpace]) != regions.Find(spaceIndices[candidate.SecondSpace]) &&
				    IsPhysicallyAvailable(candidate, -1, false) && WouldExceedEntranceLimit(candidate, false))
				{
					kind = DoorwayConstraintFailureKind.ConfigurationConflict;
					break;
				}
			}
			RecordConstraint(kind, -1, -1,
				$"Selected doorway graph has {regions.CountRoots()} components; the potential graph supports {potentialGraphRegionCount}.");
		}

		private void RecordConstraint(DoorwayConstraintFailureKind kind, int roomId, int clusterId, string message)
		{
			string key = kind + ":" + roomId + ":" + clusterId + ":" + message;
			if (failureKeys.Add(key)) constraintFailures.Add(new DoorwayConstraintFailure(kind, roomId, clusterId, message));
		}

		private void Fail(string reason)
		{
			FailureReason = reason; Phase = DoorwayPlacementPhase.Failed; Status = DoorwayGenerationStatus.Failed;
		}

		private GridCell[] CaptureSourceCells()
		{
			GridCell[] snapshot = new GridCell[Grid.Count];
			int index = 0;
			foreach (GridCell cell in Grid) snapshot[index++] = cell;
			return snapshot;
		}

		private bool EnsureSourceStateUnchanged()
		{
			int index = 0;
			foreach (GridCell cell in Grid)
			{
				GridCell expected = sourceCells[index++];
				if (cell.Coordinate == expected.Coordinate && cell.Type == expected.Type &&
				    cell.ClusterId == expected.ClusterId && cell.RoomId == expected.RoomId) continue;
				Fail($"The completed room grid changed at {expected.Coordinate} after doorway placement initialized.");
				return false;
			}
			return true;
		}

		private void AnalyzeInitialFeasibility()
		{
			potentialGraphRegionCount = CountPotentialGraphRegions();
			foreach (KeyValuePair<int, FloorRoom> pair in roomsById)
			{
				initialDoorCapacity.Add(pair.Key, CalculateStaticCandidateCapacity(pair.Key));
			}
			for (int i = 0; i < orderedClusterIds.Count; i++)
			{
				int clusterId = orderedClusterIds[i];
				if (CountInitialConfiguredInternalComponents(clusterId) <= 1) initiallyInternallyFeasibleClusters.Add(clusterId);
			}
		}

		private int CountInitialConfiguredInternalComponents(int clusterId)
		{
			List<FloorRoom> rooms = roomsByCluster[clusterId]; if (rooms.Count <= 1) return rooms.Count;
			Dictionary<int, int> indices = new Dictionary<int, int>(); for (int i = 0; i < rooms.Count; i++) indices.Add(rooms[i].Id, i);
			DisjointSet set = new DisjointSet(rooms.Count);
			for (int i = 0; i < analysis.Connections.Count; i++)
			{
				PotentialDoorwayConnection c = analysis.Connections[i];
				if (c.FirstSpace.Kind == NavigationSpaceKind.Room && c.SecondSpace.Kind == NavigationSpaceKind.Room &&
				    indices.ContainsKey(c.FirstSpace.Id) && indices.ContainsKey(c.SecondSpace.Id)) set.Union(indices[c.FirstSpace.Id], indices[c.SecondSpace.Id]);
			}
			return set.CountRoots();
		}

		private int CountPotentialGraphRegions()
		{
			DisjointSet set = new DisjointSet(orderedSpaces.Count);
			for (int i = 0; i < analysis.Connections.Count; i++) set.Union(spaceIndices[analysis.Connections[i].FirstSpace], spaceIndices[analysis.Connections[i].SecondSpace]);
			return set.CountRoots();
		}

		private void BuildStableIndexes()
		{
			List<FloorRoom> rooms = new List<FloorRoom>(analysis.SourceLayout.Rooms); rooms.Sort((a, b) => a.Id.CompareTo(b.Id));
			for (int i = 0; i < rooms.Count; i++)
			{
				FloorRoom room = rooms[i]; roomsById.Add(room.Id, room);
				List<FloorRoom> clusterRooms; if (!roomsByCluster.TryGetValue(room.ClusterId, out clusterRooms)) { clusterRooms = new List<FloorRoom>(); roomsByCluster.Add(room.ClusterId, clusterRooms); orderedClusterIds.Add(room.ClusterId); }
				clusterRooms.Add(room); NavigationSpace space = new NavigationSpace(NavigationSpaceKind.Room, room.Id);
				spaceIndices.Add(space, orderedSpaces.Count); orderedSpaces.Add(space);
			}
			orderedClusterIds.Sort();
			for (int i = 0; i < analysis.CorridorComponents.Count; i++)
			{
				NavigationSpace space = new NavigationSpace(NavigationSpaceKind.CorridorComponent, analysis.CorridorComponents[i].Id);
				spaceIndices.Add(space, orderedSpaces.Count); orderedSpaces.Add(space);
			}
		}

		private DoorwayGenerationReport BuildReport()
		{
			List<RoomDoorwayMetrics> roomMetrics = BuildRoomMetrics();
			List<ClusterDoorwayMetrics> clusterMetrics = BuildClusterMetrics();
			int mainRooms; int outsideRooms; CalculateMainComponentRooms(out mainRooms, out outsideRooms);
			int internalDoors = 0, globalDoors = 0, requiredDoors = 0, frontageDoors = 0, loops = 0, shortLoops = 0, moderateLoops = 0, shortcuts = 0;
			int roomRoom = 0, roomCorridor = 0, crossCluster = 0;
			List<DoorwayPlacementMetrics> doorwayMetrics = new List<DoorwayPlacementMetrics>();
			for (int i = 0; i < doorways.Count; i++)
			{
				PlacedDoorway d = doorways[i]; doorwayMetrics.Add(new DoorwayPlacementMetrics(d));
				if (d.Purpose == DoorwayPurpose.InternalClusterBackbone) internalDoors++;
				else if (d.Purpose == DoorwayPurpose.GlobalBackbone) globalDoors++;
				else if (d.Purpose == DoorwayPurpose.RequiredEntrance) requiredDoors++;
				else if (d.Purpose == DoorwayPurpose.CorridorFrontage) frontageDoors++;
				else if (d.Purpose == DoorwayPurpose.LocalLoop) { loops++; if (d.ExistingRouteLength <= 32) shortLoops++; else moderateLoops++; }
				else shortcuts++;
				if (d.FirstSpace.Kind == NavigationSpaceKind.Room && d.SecondSpace.Kind == NavigationSpaceKind.Room)
				{
					roomRoom++; if (roomsById[d.FirstSpace.Id].ClusterId != roomsById[d.SecondSpace.Id].ClusterId) crossCluster++;
				}
				else roomCorridor++;
			}
			int zero = 0, one = 0, two = 0, three = 0, multiSides = 0, below = 0, oneNeighbor = 0, frontageRooms = 0, frontageMet = 0;
			for (int i = 0; i < roomMetrics.Count; i++)
			{
				RoomDoorwayMetrics m = roomMetrics[i]; if (m.DoorwayCount == 0) zero++; else if (m.DoorwayCount == 1) one++; else if (m.DoorwayCount == 2) two++; else three++;
				if (m.DoorwaySides.Count > 1) multiSides++; if (!m.MeetsMinimumEntrances) below++; if (m.DistinctNeighbors.Count == 1) oneNeighbor++;
				if (m.UsableCorridorFrontageEdges > 0) { frontageRooms++; if (m.MeetsCorridorPreference) frontageMet++; }
			}
			int disconnectedClusters = 0; for (int i = 0; i < clusterMetrics.Count; i++) if (!clusterMetrics[i].IsInternallyConnected) disconnectedClusters++;
			List<string> warnings = new List<string>();
			if (potentialGraphRegionCount > 1) warnings.Add($"Potential graph contains {potentialGraphRegionCount} geometry-isolated regions.");
			if (Status == DoorwayGenerationStatus.Unsuccessful) warnings.Add("One or more hard doorway requirements remain unresolved.");
			return new DoorwayGenerationReport(Phase, Status, FailureReason, roomsById.Count, analysis.CorridorComponents.Count,
				analysis.BoundarySegments.Count, analysis.Connections.Count, analysis.Candidates.Count, orderedSpaces.Count,
				potentialGraphRegionCount, regionsAfterConnectivity, regions.CountRoots(), outsideRooms, mainRooms, doorways.Count,
				internalDoors, globalDoors, requiredDoors, frontageDoors, loops, shortLoops, moderateLoops, shortcuts,
				roomRoom, roomCorridor, crossCluster, below, oneNeighbor, disconnectedClusters, frontageMet, frontageRooms,
				zero, one, two, three, multiSides, AdditionalConnectionBudget, AdditionalConnectionsPlaced, DoorwayRelocations,
				analysis.WidthRejections, analysis.CornerClearanceRejections, new DoorwayRejectionSummary(rejections), roomMetrics,
				clusterMetrics, doorwayMetrics, constraintFailures, warnings);
		}

		private List<RoomDoorwayMetrics> BuildRoomMetrics()
		{
			List<FloorRoom> rooms = new List<FloorRoom>(roomsById.Values); rooms.Sort((a, b) => a.Id.CompareTo(b.Id));
			List<RoomDoorwayMetrics> result = new List<RoomDoorwayMetrics>();
			for (int i = 0; i < rooms.Count; i++)
			{
				FloorRoom room = rooms[i]; int internalCount = 0, crossCount = 0, corridorCount = 0; HashSet<int> corridorIds = new HashSet<int>();
				for (int d = 0; d < doorways.Count; d++)
				{
					PlacedDoorway door = doorways[d]; if (!TouchesRoom(door.Candidate, room.Id)) continue;
					NavigationSpace other = door.FirstSpace.Kind == NavigationSpaceKind.Room && door.FirstSpace.Id == room.Id ? door.SecondSpace : door.FirstSpace;
					if (other.Kind == NavigationSpaceKind.CorridorComponent) { corridorCount++; corridorIds.Add(other.Id); }
					else if (roomsById[other.Id].ClusterId == room.ClusterId) internalCount++; else crossCount++;
				}
				List<NavigationSpace> neighbors = new List<NavigationSpace>(roomNeighbors[room.Id]); neighbors.Sort(CompareSpaces);
				List<CardinalDirection> sides = new List<CardinalDirection>(entranceSides[room.Id]); sides.Sort();
				List<int> reached = new List<int>(corridorIds); reached.Sort(); RoomCorridorFrontage frontage; analysis.TryGetRoomFrontage(room.Id, out frontage);
				List<string> warnings = new List<string>(); int count = entranceCounts[room.Id];
				if (count < settings.MinimumEntrancesPerRoom) warnings.Add("Room does not meet the hard minimum entrance count.");
				else if (neighbors.Count == 1) warnings.Add("Room meets its physical minimum through only one distinct neighboring space.");
				result.Add(new RoomDoorwayMetrics(room.Id, room.ClusterId, count, internalCount, crossCount, corridorCount,
					neighbors, sides, reached, Math.Max(0, settings.MinimumEntrancesPerRoom - count),
					Math.Max(0, settings.TargetEntrancesPerRoom - count), CalculateRemainingDoorCapacity(room.Id, null, -1),
					frontage, GetCorridorDoorTarget(room.Id), warnings));
			}
			return result;
		}

		private List<ClusterDoorwayMetrics> BuildClusterMetrics()
		{
			List<ClusterDoorwayMetrics> result = new List<ClusterDoorwayMetrics>();
			for (int c = 0; c < orderedClusterIds.Count; c++)
			{
				int clusterId = orderedClusterIds[c]; int internalDoors = 0, crossDoors = 0, corridorDoors = 0, below = 0;
				for (int i = 0; i < roomsByCluster[clusterId].Count; i++) if (entranceCounts[roomsByCluster[clusterId][i].Id] < settings.MinimumEntrancesPerRoom) below++;
				for (int i = 0; i < doorways.Count; i++)
				{
					PlacedDoorway door = doorways[i]; bool firstIn = door.FirstSpace.Kind == NavigationSpaceKind.Room && roomsById[door.FirstSpace.Id].ClusterId == clusterId;
					bool secondIn = door.SecondSpace.Kind == NavigationSpaceKind.Room && roomsById[door.SecondSpace.Id].ClusterId == clusterId;
					if (firstIn && secondIn) internalDoors++; else if (firstIn || secondIn)
					{
						if (door.FirstSpace.Kind == NavigationSpaceKind.CorridorComponent || door.SecondSpace.Kind == NavigationSpaceKind.CorridorComponent) corridorDoors++; else crossDoors++;
					}
				}
				int components = GetInternalComponentCount(clusterId);
				result.Add(new ClusterDoorwayMetrics(clusterId, roomsByCluster[clusterId].Count, components <= 1, components, internalDoors, crossDoors, corridorDoors, below));
			}
			return result;
		}

		private void CalculateMainComponentRooms(out int mainRooms, out int outsideRooms)
		{
			Dictionary<int, int> counts = new Dictionary<int, int>();
			foreach (KeyValuePair<int, FloorRoom> pair in roomsById)
			{
				int root = regions.Find(spaceIndices[new NavigationSpace(NavigationSpaceKind.Room, pair.Key)]); int count;
				counts.TryGetValue(root, out count); counts[root] = count + 1;
			}
			mainRooms = 0; foreach (KeyValuePair<int, int> pair in counts) mainRooms = Math.Max(mainRooms, pair.Value);
			outsideRooms = roomsById.Count - mainRooms;
		}

		private bool CandidateMatchesGrid(DoorwayCandidate candidate)
		{
			for (int i = 0; i < candidate.Edges.Count; i++)
				if (!CellMatchesSpace(Grid.GetCell(candidate.Edges[i].FirstCell), candidate.FirstSpace) || !CellMatchesSpace(Grid.GetCell(candidate.Edges[i].SecondCell), candidate.SecondSpace)) return false;
			return true;
		}

		private static bool CellMatchesSpace(GridCell cell, NavigationSpace space)
		{
			return space.Kind == NavigationSpaceKind.Room ? cell.Type == CellType.Room && cell.RoomId == space.Id : cell.Type == CellType.Corridor;
		}

		private bool IntervalsConflict(DoorwayCandidate first, DoorwayCandidate second)
		{
			if (first.Orientation != second.Orientation || EdgeLine(first) != EdgeLine(second)) return false;
			int a0 = EdgeStart(first), a1 = a0 + first.WidthCells - 1, b0 = EdgeStart(second), b1 = b0 + second.WidthCells - 1;
			if (a1 < b0) return b0 - a1 - 1 < settings.MinimumSpacing;
			if (b1 < a0) return a0 - b1 - 1 < settings.MinimumSpacing;
			return true;
		}

		private static int EdgeLine(DoorwayCandidate candidate) => candidate.Orientation == BoundaryOrientation.Horizontal ? candidate.StartEdge.LowerLeft.y : candidate.StartEdge.LowerLeft.x;
		private static int EdgeStart(DoorwayCandidate candidate) => candidate.Orientation == BoundaryOrientation.Horizontal ? candidate.StartEdge.LowerLeft.x : candidate.StartEdge.LowerLeft.y;
		private static bool TouchesRoom(DoorwayCandidate candidate, int roomId) =>
			(candidate.FirstSpace.Kind == NavigationSpaceKind.Room && candidate.FirstSpace.Id == roomId) ||
			(candidate.SecondSpace.Kind == NavigationSpaceKind.Room && candidate.SecondSpace.Id == roomId);

		private bool IsSameClusterRoomConnection(DoorwayCandidate candidate, int clusterId) =>
			candidate.FirstSpace.Kind == NavigationSpaceKind.Room && candidate.SecondSpace.Kind == NavigationSpaceKind.Room &&
			roomsById[candidate.FirstSpace.Id].ClusterId == clusterId && roomsById[candidate.SecondSpace.Id].ClusterId == clusterId;

		private static bool IsRoomCorridorCandidateForRoom(DoorwayCandidate candidate, int roomId) => TouchesRoom(candidate, roomId) &&
			(candidate.FirstSpace.Kind == NavigationSpaceKind.CorridorComponent || candidate.SecondSpace.Kind == NavigationSpaceKind.CorridorComponent);

		private static CardinalDirection? GetRoomSide(DoorwayCandidate candidate, int roomId) =>
			candidate.FirstSpace.Kind == NavigationSpaceKind.Room && candidate.FirstSpace.Id == roomId ? candidate.SideOnFirstRoom : candidate.SideOnSecondRoom;

		private int CountCorridorDoors(int roomId)
		{
			int count = 0; for (int i = 0; i < doorways.Count; i++) if (IsRoomCorridorCandidateForRoom(doorways[i].Candidate, roomId)) count++; return count;
		}

		private bool AddsNewNeighbor(DoorwayCandidate candidate) =>
			(candidate.FirstSpace.Kind == NavigationSpaceKind.Room && !roomNeighbors[candidate.FirstSpace.Id].Contains(candidate.SecondSpace)) ||
			(candidate.SecondSpace.Kind == NavigationSpaceKind.Room && !roomNeighbors[candidate.SecondSpace.Id].Contains(candidate.FirstSpace));

		private static bool HasPerpendicularSide(IEnumerable<CardinalDirection> sides, CardinalDirection candidate)
		{
			bool vertical = candidate == CardinalDirection.North || candidate == CardinalDirection.South;
			foreach (CardinalDirection side in sides)
			{
				bool otherVertical = side == CardinalDirection.North || side == CardinalDirection.South;
				if (vertical != otherVertical) return true;
			}
			return false;
		}

		private static Vector2 CandidateMidpoint(DoorwayCandidate candidate)
		{
			float start = EdgeStart(candidate); float middle = start + (candidate.WidthCells - 1) * 0.5f;
			return candidate.Orientation == BoundaryOrientation.Horizontal ? new Vector2(middle, EdgeLine(candidate)) : new Vector2(EdgeLine(candidate), middle);
		}

		private WeightedCandidate SelectWeighted(IReadOnlyList<WeightedCandidate> options)
		{
			double total = 0d; for (int i = 0; i < options.Count; i++) total += options[i].Weight;
			double selection = random.NextDouble() * total, cumulative = 0d;
			for (int i = 0; i < options.Count; i++) { cumulative += options[i].Weight; if (selection <= cumulative) return options[i]; }
			return options[options.Count - 1];
		}

		private RelocationOption SelectRelocation(IReadOnlyList<RelocationOption> options)
		{
			double total = 0d; for (int i = 0; i < options.Count; i++) total += options[i].Weight;
			double selection = random.NextDouble() * total, cumulative = 0d;
			for (int i = 0; i < options.Count; i++) { cumulative += options[i].Weight; if (selection <= cumulative) return options[i]; }
			return options[options.Count - 1];
		}

		private static int CompareSpaces(NavigationSpace a, NavigationSpace b) { int kind = a.Kind.CompareTo(b.Kind); return kind != 0 ? kind : a.Id.CompareTo(b.Id); }

		private sealed class WeightedCandidate
		{
			public DoorwayCandidate Candidate { get; } public float Weight { get; } public int RouteLength { get; }
			public WeightedCandidate(DoorwayCandidate candidate, float weight, int routeLength) { Candidate = candidate; Weight = Math.Max(0.01f, weight); RouteLength = routeLength; }
		}

		private sealed class RelocationOption
		{
			public int DoorwayIndex { get; } public DoorwayCandidate Candidate { get; } public float Weight { get; }
			public RelocationOption(int doorwayIndex, DoorwayCandidate candidate, float weight) { DoorwayIndex = doorwayIndex; Candidate = candidate; Weight = weight; }
		}

		private readonly struct LineKey : IEquatable<LineKey>
		{
			private readonly BoundaryOrientation orientation; private readonly int line;
			public LineKey(DoorwayCandidate c) { orientation = c.Orientation; line = EdgeLine(c); }
			public bool Equals(LineKey other) => orientation == other.orientation && line == other.line;
			public override bool Equals(object obj) => obj is LineKey && Equals((LineKey)obj);
			public override int GetHashCode() => ((int)orientation * 397) ^ line;
		}

		private readonly struct Interval
		{
			public int Start { get; } public int End { get; }
			public Interval(DoorwayCandidate c) { Start = EdgeStart(c); End = Start + c.WidthCells - 1; }
		}

		private readonly struct CellPair : IEquatable<CellPair>
		{
			private readonly Vector2Int first; private readonly Vector2Int second;
			public CellPair(Vector2Int a, Vector2Int b) { if (Compare(a, b) <= 0) { first = a; second = b; } else { first = b; second = a; } }
			public bool Equals(CellPair other) => first == other.first && second == other.second;
			public override bool Equals(object obj) => obj is CellPair && Equals((CellPair)obj);
			public override int GetHashCode() => (first.GetHashCode() * 397) ^ second.GetHashCode();
			private static int Compare(Vector2Int a, Vector2Int b) { int y = a.y.CompareTo(b.y); return y != 0 ? y : a.x.CompareTo(b.x); }
		}

		private sealed class DisjointSet
		{
			private readonly int[] parent; private readonly byte[] rank;
			public DisjointSet(int count) { parent = new int[count]; rank = new byte[count]; for (int i = 0; i < count; i++) parent[i] = i; }
			public int Find(int value) { if (parent[value] != value) parent[value] = Find(parent[value]); return parent[value]; }
			public void Union(int a, int b) { int x = Find(a), y = Find(b); if (x == y) return; if (rank[x] < rank[y]) parent[x] = y; else if (rank[x] > rank[y]) parent[y] = x; else { parent[y] = x; rank[x]++; } }
			public int CountRoots() { HashSet<int> roots = new HashSet<int>(); for (int i = 0; i < parent.Length; i++) roots.Add(Find(i)); return roots.Count; }
		}
	}
}
