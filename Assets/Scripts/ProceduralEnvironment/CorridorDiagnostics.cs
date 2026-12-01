using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	public static class CorridorDiagnostics
	{
		public static CorridorGenerationReport Build(
			FloorGrid grid,
			IReadOnlyList<FloorCorridor> corridors,
			int requestedCorridorCount,
			int parallelClearanceCells,
			int parallelConflictRejectionCount)
		{
			if (grid == null)
			{
				throw new ArgumentNullException(nameof(grid));
			}

			if (corridors == null)
			{
				throw new ArgumentNullException(nameof(corridors));
			}

			if (requestedCorridorCount < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(requestedCorridorCount),
					requestedCorridorCount,
					"Requested corridor count cannot be negative.");
			}

			if (parallelClearanceCells < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(parallelClearanceCells),
					parallelClearanceCells,
					"Parallel clearance cannot be negative.");
			}

			if (parallelConflictRejectionCount < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(parallelConflictRejectionCount),
					parallelConflictRejectionCount,
					"Parallel-conflict rejection count cannot be negative.");
			}

			Dictionary<Vector2Int, int> footprintUseCounts = new Dictionary<Vector2Int, int>();
			int longestStraightRun = 0;
			int longestPerimeterRun = 0;

			for (int corridorIndex = 0; corridorIndex < corridors.Count; corridorIndex++)
			{
				FloorCorridor corridor = corridors[corridorIndex];
				longestStraightRun = Mathf.Max(longestStraightRun, corridor.LongestStraightCenterlineRun);
				longestPerimeterRun = Mathf.Max(longestPerimeterRun, corridor.LongestPerimeterAdjacentRun);

				for (int footprintIndex = 0; footprintIndex < corridor.Footprint.Count; footprintIndex++)
				{
					Vector2Int coordinate = corridor.Footprint[footprintIndex];
					int existingCount;
					footprintUseCounts.TryGetValue(coordinate, out existingCount);
					footprintUseCounts[coordinate] = existingCount + 1;
				}
			}

			int overlappingCells = 0;
			foreach (KeyValuePair<Vector2Int, int> pair in footprintUseCounts)
			{
				if (pair.Value > 1)
				{
					overlappingCells++;
				}
			}

			float coveragePercentage = grid.Count > 0
				? footprintUseCounts.Count * 100f / grid.Count
				: 0f;

			return new CorridorGenerationReport(
				requestedCorridorCount,
				corridors.Count,
				footprintUseCounts.Count,
				coveragePercentage,
				overlappingCells,
				parallelClearanceCells,
				parallelConflictRejectionCount,
				longestStraightRun,
				longestPerimeterRun);
		}
	}
}
