using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	/// <summary>
	/// Initial and evolving state for one floor cluster. Seed-placement details such
	/// as corner anchoring deliberately do not affect the cluster's representation.
	/// </summary>
	public sealed class FloorCluster
	{
		private readonly List<Vector2Int> ownedCells;
		private readonly HashSet<Vector2Int> ownedCellSet;
		private readonly ReadOnlyCollection<Vector2Int> readOnlyOwnedCells;
		private readonly List<PlannedRoom> plannedRooms;
		private readonly ReadOnlyCollection<PlannedRoom> readOnlyPlannedRooms;

		public int Id { get; }
		public Vector2Int SeedPosition { get; }
		public int TargetArea { get; }
		public float GrowthPriority { get; }
		public Vector2 PreferredDirection { get; }
		public float DirectionalStrength { get; }
		public float CompactnessPreference { get; }
		public IReadOnlyList<Vector2Int> OwnedCells => readOnlyOwnedCells;
		public IReadOnlyList<PlannedRoom> PlannedRooms => readOnlyPlannedRooms;
		public int CurrentArea => ownedCells.Count;
		public int SuccessfulExpansions { get; private set; }
		public int CoverageClaims { get; private set; }
		public ClusterGrowthStatus GrowthStatus { get; private set; }
		public bool IsActive => GrowthStatus == ClusterGrowthStatus.Active;

		internal FloorCluster(
			int id,
			Vector2Int seedPosition,
			int targetArea,
			float growthPriority,
			Vector2 preferredDirection,
			float directionalStrength,
			float compactnessPreference)
		{
			if (id < 0)
			{
				throw new ArgumentOutOfRangeException(nameof(id), id, "Cluster ID cannot be negative.");
			}

			if (targetArea <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(targetArea),
					targetArea,
					"Target area must be greater than zero.");
			}

			if (growthPriority <= 0f || float.IsNaN(growthPriority) || float.IsInfinity(growthPriority))
			{
				throw new ArgumentOutOfRangeException(
					nameof(growthPriority),
					growthPriority,
					"Growth priority must be a finite value greater than zero.");
			}

			if (preferredDirection.sqrMagnitude <= Mathf.Epsilon)
			{
				throw new ArgumentException("Preferred direction must be nonzero.", nameof(preferredDirection));
			}

			Id = id;
			SeedPosition = seedPosition;
			TargetArea = targetArea;
			GrowthPriority = growthPriority;
			PreferredDirection = preferredDirection.normalized;
			DirectionalStrength = directionalStrength;
			CompactnessPreference = compactnessPreference;

			ownedCells = new List<Vector2Int> { seedPosition };
			ownedCellSet = new HashSet<Vector2Int> { seedPosition };
			readOnlyOwnedCells = ownedCells.AsReadOnly();
			plannedRooms = new List<PlannedRoom>();
			readOnlyPlannedRooms = plannedRooms.AsReadOnly();
			GrowthStatus = targetArea <= 1
				? ClusterGrowthStatus.ReachedTarget
				: ClusterGrowthStatus.Active;
		}

		public bool OwnsCell(Vector2Int coordinate)
		{
			return ownedCellSet.Contains(coordinate);
		}

		internal bool AddOwnedCell(Vector2Int coordinate)
		{
			if (!ownedCellSet.Add(coordinate))
			{
				return false;
			}

			ownedCells.Add(coordinate);
			return true;
		}

		internal bool RemoveOwnedCell(Vector2Int coordinate)
		{
			if (!ownedCellSet.Remove(coordinate))
			{
				return false;
			}

			ownedCells.Remove(coordinate);
			return true;
		}

		internal void CommitExpansion(IReadOnlyList<Vector2Int> newlyOwnedCells)
		{
			for (int i = 0; i < newlyOwnedCells.Count; i++)
			{
				AddOwnedCell(newlyOwnedCells[i]);
			}

			SuccessfulExpansions++;
			if (CurrentArea >= TargetArea)
			{
				GrowthStatus = ClusterGrowthStatus.ReachedTarget;
			}
		}

		internal void CommitCoverageClaim(Vector2Int newlyOwnedCell)
		{
			if (!AddOwnedCell(newlyOwnedCell))
			{
				throw new InvalidOperationException(
					$"Cluster {Id} already owns cleanup cell {newlyOwnedCell}.");
			}

			CoverageClaims++;
		}

		internal void MarkBlocked()
		{
			if (GrowthStatus == ClusterGrowthStatus.Active)
			{
				GrowthStatus = ClusterGrowthStatus.Blocked;
			}
		}

		internal void MarkSafetyLimitReached()
		{
			if (GrowthStatus == ClusterGrowthStatus.Active)
			{
				GrowthStatus = ClusterGrowthStatus.SafetyLimitReached;
			}
		}

		internal void ReplacePlannedRooms(IReadOnlyList<PlannedRoom> replacements)
		{
			if (replacements == null)
			{
				throw new ArgumentNullException(nameof(replacements));
			}

			HashSet<int> roomIds = new HashSet<int>();
			HashSet<Vector2Int> seedPositions = new HashSet<Vector2Int>();
			long totalTargetArea = 0;
			for (int i = 0; i < replacements.Count; i++)
			{
				PlannedRoom room = replacements[i];
				if (room == null)
				{
					throw new ArgumentException("Planned-room collections cannot contain null entries.", nameof(replacements));
				}

				if (room.ClusterId != Id)
				{
					throw new ArgumentException(
						$"Room {room.Id} belongs to cluster {room.ClusterId}, not cluster {Id}.",
						nameof(replacements));
				}

				if (!roomIds.Add(room.Id))
				{
					throw new ArgumentException($"Room ID {room.Id} appears more than once.", nameof(replacements));
				}

				if (!OwnsCell(room.SeedPosition) || !seedPositions.Add(room.SeedPosition))
				{
					throw new ArgumentException(
						$"Room {room.Id} has an invalid or duplicate seed at {room.SeedPosition}.",
						nameof(replacements));
				}

				totalTargetArea += room.TargetArea;
			}

			if (replacements.Count > 0 && totalTargetArea != CurrentArea)
			{
				throw new ArgumentException(
					$"Planned room targets total {totalTargetArea}, expected cluster area {CurrentArea}.",
					nameof(replacements));
			}

			plannedRooms.Clear();
			for (int i = 0; i < replacements.Count; i++)
			{
				plannedRooms.Add(replacements[i]);
			}
		}

		internal void ClearPlannedRooms()
		{
			plannedRooms.Clear();
		}
	}
}
