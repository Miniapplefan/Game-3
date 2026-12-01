using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using Random = System.Random;

namespace Game3.ProceduralEnvironment
{
	public sealed class RoomGrowthSimulation
	{
		private readonly RoomPlanningLayout roomPlanningLayout;
		private readonly RoomGrowthSettings settings;
		private readonly int randomSeed;
		private readonly List<FloorRoom> rooms = new List<FloorRoom>();
		private readonly ReadOnlyCollection<FloorRoom> readOnlyRooms;
		private readonly Dictionary<int, FloorRoom> roomsById = new Dictionary<int, FloorRoom>();
		private readonly Dictionary<int, List<FloorRoom>> roomsByCluster =
			new Dictionary<int, List<FloorRoom>>();
		private readonly Dictionary<int, List<Vector2Int>> footprintsByCluster =
			new Dictionary<int, List<Vector2Int>>();
		private readonly Dictionary<int, string> clusterFailureReasons =
			new Dictionary<int, string>();
		private readonly List<int> orderedClusterIds = new List<int>();
		private readonly RoomGrowthRejectionCounter rejections = new RoomGrowthRejectionCounter();

		private Random random;
		private int currentClusterIndex;
		private bool currentClusterInCleanup;

		public FloorGrid Grid => roomPlanningLayout.Grid;
		public RoomPlanningLayout RoomPlanningLayout => roomPlanningLayout;
		public IReadOnlyList<FloorCorridor> Corridors => roomPlanningLayout.Corridors;
		public IReadOnlyList<FloorCluster> Clusters => roomPlanningLayout.Clusters;
		public IReadOnlyList<FloorRoom> Rooms => readOnlyRooms;
		public int OrdinaryGrowthIterations { get; private set; }
		public int SuccessfulExpansions { get; private set; }
		public int CleanupClaims { get; private set; }
		public bool SafetyLimitReached { get; private set; }
		public RoomGrowthPhase Phase { get; private set; }
		public RoomExpansionPatch LastCommittedPatch { get; private set; }
		public string FailureReason { get; private set; }
		public bool IsComplete => Phase == RoomGrowthPhase.Completed;
		public bool HasFailed => Phase == RoomGrowthPhase.Failed;
		public int CurrentClusterId =>
			currentClusterIndex >= 0 && currentClusterIndex < orderedClusterIds.Count
				? orderedClusterIds[currentClusterIndex]
				: -1;

		internal RoomGrowthSimulation(
			RoomPlanningLayout roomPlanningLayout,
			FloorGenerationConfig configuration,
			int randomSeed)
		{
			this.roomPlanningLayout = roomPlanningLayout ??
			                          throw new ArgumentNullException(nameof(roomPlanningLayout));
			if (configuration == null)
			{
				throw new ArgumentNullException(nameof(configuration));
			}

			configuration.Validate();
			settings = new RoomGrowthSettings(configuration);
			this.randomSeed = randomSeed;
			readOnlyRooms = rooms.AsReadOnly();
			CaptureAndValidatePlan();
			InitializeFromPlan(false);
		}

		public FloorRoom GetRoom(int roomId)
		{
			FloorRoom room;
			if (!roomsById.TryGetValue(roomId, out room))
			{
				throw new ArgumentOutOfRangeException(nameof(roomId), roomId, "Unknown room ID.");
			}

			return room;
		}

		public bool TryGetRoom(int roomId, out FloorRoom room)
		{
			return roomsById.TryGetValue(roomId, out room);
		}

		public bool AdvanceOneStep()
		{
			while (!IsComplete && !HasFailed)
			{
				if (currentClusterIndex >= orderedClusterIds.Count)
				{
					CompleteSimulation();
					continue;
				}

				int clusterId = orderedClusterIds[currentClusterIndex];
				if (CountAvailableClusterCells(clusterId) == 0)
				{
					CompleteCurrentClusterAndAdvance();
					continue;
				}

				if (currentClusterInCleanup || SafetyLimitReached)
				{
					BeginCleanup();
					return CommitOneCleanupClaim(clusterId);
				}

				if (OrdinaryGrowthIterations >= settings.MaximumIterations)
				{
					SafetyLimitReached = true;
					BeginCleanup();
					continue;
				}

				List<FloorRoom> selectableRooms = GetSelectableRooms(clusterId);
				if (selectableRooms.Count == 0)
				{
					BeginCleanup();
					continue;
				}

				FloorRoom selectedRoom = SelectRoomWeighted(selectableRooms);
				OrdinaryGrowthIterations++;
				List<RoomPatchCandidate> candidates = RoomPatchGenerator.CreateSelectableCandidates(
					Grid,
					selectedRoom,
					roomsByCluster[clusterId],
					settings,
					random,
					rejections);
				if (candidates.Count == 0)
				{
					selectedRoom.MarkBlocked();
					continue;
				}

				RoomPatchCandidate selectedCandidate = RoomPatchGenerator.SelectWeighted(candidates, random);
				if (!RoomPatchGenerator.IsStillValid(Grid, selectedRoom, selectedCandidate))
				{
					rejections.CommitInvalidated++;
					continue;
				}

				for (int cellIndex = 0; cellIndex < selectedCandidate.AddedCells.Count; cellIndex++)
				{
					Grid.SetCell(
						selectedCandidate.AddedCells[cellIndex],
						CellType.Room,
						selectedRoom.ClusterId,
						selectedRoom.Id);
				}

				selectedRoom.CommitExpansion(selectedCandidate.AddedCells);
				SuccessfulExpansions++;
				LastCommittedPatch = selectedCandidate.ToCommittedPatch(selectedRoom);
				if (CountAvailableClusterCells(clusterId) == 0)
				{
					CompleteCurrentClusterAndAdvance();
				}

				return true;
			}

			return false;
		}

		public void RunToCompletion()
		{
			while (!IsComplete && !HasFailed)
			{
				AdvanceOneStep();
			}
		}

		public void Reset()
		{
			RestorePlanningGrid();
			InitializeFromPlan(true);
		}

		public RoomSubdivisionLayout CreateLayout()
		{
			RoomGrowthReport report = RoomGrowthDiagnostics.Build(
				Grid,
				rooms,
				footprintsByCluster,
				clusterFailureReasons,
				Phase,
				OrdinaryGrowthIterations,
				SuccessfulExpansions,
				CleanupClaims,
				SafetyLimitReached,
				FailureReason,
				new RoomGrowthRejectionSummary(rejections),
				settings,
				IsComplete);
			return new RoomSubdivisionLayout(roomPlanningLayout, rooms, report);
		}

		internal void RestorePlanningGrid()
		{
			for (int clusterIndex = 0; clusterIndex < orderedClusterIds.Count; clusterIndex++)
			{
				int clusterId = orderedClusterIds[clusterIndex];
				List<Vector2Int> footprint = footprintsByCluster[clusterId];
				for (int cellIndex = 0; cellIndex < footprint.Count; cellIndex++)
				{
					Grid.SetCell(footprint[cellIndex], CellType.Cluster, clusterId, -1);
				}
			}
		}

		private void CaptureAndValidatePlan()
		{
			if (roomPlanningLayout.GrowthLayout.GrowthReport.Phase != ClusterGrowthPhase.Completed ||
			    roomPlanningLayout.GrowthLayout.GrowthReport.UnclaimedCells != 0)
			{
				throw new InvalidOperationException(
					"Room growth requires a completed cluster layout with no unclaimed cells.");
			}

			Dictionary<int, ClusterRoomPlan> plansByCluster = new Dictionary<int, ClusterRoomPlan>();
			HashSet<int> roomIds = new HashSet<int>();
			HashSet<Vector2Int> roomSeeds = new HashSet<Vector2Int>();
			for (int planIndex = 0; planIndex < roomPlanningLayout.ClusterPlans.Count; planIndex++)
			{
				ClusterRoomPlan plan = roomPlanningLayout.ClusterPlans[planIndex];
				if (plansByCluster.ContainsKey(plan.ClusterId))
				{
					throw new InvalidOperationException($"Room plan contains duplicate cluster {plan.ClusterId}.");
				}

				plansByCluster.Add(plan.ClusterId, plan);
			}

			for (int clusterIndex = 0; clusterIndex < roomPlanningLayout.Clusters.Count; clusterIndex++)
			{
				FloorCluster cluster = roomPlanningLayout.Clusters[clusterIndex];
				ClusterRoomPlan plan;
				if (!plansByCluster.TryGetValue(cluster.Id, out plan) || plan.Rooms.Count == 0)
				{
					throw new InvalidOperationException($"Cluster {cluster.Id} has no room plan.");
				}

				List<Vector2Int> footprint = new List<Vector2Int>(cluster.OwnedCells);
				footprint.Sort(CompareCoordinates);
				HashSet<Vector2Int> footprintSet = new HashSet<Vector2Int>(footprint);
				if (footprintSet.Count != footprint.Count)
				{
					throw new InvalidOperationException($"Cluster {cluster.Id} footprint contains duplicates.");
				}

				for (int cellIndex = 0; cellIndex < footprint.Count; cellIndex++)
				{
					GridCell footprintCell = Grid.GetCell(footprint[cellIndex]);
					if (footprintCell.Type != CellType.Cluster ||
					    footprintCell.ClusterId != cluster.Id ||
					    footprintCell.RoomId != -1)
					{
						throw new InvalidOperationException(
							$"Cluster {cluster.Id} footprint cell {footprint[cellIndex]} is not available for room growth.");
					}
				}

				int targetAreaTotal = 0;
				for (int roomIndex = 0; roomIndex < plan.Rooms.Count; roomIndex++)
				{
					PlannedRoom room = plan.Rooms[roomIndex];
					if (room.ClusterId != cluster.Id || !roomIds.Add(room.Id) ||
					    !roomSeeds.Add(room.SeedPosition) || !footprintSet.Contains(room.SeedPosition))
					{
						throw new InvalidOperationException(
							$"Room {room.Id} has invalid cluster ownership, ID, or seed position.");
					}

					GridCell seedCell = Grid.GetCell(room.SeedPosition);
					if (seedCell.Type != CellType.Cluster ||
					    seedCell.ClusterId != cluster.Id ||
					    seedCell.RoomId != -1)
					{
						throw new InvalidOperationException(
							$"Room {room.Id} seed {room.SeedPosition} is not available parent-cluster territory.");
					}

					targetAreaTotal += room.TargetArea;
				}

				if (targetAreaTotal != footprint.Count)
				{
					throw new InvalidOperationException(
						$"Cluster {cluster.Id} room targets total {targetAreaTotal}, expected {footprint.Count}.");
				}

				EnsureFootprintConnected(cluster.Id, footprintSet, footprint[0]);
				footprintsByCluster.Add(cluster.Id, footprint);
				orderedClusterIds.Add(cluster.Id);
			}

			orderedClusterIds.Sort();
		}

		private void InitializeFromPlan(bool resetCounters)
		{
			rooms.Clear();
			roomsById.Clear();
			roomsByCluster.Clear();
			clusterFailureReasons.Clear();
			random = new Random(randomSeed);
			currentClusterIndex = 0;
			currentClusterInCleanup = false;
			Phase = RoomGrowthPhase.OrdinaryGrowth;
			FailureReason = string.Empty;
			LastCommittedPatch = null;
			OrdinaryGrowthIterations = 0;
			SuccessfulExpansions = 0;
			CleanupClaims = 0;
			SafetyLimitReached = false;
			if (resetCounters)
			{
				ResetRejections();
			}

			Dictionary<int, ClusterRoomPlan> plansByCluster = new Dictionary<int, ClusterRoomPlan>();
			for (int planIndex = 0; planIndex < roomPlanningLayout.ClusterPlans.Count; planIndex++)
			{
				ClusterRoomPlan plan = roomPlanningLayout.ClusterPlans[planIndex];
				plansByCluster.Add(plan.ClusterId, plan);
			}

			for (int clusterIndex = 0; clusterIndex < orderedClusterIds.Count; clusterIndex++)
			{
				int clusterId = orderedClusterIds[clusterIndex];
				List<PlannedRoom> orderedPlans = new List<PlannedRoom>(plansByCluster[clusterId].Rooms);
				orderedPlans.Sort((first, second) => first.Id.CompareTo(second.Id));
				List<FloorRoom> clusterRooms = new List<FloorRoom>(orderedPlans.Count);
				for (int roomIndex = 0; roomIndex < orderedPlans.Count; roomIndex++)
				{
					float priorityVariation = Mathf.Lerp(0.9f, 1.1f, (float)random.NextDouble());
					FloorRoom room = new FloorRoom(orderedPlans[roomIndex], priorityVariation);
					rooms.Add(room);
					roomsById.Add(room.Id, room);
					clusterRooms.Add(room);
				}

				roomsByCluster.Add(clusterId, clusterRooms);
				if (clusterRooms.Count == 1)
				{
					FloorRoom room = clusterRooms[0];
					List<Vector2Int> footprint = footprintsByCluster[clusterId];
					for (int cellIndex = 0; cellIndex < footprint.Count; cellIndex++)
					{
						Grid.SetCell(footprint[cellIndex], CellType.Room, clusterId, room.Id);
					}

					room.InitializeCompleteFootprint(footprint);
				}
				else
				{
					for (int roomIndex = 0; roomIndex < clusterRooms.Count; roomIndex++)
					{
						FloorRoom room = clusterRooms[roomIndex];
						Grid.SetCell(room.SeedPosition, CellType.Room, clusterId, room.Id);
						room.InitializeSeed();
					}
				}
			}

			SkipCompletedClusters();
			if (currentClusterIndex >= orderedClusterIds.Count)
			{
				CompleteSimulation();
			}
		}

		private List<FloorRoom> GetSelectableRooms(int clusterId)
		{
			List<FloorRoom> selectable = new List<FloorRoom>();
			List<FloorRoom> clusterRooms = roomsByCluster[clusterId];
			for (int roomIndex = 0; roomIndex < clusterRooms.Count; roomIndex++)
			{
				if (clusterRooms[roomIndex].CanReceiveOrdinaryGrowth)
				{
					selectable.Add(clusterRooms[roomIndex]);
				}
			}

			return selectable;
		}

		private FloorRoom SelectRoomWeighted(IReadOnlyList<FloorRoom> selectableRooms)
		{
			double totalWeight = 0d;
			for (int roomIndex = 0; roomIndex < selectableRooms.Count; roomIndex++)
			{
				totalWeight += CalculateRoomSchedulingWeight(selectableRooms[roomIndex]);
			}

			double selection = random.NextDouble() * totalWeight;
			double cumulative = 0d;
			for (int roomIndex = 0; roomIndex < selectableRooms.Count; roomIndex++)
			{
				cumulative += CalculateRoomSchedulingWeight(selectableRooms[roomIndex]);
				if (selection <= cumulative)
				{
					return selectableRooms[roomIndex];
				}
			}

			return selectableRooms[selectableRooms.Count - 1];
		}

		private static float CalculateRoomSchedulingWeight(FloorRoom room)
		{
			float completion = room.CurrentArea / (float)Math.Max(1, room.TargetArea);
			float urgency = Mathf.Clamp01(1f - completion);
			return room.PriorityVariation * (0.25f + 1.75f * urgency);
		}

		private void BeginCleanup()
		{
			currentClusterInCleanup = true;
			Phase = RoomGrowthPhase.CoverageCleanup;
			if (currentClusterIndex < orderedClusterIds.Count)
			{
				List<FloorRoom> clusterRooms = roomsByCluster[orderedClusterIds[currentClusterIndex]];
				for (int roomIndex = 0; roomIndex < clusterRooms.Count; roomIndex++)
				{
					clusterRooms[roomIndex].MarkBlocked();
				}
			}
		}

		private bool CommitOneCleanupClaim(int clusterId)
		{
			List<CleanupCandidate> candidates = BuildCleanupCandidates(clusterId);
			if (candidates.Count == 0)
			{
				FailCurrentCluster(
					$"Cluster {clusterId} retains unassigned territory with no cardinally adjacent room.");
				return false;
			}

			CleanupCandidate selected = SelectCleanupCandidateWeighted(candidates);
			GridCell currentCell = Grid.GetCell(selected.Coordinate);
			if (currentCell.Type != CellType.Cluster ||
			    currentCell.ClusterId != clusterId ||
			    !HasAdjacentRoom(selected.Coordinate, selected.Room.Id))
			{
				FailCurrentCluster(
					$"Cleanup candidate {selected.Coordinate} for room {selected.Room.Id} became invalid.");
				return false;
			}

			Grid.SetCell(selected.Coordinate, CellType.Room, clusterId, selected.Room.Id);
			selected.Room.CommitCleanupClaim(selected.Coordinate);
			CleanupClaims++;
			List<Vector2Int> claimedCell = new List<Vector2Int> { selected.Coordinate };
			LastCommittedPatch = new RoomExpansionPatch(
				selected.Room.Id,
				clusterId,
				selected.Direction,
				1,
				1,
				claimedCell,
				claimedCell,
				selected.SharedEdges,
				selected.CompactnessComponent,
				0f,
				selected.TargetComponent,
				0f,
				0f,
				selected.TotalScore,
				true);

			if (CountAvailableClusterCells(clusterId) == 0)
			{
				CompleteCurrentClusterAndAdvance();
			}

			return true;
		}

		private List<CleanupCandidate> BuildCleanupCandidates(int clusterId)
		{
			List<CleanupCandidate> candidates = new List<CleanupCandidate>();
			List<Vector2Int> footprint = footprintsByCluster[clusterId];
			for (int cellIndex = 0; cellIndex < footprint.Count; cellIndex++)
			{
				Vector2Int coordinate = footprint[cellIndex];
				GridCell cell = Grid.GetCell(coordinate);
				if (cell.Type != CellType.Cluster || cell.ClusterId != clusterId)
				{
					continue;
				}

				Dictionary<int, CleanupNeighbor> neighboringRooms = new Dictionary<int, CleanupNeighbor>();
				foreach (Vector2Int neighbor in Grid.GetNeighbors(coordinate))
				{
					GridCell neighborCell = Grid.GetCell(neighbor);
					if (neighborCell.Type != CellType.Room || neighborCell.ClusterId != clusterId)
					{
						continue;
					}

					CleanupNeighbor info;
					if (!neighboringRooms.TryGetValue(neighborCell.RoomId, out info))
					{
						info = new CleanupNeighbor
						{
							RoomId = neighborCell.RoomId,
							Direction = DirectionFromStep(coordinate - neighbor),
							SharedEdges = 0
						};
					}

					info.SharedEdges++;
					neighboringRooms[neighborCell.RoomId] = info;
				}

				List<int> neighboringRoomIds = new List<int>(neighboringRooms.Keys);
				neighboringRoomIds.Sort();
				for (int roomIndex = 0; roomIndex < neighboringRoomIds.Count; roomIndex++)
				{
					CleanupNeighbor neighborInfo = neighboringRooms[neighboringRoomIds[roomIndex]];
					FloorRoom room = roomsById[neighborInfo.RoomId];
					float contactRatio = neighborInfo.SharedEdges / 4f;
					float urgency = Mathf.Clamp01(
						1f - room.CurrentArea / (float)Math.Max(1, room.TargetArea));
					float compactness = 1.5f * contactRatio;
					float targetComponent = urgency;
					candidates.Add(new CleanupCandidate
					{
						Room = room,
						Coordinate = coordinate,
						Direction = neighborInfo.Direction,
						SharedEdges = neighborInfo.SharedEdges,
						CompactnessComponent = compactness,
						TargetComponent = targetComponent,
						TotalScore = 1f + compactness + targetComponent
					});
				}
			}

			return candidates;
		}

		private CleanupCandidate SelectCleanupCandidateWeighted(IReadOnlyList<CleanupCandidate> candidates)
		{
			double totalWeight = 0d;
			for (int candidateIndex = 0; candidateIndex < candidates.Count; candidateIndex++)
			{
				totalWeight += candidates[candidateIndex].TotalScore;
			}

			double selection = random.NextDouble() * totalWeight;
			double cumulative = 0d;
			for (int candidateIndex = 0; candidateIndex < candidates.Count; candidateIndex++)
			{
				cumulative += candidates[candidateIndex].TotalScore;
				if (selection <= cumulative)
				{
					return candidates[candidateIndex];
				}
			}

			return candidates[candidates.Count - 1];
		}

		private void CompleteCurrentClusterAndAdvance()
		{
			if (currentClusterIndex >= orderedClusterIds.Count)
			{
				return;
			}

			int clusterId = orderedClusterIds[currentClusterIndex];
			List<FloorRoom> clusterRooms = roomsByCluster[clusterId];
			for (int roomIndex = 0; roomIndex < clusterRooms.Count; roomIndex++)
			{
				clusterRooms[roomIndex].MarkCompleted();
			}

			currentClusterIndex++;
			currentClusterInCleanup = false;
			Phase = SafetyLimitReached
				? RoomGrowthPhase.CoverageCleanup
				: RoomGrowthPhase.OrdinaryGrowth;
			SkipCompletedClusters();
			if (currentClusterIndex >= orderedClusterIds.Count)
			{
				CompleteSimulation();
			}
		}

		private void SkipCompletedClusters()
		{
			while (currentClusterIndex < orderedClusterIds.Count &&
			       CountAvailableClusterCells(orderedClusterIds[currentClusterIndex]) == 0)
			{
				List<FloorRoom> clusterRooms = roomsByCluster[orderedClusterIds[currentClusterIndex]];
				for (int roomIndex = 0; roomIndex < clusterRooms.Count; roomIndex++)
				{
					clusterRooms[roomIndex].MarkCompleted();
				}

				currentClusterIndex++;
			}
		}

		private void CompleteSimulation()
		{
			string completionError = FindCompletionError();
			if (!string.IsNullOrEmpty(completionError))
			{
				FailureReason = completionError;
				Phase = RoomGrowthPhase.Failed;
				for (int roomIndex = 0; roomIndex < rooms.Count; roomIndex++)
				{
					rooms[roomIndex].MarkFailed();
				}

				return;
			}

			Phase = RoomGrowthPhase.Completed;
			FailureReason = string.Empty;
		}

		private string FindCompletionError()
		{
			for (int clusterIndex = 0; clusterIndex < orderedClusterIds.Count; clusterIndex++)
			{
				int clusterId = orderedClusterIds[clusterIndex];
				List<Vector2Int> footprint = footprintsByCluster[clusterId];
				for (int cellIndex = 0; cellIndex < footprint.Count; cellIndex++)
				{
					GridCell cell = Grid.GetCell(footprint[cellIndex]);
					FloorRoom owner;
					if (cell.Type != CellType.Room || cell.ClusterId != clusterId ||
					    !roomsById.TryGetValue(cell.RoomId, out owner) || owner.ClusterId != clusterId ||
					    !owner.OwnsCell(footprint[cellIndex]))
					{
						return $"Cluster {clusterId} cell {footprint[cellIndex]} is not assigned to a valid parent room.";
					}
				}
			}

			for (int roomIndex = 0; roomIndex < rooms.Count; roomIndex++)
			{
				FloorRoom room = rooms[roomIndex];
				if (room.OwnedCells.Count == 0)
				{
					return $"Room {room.Id} has no owned cells.";
				}

				HashSet<Vector2Int> owned = new HashSet<Vector2Int>(room.OwnedCells);
				for (int cellIndex = 0; cellIndex < room.OwnedCells.Count; cellIndex++)
				{
					GridCell cell = Grid.GetCell(room.OwnedCells[cellIndex]);
					if (cell.Type != CellType.Room || cell.ClusterId != room.ClusterId || cell.RoomId != room.Id)
					{
						return $"Room {room.Id} ownership disagrees with grid cell {room.OwnedCells[cellIndex]}.";
					}
				}

				HashSet<Vector2Int> visited = new HashSet<Vector2Int> { room.OwnedCells[0] };
				Queue<Vector2Int> queue = new Queue<Vector2Int>();
				queue.Enqueue(room.OwnedCells[0]);
				while (queue.Count > 0)
				{
					Vector2Int current = queue.Dequeue();
					TryEnqueue(current + Vector2Int.up, owned, visited, queue);
					TryEnqueue(current + Vector2Int.right, owned, visited, queue);
					TryEnqueue(current + Vector2Int.down, owned, visited, queue);
					TryEnqueue(current + Vector2Int.left, owned, visited, queue);
				}

				if (visited.Count != owned.Count)
				{
					return $"Room {room.Id} is not four-connected.";
				}
			}

			return string.Empty;
		}

		private void FailCurrentCluster(string reason)
		{
			int clusterId = CurrentClusterId;
			clusterFailureReasons[clusterId] = reason;
			if (roomsByCluster.ContainsKey(clusterId))
			{
				List<FloorRoom> clusterRooms = roomsByCluster[clusterId];
				for (int roomIndex = 0; roomIndex < clusterRooms.Count; roomIndex++)
				{
					clusterRooms[roomIndex].MarkFailed();
				}
			}

			FailureReason = reason;
			Phase = RoomGrowthPhase.Failed;
		}

		private int CountAvailableClusterCells(int clusterId)
		{
			int count = 0;
			List<Vector2Int> footprint = footprintsByCluster[clusterId];
			for (int cellIndex = 0; cellIndex < footprint.Count; cellIndex++)
			{
				GridCell cell = Grid.GetCell(footprint[cellIndex]);
				if (cell.Type == CellType.Cluster && cell.ClusterId == clusterId)
				{
					count++;
				}
			}

			return count;
		}

		private bool HasAdjacentRoom(Vector2Int coordinate, int roomId)
		{
			foreach (Vector2Int neighbor in Grid.GetNeighbors(coordinate))
			{
				GridCell neighborCell = Grid.GetCell(neighbor);
				if (neighborCell.Type == CellType.Room && neighborCell.RoomId == roomId)
				{
					return true;
				}
			}

			return false;
		}

		private void ResetRejections()
		{
			rejections.OutOfBounds = 0;
			rejections.Corridor = 0;
			rejections.ForeignCluster = 0;
			rejections.OtherRoom = 0;
			rejections.OtherOccupied = 0;
			rejections.NoNewTerritory = 0;
			rejections.NoExistingContact = 0;
			rejections.Duplicate = 0;
			rejections.CommitInvalidated = 0;
		}

		private static void EnsureFootprintConnected(
			int clusterId,
			ISet<Vector2Int> footprint,
			Vector2Int start)
		{
			HashSet<Vector2Int> visited = new HashSet<Vector2Int> { start };
			Queue<Vector2Int> queue = new Queue<Vector2Int>();
			queue.Enqueue(start);
			while (queue.Count > 0)
			{
				Vector2Int current = queue.Dequeue();
				TryEnqueue(current + Vector2Int.up, footprint, visited, queue);
				TryEnqueue(current + Vector2Int.right, footprint, visited, queue);
				TryEnqueue(current + Vector2Int.down, footprint, visited, queue);
				TryEnqueue(current + Vector2Int.left, footprint, visited, queue);
			}

			if (visited.Count != footprint.Count)
			{
				throw new InvalidOperationException($"Cluster {clusterId} footprint is disconnected.");
			}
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

		private static CardinalDirection DirectionFromStep(Vector2Int step)
		{
			if (step == Vector2Int.up)
			{
				return CardinalDirection.North;
			}

			if (step == Vector2Int.right)
			{
				return CardinalDirection.East;
			}

			if (step == Vector2Int.down)
			{
				return CardinalDirection.South;
			}

			return CardinalDirection.West;
		}

		private static int CompareCoordinates(Vector2Int first, Vector2Int second)
		{
			int yComparison = first.y.CompareTo(second.y);
			return yComparison != 0 ? yComparison : first.x.CompareTo(second.x);
		}

		private sealed class CleanupCandidate
		{
			public FloorRoom Room;
			public Vector2Int Coordinate;
			public CardinalDirection Direction;
			public int SharedEdges;
			public float CompactnessComponent;
			public float TargetComponent;
			public float TotalScore;
		}

		private struct CleanupNeighbor
		{
			public int RoomId;
			public CardinalDirection Direction;
			public int SharedEdges;
		}
	}
}
