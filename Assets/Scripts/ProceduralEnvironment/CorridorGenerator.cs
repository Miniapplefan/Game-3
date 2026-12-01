using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Game3.ProceduralEnvironment
{
	/// <summary>
	/// Generates independent, forward-progressing corridor centerlines and reserves
	/// their rasterized footprints on a clean floor grid.
	/// </summary>
	public static class CorridorGenerator
	{
		private const int NormalDriftPhaseAdjustments = 2;
		private const int ExtendedDriftPhaseAdjustments = 4;
		private const int MaximumCandidateAttemptsPerCorridor = 12;

		public static CorridorLayout Generate(
			FloorGrid grid,
			FloorGenerationConfig configuration,
			Random random)
		{
			if (grid == null)
			{
				throw new ArgumentNullException(nameof(grid));
			}

			if (configuration == null)
			{
				throw new ArgumentNullException(nameof(configuration));
			}

			if (random == null)
			{
				throw new ArgumentNullException(nameof(random));
			}

			configuration.Validate();
			ValidateGridMatchesConfiguration(grid, configuration);
			EnsureGridIsUnclaimed(grid);

			int initialCapacity = Math.Min(configuration.CorridorCount, grid.Count);
			List<FloorCorridor> corridors = new List<FloorCorridor>(initialCapacity);
			int parallelClearanceCells = configuration.CorridorParallelClearanceCells;
			int parallelConflictRejectionCount = 0;

			for (int requestedIndex = 0; requestedIndex < configuration.CorridorCount; requestedIndex++)
			{
				for (int candidateAttempt = 0;
				     candidateAttempt < MaximumCandidateAttemptsPerCorridor;
				     candidateAttempt++)
				{
					FloorCorridor corridor;
					if (!TryGenerateCorridor(
						grid,
						configuration,
						random,
						corridors.Count,
						parallelClearanceCells,
						out corridor))
					{
						continue;
					}

					if (HasParallelCorridorConflict(corridor, corridors, parallelClearanceCells))
					{
						parallelConflictRejectionCount++;
						continue;
					}

					ReserveFootprint(grid, corridor.Footprint);
					corridors.Add(corridor);
					break;
				}
			}

			CorridorGenerationReport report = CorridorDiagnostics.Build(
				grid,
				corridors,
				configuration.CorridorCount,
				parallelClearanceCells,
				parallelConflictRejectionCount);

			return new CorridorLayout(grid, corridors, report);
		}

		private static bool TryGenerateCorridor(
			FloorGrid grid,
			FloorGenerationConfig configuration,
			Random random,
			int corridorId,
			int parallelClearanceCells,
			out FloorCorridor corridor)
		{
			corridor = null;
			int nominalWidth = NextInclusive(
				random,
				configuration.MinimumCorridorWidth,
				configuration.MaximumCorridorWidth);
			int minimumTargetLength = Math.Max(
				1,
				configuration.MaximumCorridorLength / 2 + configuration.MaximumCorridorLength % 2);
			int targetLength = NextInclusive(
				random,
				minimumTargetLength,
				configuration.MaximumCorridorLength);

			CardinalDirection[] directions =
			{
				CardinalDirection.North,
				CardinalDirection.East,
				CardinalDirection.South,
				CardinalDirection.West
			};
			ShuffleDirections(directions, random);

			CardinalDirection forwardDirection;
			Vector2Int startPosition;
			bool foundStart = TryChooseStart(
				grid,
				directions,
				nominalWidth,
				minimumTargetLength,
				parallelClearanceCells,
				random,
				out forwardDirection,
				out startPosition);

			if (!foundStart)
			{
				foundStart = TryChooseStart(
					grid,
					directions,
					nominalWidth,
					1,
					parallelClearanceCells,
					random,
					out forwardDirection,
					out startPosition);
			}

			if (!foundStart)
			{
				return false;
			}

			int lateralAdjustmentCount;
			int driftReversalCount;
			int maximumLateralOffset;
			List<Vector2Int> centerline = GenerateCenterline(
				grid,
				configuration,
				random,
				startPosition,
				forwardDirection,
				nominalWidth,
				targetLength,
				parallelClearanceCells,
				out lateralAdjustmentCount,
				out driftReversalCount,
				out maximumLateralOffset);

			if (centerline.Count < 2)
			{
				return false;
			}

			List<Vector2Int> footprint = BuildFootprint(centerline, forwardDirection, nominalWidth);
			int longestStraightRun = CalculateLongestStraightRun(centerline);
			int longestPerimeterRun = CalculateLongestPerimeterAdjacentRun(
				grid,
				centerline,
				forwardDirection,
				nominalWidth);

			corridor = new FloorCorridor(
				corridorId,
				startPosition,
				forwardDirection,
				nominalWidth,
				centerline,
				footprint,
				lateralAdjustmentCount,
				driftReversalCount,
				maximumLateralOffset,
				longestStraightRun,
				longestPerimeterRun);
			return true;
		}

		private static bool TryChooseStart(
			FloorGrid grid,
			CardinalDirection[] directions,
			int nominalWidth,
			int minimumForwardSteps,
			int parallelClearanceCells,
			Random random,
			out CardinalDirection selectedDirection,
			out Vector2Int selectedPosition)
		{
			for (int directionIndex = 0; directionIndex < directions.Length; directionIndex++)
			{
				CardinalDirection direction = directions[directionIndex];
				List<Vector2Int> candidates = BuildStartCandidates(
					grid,
					direction,
					nominalWidth,
					minimumForwardSteps,
					parallelClearanceCells);

				if (candidates.Count > 0)
				{
					selectedDirection = direction;
					selectedPosition = candidates[random.Next(candidates.Count)];
					return true;
				}
			}

			selectedDirection = CardinalDirection.North;
			selectedPosition = default(Vector2Int);
			return false;
		}

		private static List<Vector2Int> BuildStartCandidates(
			FloorGrid grid,
			CardinalDirection direction,
			int nominalWidth,
			int minimumForwardSteps,
			int parallelClearanceCells)
		{
			List<Vector2Int> candidates = new List<Vector2Int>();
			for (int y = 0; y < grid.Height; y++)
			{
				for (int x = 0; x < grid.Width; x++)
				{
					Vector2Int coordinate = new Vector2Int(x, y);
					if (!CanOccupyCenterline(
						grid,
						coordinate,
						direction,
						nominalWidth,
						parallelClearanceCells))
					{
						continue;
					}

					if (CountAvailableForwardSteps(
						grid,
						coordinate,
						direction,
						nominalWidth,
						parallelClearanceCells) < minimumForwardSteps)
					{
						continue;
					}

					candidates.Add(coordinate);
				}
			}

			return candidates;
		}

		private static int CountAvailableForwardSteps(
			FloorGrid grid,
			Vector2Int start,
			CardinalDirection direction,
			int nominalWidth,
			int parallelClearanceCells)
		{
			Vector2Int forward = ToVector(direction);
			Vector2Int current = start;
			int count = 0;

			while (CanOccupyCenterline(
				grid,
				current + forward,
				direction,
				nominalWidth,
				parallelClearanceCells))
			{
				current += forward;
				count++;
			}

			return count;
		}

		private static List<Vector2Int> GenerateCenterline(
			FloorGrid grid,
			FloorGenerationConfig configuration,
			Random random,
			Vector2Int start,
			CardinalDirection direction,
			int nominalWidth,
			int targetLength,
			int parallelClearanceCells,
			out int lateralAdjustmentCount,
			out int driftReversalCount,
			out int maximumLateralOffset)
		{
			int initialCapacity = Math.Min(targetLength, grid.Count - 1) + 1;
			List<Vector2Int> centerline = new List<Vector2Int>(initialCapacity) { start };
			Vector2Int forward = ToVector(direction);
			Vector2Int perpendicular = new Vector2Int(-forward.y, forward.x);
			int currentLateralOffset = 0;
			int driftSign = random.Next(2) == 0 ? -1 : 1;
			int lastSuccessfulDriftSign = 0;
			int adjustmentsInPhase = 0;
			int phaseQuota = SampleDriftPhaseQuota(random, configuration.ExtendedCorridorDriftProbability);
			int forwardInterval = NextInclusive(
				random,
				configuration.MinimumCorridorForwardInterval,
				configuration.MaximumCorridorForwardInterval);
			int forwardStepsSinceAdjustment = 0;

			lateralAdjustmentCount = 0;
			driftReversalCount = 0;
			maximumLateralOffset = 0;

			while (centerline.Count - 1 < targetLength)
			{
				Vector2Int current = centerline[centerline.Count - 1];
				if (!CanOccupyCenterline(
					grid,
					current + forward,
					direction,
					nominalWidth,
					parallelClearanceCells))
				{
					break;
				}

				bool adjustmentDue =
					configuration.MaximumCorridorLateralDisplacement > 0 &&
					forwardStepsSinceAdjustment >= forwardInterval &&
					(long)centerline.Count - 1 + configuration.CorridorLateralStepSize < targetLength;

				if (adjustmentDue)
				{
					if (adjustmentsInPhase >= phaseQuota)
					{
						driftSign = -driftSign;
						adjustmentsInPhase = 0;
						phaseQuota = SampleDriftPhaseQuota(
							random,
							configuration.ExtendedCorridorDriftProbability);
					}

					int appliedSign;
					bool adjusted = TryAppendLateralAdjustment(
						grid,
						centerline,
						direction,
						nominalWidth,
						parallelClearanceCells,
						forward,
						perpendicular,
						driftSign,
						configuration.CorridorLateralStepSize,
						configuration.MaximumCorridorLateralDisplacement,
						currentLateralOffset,
						out currentLateralOffset,
						out appliedSign);

					if (!adjusted)
					{
						driftSign = -driftSign;
						adjustmentsInPhase = 0;
						phaseQuota = SampleDriftPhaseQuota(
							random,
							configuration.ExtendedCorridorDriftProbability);
						adjusted = TryAppendLateralAdjustment(
							grid,
							centerline,
							direction,
							nominalWidth,
							parallelClearanceCells,
							forward,
							perpendicular,
							driftSign,
							configuration.CorridorLateralStepSize,
							configuration.MaximumCorridorLateralDisplacement,
							currentLateralOffset,
							out currentLateralOffset,
							out appliedSign);
					}

					if (adjusted)
					{
						lateralAdjustmentCount++;
						adjustmentsInPhase++;
						maximumLateralOffset = Math.Max(maximumLateralOffset, Math.Abs(currentLateralOffset));

						if (lastSuccessfulDriftSign != 0 && appliedSign != lastSuccessfulDriftSign)
						{
							driftReversalCount++;
						}

						lastSuccessfulDriftSign = appliedSign;
					}

					forwardStepsSinceAdjustment = 0;
					forwardInterval = NextInclusive(
						random,
						configuration.MinimumCorridorForwardInterval,
						configuration.MaximumCorridorForwardInterval);
				}

				if (centerline.Count - 1 >= targetLength)
				{
					break;
				}

				current = centerline[centerline.Count - 1];
				Vector2Int nextForward = current + forward;
				if (!CanOccupyCenterline(
					grid,
					nextForward,
					direction,
					nominalWidth,
					parallelClearanceCells))
				{
					break;
				}

				centerline.Add(nextForward);
				forwardStepsSinceAdjustment++;
			}

			return centerline;
		}

		private static bool TryAppendLateralAdjustment(
			FloorGrid grid,
			List<Vector2Int> centerline,
			CardinalDirection direction,
			int nominalWidth,
			int parallelClearanceCells,
			Vector2Int forward,
			Vector2Int perpendicular,
			int driftSign,
			int lateralStepSize,
			int maximumLateralDisplacement,
			int currentLateralOffset,
			out int resultingLateralOffset,
			out int appliedSign)
		{
			resultingLateralOffset = currentLateralOffset;
			appliedSign = driftSign;
			long proposedOffsetValue = (long)currentLateralOffset + driftSign * (long)lateralStepSize;
			if (proposedOffsetValue < -maximumLateralDisplacement ||
			    proposedOffsetValue > maximumLateralDisplacement)
			{
				return false;
			}

			int proposedOffset = (int)proposedOffsetValue;

			Vector2Int current = centerline[centerline.Count - 1];
			List<Vector2Int> proposedCells = new List<Vector2Int>(lateralStepSize);
			for (int step = 1; step <= lateralStepSize; step++)
			{
				Vector2Int proposed = current + perpendicular * (driftSign * step);
				if (!CanOccupyCenterline(
					grid,
					proposed,
					direction,
					nominalWidth,
					parallelClearanceCells))
				{
					return false;
				}

				proposedCells.Add(proposed);
			}

			Vector2Int finalPosition = proposedCells[proposedCells.Count - 1];
			if (!CanOccupyCenterline(
				grid,
				finalPosition + forward,
				direction,
				nominalWidth,
				parallelClearanceCells))
			{
				return false;
			}

			centerline.AddRange(proposedCells);
			resultingLateralOffset = proposedOffset;
			return true;
		}

		private static List<Vector2Int> BuildFootprint(
			IReadOnlyList<Vector2Int> centerline,
			CardinalDirection direction,
			int nominalWidth)
		{
			HashSet<Vector2Int> uniqueCells = new HashSet<Vector2Int>();
			List<Vector2Int> footprint = new List<Vector2Int>();
			Vector2Int perpendicular = GetPerpendicular(direction);
			// Even widths place their extra cell on the positive (counterclockwise)
			// perpendicular side so rasterization is deterministic in every direction.
			int minimumOffset = -((nominalWidth - 1) / 2);
			int maximumOffset = nominalWidth / 2;

			for (int centerlineIndex = 0; centerlineIndex < centerline.Count; centerlineIndex++)
			{
				for (int offset = minimumOffset; offset <= maximumOffset; offset++)
				{
					Vector2Int footprintCell = centerline[centerlineIndex] + perpendicular * offset;
					if (uniqueCells.Add(footprintCell))
					{
						footprint.Add(footprintCell);
					}
				}
			}

			return footprint;
		}

		private static bool CanOccupyCenterline(
			FloorGrid grid,
			Vector2Int centerlineCoordinate,
			CardinalDirection direction,
			int nominalWidth,
			int parallelClearanceCells)
		{
			Vector2Int perpendicular = GetPerpendicular(direction);
			int minimumOffset = -((nominalWidth - 1) / 2);
			int maximumOffset = nominalWidth / 2;

			for (int offset = minimumOffset; offset <= maximumOffset; offset++)
			{
				Vector2Int footprintCell = centerlineCoordinate + perpendicular * offset;
				if (!grid.IsInBounds(footprintCell))
				{
					return false;
				}

				if ((direction == CardinalDirection.East || direction == CardinalDirection.West) &&
				    (footprintCell.y < parallelClearanceCells ||
				     footprintCell.y >= grid.Height - parallelClearanceCells))
				{
					return false;
				}

				if ((direction == CardinalDirection.North || direction == CardinalDirection.South) &&
				    (footprintCell.x < parallelClearanceCells ||
				     footprintCell.x >= grid.Width - parallelClearanceCells))
				{
					return false;
				}
			}

			return true;
		}

		private static bool StripTouchesParallelBoundary(
			FloorGrid grid,
			Vector2Int centerlineCoordinate,
			CardinalDirection direction,
			int nominalWidth)
		{
			Vector2Int perpendicular = GetPerpendicular(direction);
			int minimumOffset = -((nominalWidth - 1) / 2);
			int maximumOffset = nominalWidth / 2;

			for (int offset = minimumOffset; offset <= maximumOffset; offset++)
			{
				Vector2Int cell = centerlineCoordinate + perpendicular * offset;
				if ((direction == CardinalDirection.East || direction == CardinalDirection.West) &&
				    (cell.y == 0 || cell.y == grid.Height - 1))
				{
					return true;
				}

				if ((direction == CardinalDirection.North || direction == CardinalDirection.South) &&
				    (cell.x == 0 || cell.x == grid.Width - 1))
				{
					return true;
				}
			}

			return false;
		}

		private static int CalculateLongestStraightRun(IReadOnlyList<Vector2Int> centerline)
		{
			if (centerline.Count < 2)
			{
				return 0;
			}

			Vector2Int previousDirection = centerline[1] - centerline[0];
			int currentRun = 1;
			int longestRun = 1;

			for (int i = 2; i < centerline.Count; i++)
			{
				Vector2Int stepDirection = centerline[i] - centerline[i - 1];
				if (stepDirection == previousDirection)
				{
					currentRun++;
				}
				else
				{
					previousDirection = stepDirection;
					currentRun = 1;
				}

				longestRun = Math.Max(longestRun, currentRun);
			}

			return longestRun;
		}

		private static int CalculateLongestPerimeterAdjacentRun(
			FloorGrid grid,
			IReadOnlyList<Vector2Int> centerline,
			CardinalDirection direction,
			int nominalWidth)
		{
			int currentRun = 0;
			int longestRun = 0;

			for (int i = 0; i < centerline.Count; i++)
			{
				if (StripTouchesParallelBoundary(grid, centerline[i], direction, nominalWidth))
				{
					currentRun++;
					longestRun = Math.Max(longestRun, currentRun);
				}
				else
				{
					currentRun = 0;
				}
			}

			return longestRun;
		}

		private static bool HasParallelCorridorConflict(
			FloorCorridor candidate,
			IReadOnlyList<FloorCorridor> acceptedCorridors,
			int parallelClearanceCells)
		{
			for (int i = 0; i < acceptedCorridors.Count; i++)
			{
				FloorCorridor accepted = acceptedCorridors[i];
				if (!DirectionsShareAxis(candidate.ForwardDirection, accepted.ForwardDirection))
				{
					continue;
				}

				bool horizontal = IsHorizontal(candidate.ForwardDirection);
				if (CalculateLongitudinalOverlap(candidate, accepted, horizontal) <= 1)
				{
					continue;
				}

				if (FootprintsViolateParallelClearance(
					candidate,
					accepted,
					horizontal,
					parallelClearanceCells))
				{
					return true;
				}
			}

			return false;
		}

		private static int CalculateLongitudinalOverlap(
			FloorCorridor first,
			FloorCorridor second,
			bool horizontal)
		{
			int firstMinimum;
			int firstMaximum;
			GetLongitudinalSpan(first.Centerline, horizontal, out firstMinimum, out firstMaximum);

			int secondMinimum;
			int secondMaximum;
			GetLongitudinalSpan(second.Centerline, horizontal, out secondMinimum, out secondMaximum);

			int overlapStart = Math.Max(firstMinimum, secondMinimum);
			int overlapEnd = Math.Min(firstMaximum, secondMaximum);
			return overlapEnd >= overlapStart ? overlapEnd - overlapStart + 1 : 0;
		}

		private static void GetLongitudinalSpan(
			IReadOnlyList<Vector2Int> centerline,
			bool horizontal,
			out int minimum,
			out int maximum)
		{
			minimum = int.MaxValue;
			maximum = int.MinValue;

			for (int i = 0; i < centerline.Count; i++)
			{
				int coordinate = horizontal ? centerline[i].x : centerline[i].y;
				minimum = Math.Min(minimum, coordinate);
				maximum = Math.Max(maximum, coordinate);
			}
		}

		private static bool FootprintsViolateParallelClearance(
			FloorCorridor first,
			FloorCorridor second,
			bool horizontal,
			int parallelClearanceCells)
		{
			for (int firstIndex = 0; firstIndex < first.Footprint.Count; firstIndex++)
			{
				Vector2Int firstCell = first.Footprint[firstIndex];
				int firstLongitudinal = horizontal ? firstCell.x : firstCell.y;
				int firstLateral = horizontal ? firstCell.y : firstCell.x;

				for (int secondIndex = 0; secondIndex < second.Footprint.Count; secondIndex++)
				{
					Vector2Int secondCell = second.Footprint[secondIndex];
					int secondLongitudinal = horizontal ? secondCell.x : secondCell.y;
					if (firstLongitudinal != secondLongitudinal)
					{
						continue;
					}

					int secondLateral = horizontal ? secondCell.y : secondCell.x;
					// Edge-cell distance must be one greater than the number of
					// required empty cells between the two footprints.
					if (Math.Abs(firstLateral - secondLateral) <= parallelClearanceCells)
					{
						return true;
					}
				}
			}

			return false;
		}

		private static bool DirectionsShareAxis(
			CardinalDirection first,
			CardinalDirection second)
		{
			return IsHorizontal(first) == IsHorizontal(second);
		}

		private static bool IsHorizontal(CardinalDirection direction)
		{
			return direction == CardinalDirection.East || direction == CardinalDirection.West;
		}

		private static void ReserveFootprint(FloorGrid grid, IReadOnlyList<Vector2Int> footprint)
		{
			for (int i = 0; i < footprint.Count; i++)
			{
				Vector2Int coordinate = footprint[i];
				CellType existingType = grid.GetCell(coordinate).Type;
				if (existingType == CellType.Unclaimed)
				{
					grid.SetCell(coordinate, CellType.Corridor);
				}
				else if (existingType != CellType.Corridor)
				{
					throw new InvalidOperationException(
						$"Corridor footprint cannot overwrite {existingType} at {coordinate}.");
				}
			}
		}

		private static void EnsureGridIsUnclaimed(FloorGrid grid)
		{
			foreach (GridCell cell in grid)
			{
				if (cell.Type != CellType.Unclaimed)
				{
					throw new InvalidOperationException(
						"Corridor generation requires a freshly initialized, entirely unclaimed grid.");
				}
			}
		}

		private static void ValidateGridMatchesConfiguration(
			FloorGrid grid,
			FloorGenerationConfig configuration)
		{
			if (grid.Width != configuration.GridWidth ||
			    grid.Height != configuration.GridHeight ||
			    grid.CellSize != configuration.CellSize)
			{
				throw new ArgumentException("The supplied grid does not match the generation configuration.", nameof(grid));
			}
		}

		private static int SampleDriftPhaseQuota(Random random, float extendedProbability)
		{
			return random.NextDouble() < extendedProbability
				? ExtendedDriftPhaseAdjustments
				: NormalDriftPhaseAdjustments;
		}

		private static void ShuffleDirections(CardinalDirection[] directions, Random random)
		{
			for (int i = directions.Length - 1; i > 0; i--)
			{
				int swapIndex = random.Next(i + 1);
				CardinalDirection temporary = directions[i];
				directions[i] = directions[swapIndex];
				directions[swapIndex] = temporary;
			}
		}

		private static int NextInclusive(Random random, int minimum, int maximum)
		{
			if (minimum == maximum)
			{
				return minimum;
			}

			long valueCount = (long)maximum - minimum + 1L;
			return minimum + (int)(random.NextDouble() * valueCount);
		}

		private static Vector2Int GetPerpendicular(CardinalDirection direction)
		{
			Vector2Int forward = ToVector(direction);
			return new Vector2Int(-forward.y, forward.x);
		}

		internal static Vector2Int ToVector(CardinalDirection direction)
		{
			switch (direction)
			{
				case CardinalDirection.North:
					return Vector2Int.up;

				case CardinalDirection.East:
					return Vector2Int.right;

				case CardinalDirection.South:
					return Vector2Int.down;

				case CardinalDirection.West:
					return Vector2Int.left;

				default:
					throw new ArgumentOutOfRangeException(nameof(direction), direction, "Unknown cardinal direction.");
			}
		}
	}
}
