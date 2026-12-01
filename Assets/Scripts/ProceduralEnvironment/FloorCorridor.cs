using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	/// <summary>
	/// Immutable record of one generated corridor. The centerline describes route
	/// intent while the footprint contains the actual reserved occupancy cells.
	/// </summary>
	public sealed class FloorCorridor
	{
		private readonly ReadOnlyCollection<Vector2Int> centerline;
		private readonly ReadOnlyCollection<Vector2Int> footprint;

		public int Id { get; }
		public Vector2Int StartPosition { get; }
		public CardinalDirection ForwardDirection { get; }
		public int NominalWidth { get; }
		public IReadOnlyList<Vector2Int> Centerline => centerline;
		public IReadOnlyList<Vector2Int> Footprint => footprint;
		public int LengthInSteps => Math.Max(0, centerline.Count - 1);
		public int LateralAdjustmentCount { get; }
		public int DriftReversalCount { get; }
		public int MaximumLateralOffset { get; }
		public int LongestStraightCenterlineRun { get; }
		public int LongestPerimeterAdjacentRun { get; }

		internal FloorCorridor(
			int id,
			Vector2Int startPosition,
			CardinalDirection forwardDirection,
			int nominalWidth,
			IList<Vector2Int> centerline,
			IList<Vector2Int> footprint,
			int lateralAdjustmentCount,
			int driftReversalCount,
			int maximumLateralOffset,
			int longestStraightCenterlineRun,
			int longestPerimeterAdjacentRun)
		{
			if (id < 0)
			{
				throw new ArgumentOutOfRangeException(nameof(id), id, "Corridor ID cannot be negative.");
			}

			if (nominalWidth <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(nominalWidth),
					nominalWidth,
					"Corridor width must be greater than zero.");
			}

			if (centerline == null || centerline.Count == 0)
			{
				throw new ArgumentException("A corridor requires at least one centerline cell.", nameof(centerline));
			}

			if (footprint == null || footprint.Count == 0)
			{
				throw new ArgumentException("A corridor requires at least one footprint cell.", nameof(footprint));
			}

			Id = id;
			StartPosition = startPosition;
			ForwardDirection = forwardDirection;
			NominalWidth = nominalWidth;
			this.centerline = new List<Vector2Int>(centerline).AsReadOnly();
			this.footprint = new List<Vector2Int>(footprint).AsReadOnly();
			LateralAdjustmentCount = lateralAdjustmentCount;
			DriftReversalCount = driftReversalCount;
			MaximumLateralOffset = maximumLateralOffset;
			LongestStraightCenterlineRun = longestStraightCenterlineRun;
			LongestPerimeterAdjacentRun = longestPerimeterAdjacentRun;
		}
	}
}
