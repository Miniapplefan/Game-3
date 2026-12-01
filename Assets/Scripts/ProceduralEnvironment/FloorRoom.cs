using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	public enum RoomGrowthStatus
	{
		Active,
		TargetReached,
		Blocked,
		Completed,
		Failed
	}

	/// <summary>
	/// Mutable growth state for one immutable planned room.
	/// </summary>
	public sealed class FloorRoom
	{
		private readonly List<Vector2Int> ownedCells = new List<Vector2Int>();
		private readonly HashSet<Vector2Int> ownedCellSet = new HashSet<Vector2Int>();
		private readonly ReadOnlyCollection<Vector2Int> readOnlyOwnedCells;

		public PlannedRoom Plan { get; }
		public int Id => Plan.Id;
		public int ClusterId => Plan.ClusterId;
		public Vector2Int SeedPosition => Plan.SeedPosition;
		public int TargetArea => Plan.TargetArea;
		public int ShadeIndex => Plan.ShadeIndex;
		public float PriorityVariation { get; }
		public IReadOnlyList<Vector2Int> OwnedCells => readOnlyOwnedCells;
		public int CurrentArea => ownedCells.Count;
		public int SuccessfulExpansions { get; private set; }
		public int CleanupClaims { get; private set; }
		public RoomGrowthStatus GrowthStatus { get; private set; }
		public bool CanReceiveOrdinaryGrowth =>
			GrowthStatus == RoomGrowthStatus.Active ||
			GrowthStatus == RoomGrowthStatus.TargetReached;

		internal FloorRoom(PlannedRoom plan, float priorityVariation)
		{
			Plan = plan ?? throw new ArgumentNullException(nameof(plan));
			if (priorityVariation <= 0f || float.IsNaN(priorityVariation) || float.IsInfinity(priorityVariation))
			{
				throw new ArgumentOutOfRangeException(
					nameof(priorityVariation),
					priorityVariation,
					"Room priority variation must be finite and greater than zero.");
			}

			PriorityVariation = priorityVariation;
			readOnlyOwnedCells = ownedCells.AsReadOnly();
			GrowthStatus = RoomGrowthStatus.Active;
		}

		public bool OwnsCell(Vector2Int coordinate)
		{
			return ownedCellSet.Contains(coordinate);
		}

		internal void InitializeSeed()
		{
			AddOwnedCell(SeedPosition);
			UpdateTargetStatus();
		}

		internal void InitializeCompleteFootprint(IReadOnlyList<Vector2Int> footprint)
		{
			for (int i = 0; i < footprint.Count; i++)
			{
				AddOwnedCell(footprint[i]);
			}

			GrowthStatus = RoomGrowthStatus.Completed;
		}

		internal void CommitExpansion(IReadOnlyList<Vector2Int> newlyOwnedCells)
		{
			for (int i = 0; i < newlyOwnedCells.Count; i++)
			{
				AddOwnedCell(newlyOwnedCells[i]);
			}

			SuccessfulExpansions++;
			UpdateTargetStatus();
		}

		internal void CommitCleanupClaim(Vector2Int coordinate)
		{
			if (!AddOwnedCell(coordinate))
			{
				throw new InvalidOperationException($"Room {Id} already owns cleanup cell {coordinate}.");
			}

			CleanupClaims++;
			UpdateTargetStatus();
		}

		internal void MarkBlocked()
		{
			if (CanReceiveOrdinaryGrowth)
			{
				GrowthStatus = RoomGrowthStatus.Blocked;
			}
		}

		internal void MarkCompleted()
		{
			GrowthStatus = RoomGrowthStatus.Completed;
		}

		internal void MarkFailed()
		{
			GrowthStatus = RoomGrowthStatus.Failed;
		}

		private bool AddOwnedCell(Vector2Int coordinate)
		{
			if (!ownedCellSet.Add(coordinate))
			{
				return false;
			}

			ownedCells.Add(coordinate);
			return true;
		}

		private void UpdateTargetStatus()
		{
			GrowthStatus = CurrentArea >= TargetArea
				? RoomGrowthStatus.TargetReached
				: RoomGrowthStatus.Active;
		}
	}
}
