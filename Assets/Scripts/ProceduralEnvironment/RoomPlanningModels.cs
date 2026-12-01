using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	public sealed class ClusterRoomPlan
	{
		private readonly ReadOnlyCollection<PlannedRoom> rooms;
		private readonly ReadOnlyCollection<string> warnings;

		public int ClusterId { get; }
		public int ClusterArea { get; }
		public RectInt Bounds { get; }
		public Vector2 Centroid { get; }
		public int BoundaryCellCount { get; }
		public float RoomSizeMultiplier { get; }
		public int PreferredSeedSpacing { get; }
		public int MinimumSeedSeparation { get; }
		public IReadOnlyList<PlannedRoom> Rooms => rooms;
		public IReadOnlyList<string> Warnings => warnings;
		public int PlannedRoomCount => rooms.Count;

		internal ClusterRoomPlan(
			int clusterId,
			int clusterArea,
			RectInt bounds,
			Vector2 centroid,
			int boundaryCellCount,
			float roomSizeMultiplier,
			int preferredSeedSpacing,
			int minimumSeedSeparation,
			IList<PlannedRoom> rooms,
			IList<string> warnings)
		{
			ClusterId = clusterId;
			ClusterArea = clusterArea;
			Bounds = bounds;
			Centroid = centroid;
			BoundaryCellCount = boundaryCellCount;
			RoomSizeMultiplier = roomSizeMultiplier;
			PreferredSeedSpacing = preferredSeedSpacing;
			MinimumSeedSeparation = minimumSeedSeparation;
			this.rooms = new List<PlannedRoom>(rooms).AsReadOnly();
			this.warnings = new List<string>(warnings).AsReadOnly();
		}
	}

	public sealed class RoomPlanningReport
	{
		private readonly ReadOnlyCollection<ClusterRoomPlan> clusterPlans;
		private readonly ReadOnlyCollection<string> warnings;

		public IReadOnlyList<ClusterRoomPlan> ClusterPlans => clusterPlans;
		public IReadOnlyList<string> Warnings => warnings;
		public int TotalClusterCount { get; }
		public int TotalPlannedRoomCount { get; }
		public float AverageRoomsPerCluster { get; }
		public int SingleRoomClusterCount { get; }
		public float AveragePlannedRoomArea { get; }
		public int MinimumPlannedRoomArea { get; }
		public int MaximumPlannedRoomArea { get; }
		public int WarningCount => warnings.Count;
		public int PlanningFailureCount { get; }

		internal RoomPlanningReport(IList<ClusterRoomPlan> plans, int planningFailureCount)
		{
			clusterPlans = new List<ClusterRoomPlan>(plans).AsReadOnly();
			TotalClusterCount = clusterPlans.Count;
			PlanningFailureCount = planningFailureCount;

			List<string> allWarnings = new List<string>();
			int roomCount = 0;
			int singleRoomClusters = 0;
			long totalRoomArea = 0;
			int minimumRoomArea = int.MaxValue;
			int maximumRoomArea = 0;
			for (int planIndex = 0; planIndex < clusterPlans.Count; planIndex++)
			{
				ClusterRoomPlan plan = clusterPlans[planIndex];
				if (plan.Rooms.Count == 1)
				{
					singleRoomClusters++;
				}

				for (int warningIndex = 0; warningIndex < plan.Warnings.Count; warningIndex++)
				{
					allWarnings.Add($"Cluster {plan.ClusterId}: {plan.Warnings[warningIndex]}");
				}

				for (int roomIndex = 0; roomIndex < plan.Rooms.Count; roomIndex++)
				{
					int area = plan.Rooms[roomIndex].TargetArea;
					roomCount++;
					totalRoomArea += area;
					minimumRoomArea = Math.Min(minimumRoomArea, area);
					maximumRoomArea = Math.Max(maximumRoomArea, area);
				}
			}

			warnings = allWarnings.AsReadOnly();
			TotalPlannedRoomCount = roomCount;
			AverageRoomsPerCluster = TotalClusterCount > 0
				? roomCount / (float)TotalClusterCount
				: 0f;
			SingleRoomClusterCount = singleRoomClusters;
			AveragePlannedRoomArea = roomCount > 0 ? totalRoomArea / (float)roomCount : 0f;
			MinimumPlannedRoomArea = roomCount > 0 ? minimumRoomArea : 0;
			MaximumPlannedRoomArea = maximumRoomArea;
		}
	}

	public sealed class RoomPlanningLayout
	{
		private readonly ReadOnlyCollection<ClusterRoomPlan> clusterPlans;
		private readonly ReadOnlyCollection<PlannedRoom> rooms;

		public CompetitiveGrowthLayout GrowthLayout { get; }
		public FloorGrid Grid => GrowthLayout.Grid;
		public IReadOnlyList<FloorCorridor> Corridors => GrowthLayout.Corridors;
		public IReadOnlyList<FloorCluster> Clusters => GrowthLayout.Clusters;
		public IReadOnlyList<ClusterRoomPlan> ClusterPlans => clusterPlans;
		public IReadOnlyList<PlannedRoom> Rooms => rooms;
		public RoomPlanningReport Report { get; }

		internal RoomPlanningLayout(
			CompetitiveGrowthLayout growthLayout,
			IList<ClusterRoomPlan> plans,
			RoomPlanningReport report)
		{
			GrowthLayout = growthLayout ?? throw new ArgumentNullException(nameof(growthLayout));
			Report = report ?? throw new ArgumentNullException(nameof(report));
			clusterPlans = new List<ClusterRoomPlan>(plans).AsReadOnly();

			List<PlannedRoom> flattenedRooms = new List<PlannedRoom>();
			for (int planIndex = 0; planIndex < clusterPlans.Count; planIndex++)
			{
				flattenedRooms.AddRange(clusterPlans[planIndex].Rooms);
			}

			rooms = flattenedRooms.AsReadOnly();
		}
	}
}
