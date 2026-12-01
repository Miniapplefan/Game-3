using System;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	/// <summary>
	/// Immutable planning data for a room that has not yet claimed a footprint.
	/// </summary>
	public sealed class PlannedRoom
	{
		public int Id { get; }
		public int ClusterId { get; }
		public Vector2Int SeedPosition { get; }
		public int TargetArea { get; }
		public int ShadeIndex { get; }

		internal PlannedRoom(
			int id,
			int clusterId,
			Vector2Int seedPosition,
			int targetArea,
			int shadeIndex)
		{
			if (id < 0)
			{
				throw new ArgumentOutOfRangeException(nameof(id), id, "Room ID cannot be negative.");
			}

			if (clusterId < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(clusterId),
					clusterId,
					"Parent cluster ID cannot be negative.");
			}

			if (targetArea <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(targetArea),
					targetArea,
					"Room target area must be greater than zero.");
			}

			if (shadeIndex < 0 || shadeIndex > 3)
			{
				throw new ArgumentOutOfRangeException(
					nameof(shadeIndex),
					shadeIndex,
					"Room shade index must be between zero and three.");
			}

			Id = id;
			ClusterId = clusterId;
			SeedPosition = seedPosition;
			TargetArea = targetArea;
			ShadeIndex = shadeIndex;
		}
	}
}
