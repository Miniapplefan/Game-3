using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	public enum ClusterGrowthStatus
	{
		Active,
		ReachedTarget,
		Blocked,
		SafetyLimitReached
	}

	public enum GrowthTerminationReason
	{
		Running,
		Completed,
		SafetyLimitReached
	}

	public enum ClusterGrowthPhase
	{
		PrimaryGrowth,
		CoverageCleanup,
		Completed
	}

	public sealed class ClusterExpansionPatch
	{
		private readonly ReadOnlyCollection<Vector2Int> cells;
		private readonly ReadOnlyCollection<Vector2Int> addedCells;

		public int ClusterId { get; }
		public CardinalDirection Direction { get; }
		public int Width { get; }
		public int Depth { get; }
		public IReadOnlyList<Vector2Int> Cells => cells;
		public IReadOnlyList<Vector2Int> AddedCells => addedCells;
		public int SharedExistingEdges { get; }
		public float DirectionalComponent { get; }
		public float CompactnessComponent { get; }
		public float NeckResistanceComponent { get; }
		public float BoundaryComponent { get; }
		public float TotalScore { get; }

		internal ClusterExpansionPatch(
			int clusterId,
			CardinalDirection direction,
			int width,
			int depth,
			IList<Vector2Int> cells,
			IList<Vector2Int> addedCells,
			int sharedExistingEdges,
			float directionalComponent,
			float compactnessComponent,
			float neckResistanceComponent,
			float boundaryComponent,
			float totalScore)
		{
			ClusterId = clusterId;
			Direction = direction;
			Width = width;
			Depth = depth;
			this.cells = new List<Vector2Int>(cells).AsReadOnly();
			this.addedCells = new List<Vector2Int>(addedCells).AsReadOnly();
			SharedExistingEdges = sharedExistingEdges;
			DirectionalComponent = directionalComponent;
			CompactnessComponent = compactnessComponent;
			NeckResistanceComponent = neckResistanceComponent;
			BoundaryComponent = boundaryComponent;
			TotalScore = totalScore;
		}
	}

	public sealed class GrowthRejectionSummary
	{
		public int OutOfBounds { get; }
		public int Corridor { get; }
		public int ForeignCluster { get; }
		public int OtherOccupied { get; }
		public int NoNewTerritory { get; }
		public int NoExistingContact { get; }
		public int Duplicate { get; }
		public int CommitInvalidated { get; }
		public int Total => OutOfBounds + Corridor + ForeignCluster + OtherOccupied +
		                    NoNewTerritory + NoExistingContact + Duplicate + CommitInvalidated;

		internal GrowthRejectionSummary(GrowthRejectionCounter source)
		{
			OutOfBounds = source.OutOfBounds;
			Corridor = source.Corridor;
			ForeignCluster = source.ForeignCluster;
			OtherOccupied = source.OtherOccupied;
			NoNewTerritory = source.NoNewTerritory;
			NoExistingContact = source.NoExistingContact;
			Duplicate = source.Duplicate;
			CommitInvalidated = source.CommitInvalidated;
		}
	}

	public sealed class ClusterGrowthMetrics
	{
		public int ClusterId { get; }
		public int TargetArea { get; }
		public int ActualArea { get; }
		public int SuccessfulExpansions { get; }
		public int CoverageClaims { get; }
		public int TargetOvershoot => Math.Max(0, ActualArea - TargetArea);
		public int ExteriorBoundaryCells { get; }
		public ClusterGrowthStatus Status { get; }

		internal ClusterGrowthMetrics(FloorCluster cluster, int exteriorBoundaryCells)
		{
			ClusterId = cluster.Id;
			TargetArea = cluster.TargetArea;
			ActualArea = cluster.CurrentArea;
			SuccessfulExpansions = cluster.SuccessfulExpansions;
			CoverageClaims = cluster.CoverageClaims;
			ExteriorBoundaryCells = exteriorBoundaryCells;
			Status = cluster.GrowthStatus;
		}
	}

	public sealed class ClusterGrowthReport
	{
		private readonly ReadOnlyCollection<ClusterGrowthMetrics> clusterMetrics;
		private readonly ReadOnlyCollection<int> unclaimedComponentSizes;
		private readonly ReadOnlyCollection<int> initialAvailableComponentSizes;

		public int RequestedClusterCount { get; }
		public int ActualClusterCount { get; }
		public int ReachedTargetClusterCount { get; }
		public int BlockedClusterCount { get; }
		public int SafetyLimitClusterCount { get; }
		public IReadOnlyList<ClusterGrowthMetrics> ClusterMetrics => clusterMetrics;
		public int GrowthIterations { get; }
		public int SuccessfulExpansions { get; }
		public int CoverageCleanupClaims { get; }
		public bool PrimaryGrowthSafetyLimitReached { get; }
		public ClusterGrowthPhase Phase { get; }
		public int TargetOvershootCells { get; }
		public int ClustersExceedingTarget { get; }
		public int ForcedComponentClusters { get; }
		public int SeparationOverrides { get; }
		public IReadOnlyList<int> InitialAvailableComponentSizes => initialAvailableComponentSizes;
		public int FailedGrowthOpportunities => Math.Max(0, GrowthIterations - SuccessfulExpansions);
		public GrowthRejectionSummary Rejections { get; }
		public GrowthTerminationReason TerminationReason { get; }
		public int ClusterCells { get; }
		public float ClusterCoveragePercentage { get; }
		public int CorridorCells { get; }
		public float CorridorCoveragePercentage { get; }
		public int UnclaimedCells { get; }
		public float UnclaimedPercentage { get; }
		public IReadOnlyList<int> UnclaimedComponentSizes => unclaimedComponentSizes;
		public int NarrowResidualCells { get; }
		public int LongestUnclaimedExteriorRun { get; }

		internal ClusterGrowthReport(
			int requestedClusterCount,
			IList<ClusterGrowthMetrics> clusterMetrics,
			int growthIterations,
			int successfulExpansions,
			int coverageCleanupClaims,
			bool primaryGrowthSafetyLimitReached,
			ClusterGrowthPhase phase,
			IReadOnlyList<int> initialAvailableComponentSizes,
			int forcedComponentClusters,
			int separationOverrides,
			GrowthRejectionSummary rejections,
			GrowthTerminationReason terminationReason,
			int clusterCells,
			float clusterCoveragePercentage,
			int corridorCells,
			float corridorCoveragePercentage,
			int unclaimedCells,
			float unclaimedPercentage,
			IList<int> unclaimedComponentSizes,
			int narrowResidualCells,
			int longestUnclaimedExteriorRun)
		{
			RequestedClusterCount = requestedClusterCount;
			ActualClusterCount = clusterMetrics.Count;
			this.clusterMetrics = new List<ClusterGrowthMetrics>(clusterMetrics).AsReadOnly();
			int reachedTargetCount = 0;
			int blockedCount = 0;
			int safetyLimitCount = 0;
			for (int i = 0; i < clusterMetrics.Count; i++)
			{
				switch (clusterMetrics[i].Status)
				{
					case ClusterGrowthStatus.ReachedTarget:
						reachedTargetCount++;
						break;

					case ClusterGrowthStatus.Blocked:
						blockedCount++;
						break;

					case ClusterGrowthStatus.SafetyLimitReached:
						safetyLimitCount++;
						break;
				}
			}

			ReachedTargetClusterCount = reachedTargetCount;
			BlockedClusterCount = blockedCount;
			SafetyLimitClusterCount = safetyLimitCount;
			GrowthIterations = growthIterations;
			SuccessfulExpansions = successfulExpansions;
			CoverageCleanupClaims = coverageCleanupClaims;
			PrimaryGrowthSafetyLimitReached = primaryGrowthSafetyLimitReached;
			Phase = phase;
			this.initialAvailableComponentSizes =
				new List<int>(initialAvailableComponentSizes).AsReadOnly();
			ForcedComponentClusters = forcedComponentClusters;
			SeparationOverrides = separationOverrides;
			int targetOvershootCells = 0;
			int clustersExceedingTarget = 0;
			for (int i = 0; i < clusterMetrics.Count; i++)
			{
				if (clusterMetrics[i].TargetOvershoot > 0)
				{
					targetOvershootCells += clusterMetrics[i].TargetOvershoot;
					clustersExceedingTarget++;
				}
			}

			TargetOvershootCells = targetOvershootCells;
			ClustersExceedingTarget = clustersExceedingTarget;
			Rejections = rejections;
			TerminationReason = terminationReason;
			ClusterCells = clusterCells;
			ClusterCoveragePercentage = clusterCoveragePercentage;
			CorridorCells = corridorCells;
			CorridorCoveragePercentage = corridorCoveragePercentage;
			UnclaimedCells = unclaimedCells;
			UnclaimedPercentage = unclaimedPercentage;
			this.unclaimedComponentSizes = new List<int>(unclaimedComponentSizes).AsReadOnly();
			NarrowResidualCells = narrowResidualCells;
			LongestUnclaimedExteriorRun = longestUnclaimedExteriorRun;
		}
	}

	internal sealed class GrowthRejectionCounter
	{
		public int OutOfBounds;
		public int Corridor;
		public int ForeignCluster;
		public int OtherOccupied;
		public int NoNewTerritory;
		public int NoExistingContact;
		public int Duplicate;
		public int CommitInvalidated;
	}
}
