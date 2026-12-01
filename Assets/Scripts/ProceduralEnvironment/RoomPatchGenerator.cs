using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Game3.ProceduralEnvironment
{
	internal sealed class RoomPatchCandidate
	{
		public CardinalDirection Direction;
		public int Width;
		public int Depth;
		public List<Vector2Int> Cells;
		public List<Vector2Int> AddedCells;
		public int SharedExistingEdges;
		public float CompactnessComponent;
		public float NeckResistanceComponent;
		public float TargetFitComponent;
		public float OvershootComponent;
		public float StrandingComponent;
		public float TotalScore;

		public RoomExpansionPatch ToCommittedPatch(FloorRoom room)
		{
			return new RoomExpansionPatch(
				room.Id,
				room.ClusterId,
				Direction,
				Width,
				Depth,
				Cells,
				AddedCells,
				SharedExistingEdges,
				CompactnessComponent,
				NeckResistanceComponent,
				TargetFitComponent,
				OvershootComponent,
				StrandingComponent,
				TotalScore,
				false);
		}
	}

	internal static class RoomPatchGenerator
	{
		private const int MaximumSelectableCandidates = 64;
		private const float MinimumCandidateScore = 0.01f;
		private static readonly CardinalDirection[] Directions =
		{
			CardinalDirection.North,
			CardinalDirection.East,
			CardinalDirection.South,
			CardinalDirection.West
		};

		public static List<RoomPatchCandidate> CreateSelectableCandidates(
			FloorGrid grid,
			FloorRoom room,
			IReadOnlyList<FloorRoom> clusterRooms,
			RoomGrowthSettings settings,
			Random random,
			RoomGrowthRejectionCounter rejections)
		{
			List<RoomPatchCandidate> candidates = GenerateAllCandidates(
				grid,
				room,
				settings,
				rejections);
			Shuffle(candidates, random);
			if (candidates.Count > MaximumSelectableCandidates)
			{
				candidates.RemoveRange(MaximumSelectableCandidates, candidates.Count - MaximumSelectableCandidates);
			}

			PreferTargetAreaFit(candidates, room.TargetArea - room.CurrentArea);
			ScoreCandidates(grid, room, clusterRooms, candidates);
			return candidates;
		}

		public static RoomPatchCandidate SelectWeighted(
			IReadOnlyList<RoomPatchCandidate> candidates,
			Random random)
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

		public static bool IsStillValid(
			FloorGrid grid,
			FloorRoom room,
			RoomPatchCandidate candidate)
		{
			for (int cellIndex = 0; cellIndex < candidate.Cells.Count; cellIndex++)
			{
				Vector2Int coordinate = candidate.Cells[cellIndex];
				if (!grid.IsInBounds(coordinate))
				{
					return false;
				}

				GridCell cell = grid.GetCell(coordinate);
				if (cell.Type == CellType.Cluster &&
				    cell.ClusterId == room.ClusterId &&
				    cell.RoomId == -1)
				{
					continue;
				}

				if (cell.Type != CellType.Room ||
				    cell.ClusterId != room.ClusterId ||
				    cell.RoomId != room.Id)
				{
					return false;
				}
			}

			for (int cellIndex = 0; cellIndex < candidate.AddedCells.Count; cellIndex++)
			{
				GridCell cell = grid.GetCell(candidate.AddedCells[cellIndex]);
				if (cell.Type != CellType.Cluster ||
				    cell.ClusterId != room.ClusterId ||
				    cell.RoomId != -1)
				{
					return false;
				}
			}

			return candidate.AddedCells.Count > 0;
		}

		private static List<RoomPatchCandidate> GenerateAllCandidates(
			FloorGrid grid,
			FloorRoom room,
			RoomGrowthSettings settings,
			RoomGrowthRejectionCounter rejections)
		{
			List<Vector2Int> frontier = FindFrontier(grid, room);
			List<RoomPatchCandidate> candidates = new List<RoomPatchCandidate>();
			HashSet<PatchBoundsKey> seenBounds = new HashSet<PatchBoundsKey>();

			for (int frontierIndex = 0; frontierIndex < frontier.Count; frontierIndex++)
			{
				Vector2Int origin = frontier[frontierIndex];
				for (int directionIndex = 0; directionIndex < Directions.Length; directionIndex++)
				{
					CardinalDirection direction = Directions[directionIndex];
					Vector2Int forward = CorridorGenerator.ToVector(direction);
					Vector2Int adjacent = origin + forward;
					if (!IsAvailableParentCell(grid, adjacent, room.ClusterId))
					{
						continue;
					}

					Vector2Int perpendicular = new Vector2Int(-forward.y, forward.x);
					for (int width = settings.MinimumPatchWidth; width <= settings.MaximumPatchWidth; width++)
					{
						for (int depth = settings.MinimumPatchDepth; depth <= settings.MaximumPatchDepth; depth++)
						{
							for (int lateralAlignment = 0; lateralAlignment < width; lateralAlignment++)
							{
								List<Vector2Int> cells = BuildRectangle(
									origin,
									forward,
									perpendicular,
									width,
									depth,
									lateralAlignment);
								PatchBoundsKey bounds = PatchBoundsKey.FromCells(cells);
								if (!seenBounds.Add(bounds))
								{
									rejections.Duplicate++;
									continue;
								}

								RoomPatchCandidate candidate;
								if (TryValidateCandidate(
									grid,
									room,
									direction,
									width,
									depth,
									cells,
									rejections,
									out candidate))
								{
									candidates.Add(candidate);
								}
							}
						}
					}
				}
			}

			return candidates;
		}

		private static List<Vector2Int> FindFrontier(FloorGrid grid, FloorRoom room)
		{
			List<Vector2Int> frontier = new List<Vector2Int>();
			for (int cellIndex = 0; cellIndex < room.OwnedCells.Count; cellIndex++)
			{
				Vector2Int ownedCell = room.OwnedCells[cellIndex];
				foreach (Vector2Int neighbor in grid.GetNeighbors(ownedCell))
				{
					if (IsAvailableParentCell(grid, neighbor, room.ClusterId))
					{
						frontier.Add(ownedCell);
						break;
					}
				}
			}

			frontier.Sort((first, second) =>
			{
				int yComparison = first.y.CompareTo(second.y);
				return yComparison != 0 ? yComparison : first.x.CompareTo(second.x);
			});
			return frontier;
		}

		private static bool IsAvailableParentCell(FloorGrid grid, Vector2Int coordinate, int clusterId)
		{
			if (!grid.IsInBounds(coordinate))
			{
				return false;
			}

			GridCell cell = grid.GetCell(coordinate);
			return cell.Type == CellType.Cluster &&
			       cell.ClusterId == clusterId &&
			       cell.RoomId == -1;
		}

		private static List<Vector2Int> BuildRectangle(
			Vector2Int origin,
			Vector2Int forward,
			Vector2Int perpendicular,
			int width,
			int depth,
			int lateralAlignment)
		{
			List<Vector2Int> cells = new List<Vector2Int>(width * depth);
			Vector2Int firstRow = origin + forward;
			for (int depthIndex = 0; depthIndex < depth; depthIndex++)
			{
				for (int widthIndex = 0; widthIndex < width; widthIndex++)
				{
					cells.Add(
						firstRow +
						forward * depthIndex +
						perpendicular * (widthIndex - lateralAlignment));
				}
			}

			return cells;
		}

		private static bool TryValidateCandidate(
			FloorGrid grid,
			FloorRoom room,
			CardinalDirection direction,
			int width,
			int depth,
			List<Vector2Int> cells,
			RoomGrowthRejectionCounter rejections,
			out RoomPatchCandidate candidate)
		{
			candidate = null;
			List<Vector2Int> addedCells = new List<Vector2Int>();
			for (int cellIndex = 0; cellIndex < cells.Count; cellIndex++)
			{
				Vector2Int coordinate = cells[cellIndex];
				if (!grid.IsInBounds(coordinate))
				{
					rejections.OutOfBounds++;
					return false;
				}

				GridCell cell = grid.GetCell(coordinate);
				switch (cell.Type)
				{
					case CellType.Cluster:
						if (cell.ClusterId != room.ClusterId)
						{
							rejections.ForeignCluster++;
							return false;
						}

						addedCells.Add(coordinate);
						break;

					case CellType.Room:
						if (cell.ClusterId != room.ClusterId)
						{
							rejections.ForeignCluster++;
							return false;
						}

						if (cell.RoomId != room.Id)
						{
							rejections.OtherRoom++;
							return false;
						}

						break;

					case CellType.Corridor:
						rejections.Corridor++;
						return false;

					default:
						rejections.OtherOccupied++;
						return false;
				}
			}

			if (addedCells.Count == 0)
			{
				rejections.NoNewTerritory++;
				return false;
			}

			int sharedExistingEdges = CountSharedExistingEdges(grid, room, addedCells);
			if (sharedExistingEdges == 0)
			{
				rejections.NoExistingContact++;
				return false;
			}

			candidate = new RoomPatchCandidate
			{
				Direction = direction,
				Width = width,
				Depth = depth,
				Cells = cells,
				AddedCells = addedCells,
				SharedExistingEdges = sharedExistingEdges
			};
			return true;
		}

		private static int CountSharedExistingEdges(
			FloorGrid grid,
			FloorRoom room,
			IReadOnlyList<Vector2Int> addedCells)
		{
			int count = 0;
			for (int cellIndex = 0; cellIndex < addedCells.Count; cellIndex++)
			{
				foreach (Vector2Int neighbor in grid.GetNeighbors(addedCells[cellIndex]))
				{
					GridCell neighborCell = grid.GetCell(neighbor);
					if (neighborCell.Type == CellType.Room &&
					    neighborCell.ClusterId == room.ClusterId &&
					    neighborCell.RoomId == room.Id)
					{
						count++;
					}
				}
			}

			return count;
		}

		private static void PreferTargetAreaFit(List<RoomPatchCandidate> candidates, int remainingArea)
		{
			bool hasFittingCandidate = false;
			for (int candidateIndex = 0; candidateIndex < candidates.Count; candidateIndex++)
			{
				if (candidates[candidateIndex].AddedCells.Count <= remainingArea)
				{
					hasFittingCandidate = true;
					break;
				}
			}

			if (hasFittingCandidate)
			{
				candidates.RemoveAll(candidate => candidate.AddedCells.Count > remainingArea);
				return;
			}

			int minimumAddedCells = int.MaxValue;
			for (int candidateIndex = 0; candidateIndex < candidates.Count; candidateIndex++)
			{
				minimumAddedCells = Math.Min(minimumAddedCells, candidates[candidateIndex].AddedCells.Count);
			}

			if (minimumAddedCells != int.MaxValue)
			{
				candidates.RemoveAll(candidate => candidate.AddedCells.Count != minimumAddedCells);
			}
		}

		private static void ScoreCandidates(
			FloorGrid grid,
			FloorRoom room,
			IReadOnlyList<FloorRoom> clusterRooms,
			IReadOnlyList<RoomPatchCandidate> candidates)
		{
			for (int candidateIndex = 0; candidateIndex < candidates.Count; candidateIndex++)
			{
				RoomPatchCandidate candidate = candidates[candidateIndex];
				float contactRatio = Mathf.Clamp01(
					candidate.SharedExistingEdges / (float)Math.Max(1, candidate.AddedCells.Count));
				int projectedArea = room.CurrentArea + candidate.AddedCells.Count;
				float normalizedDifference = Mathf.Clamp01(
					Mathf.Abs(projectedArea - room.TargetArea) / (float)Math.Max(1, room.TargetArea));
				float normalizedOvershoot = Mathf.Clamp01(
					Mathf.Max(0, projectedArea - room.TargetArea) / (float)Math.Max(1, room.TargetArea));
				int strandedRooms = CountNewlyStrandedRooms(
					grid,
					room,
					clusterRooms,
					candidate.AddedCells);

				candidate.CompactnessComponent = 1.5f * contactRatio;
				candidate.NeckResistanceComponent = 0.5f * Mathf.Clamp01(candidate.SharedExistingEdges / 2f);
				candidate.TargetFitComponent = 0.75f * (1f - normalizedDifference);
				candidate.OvershootComponent = -0.75f * normalizedOvershoot;
				candidate.StrandingComponent = -Mathf.Min(2.5f, strandedRooms * 1.25f);
				candidate.TotalScore = Mathf.Max(
					MinimumCandidateScore,
					1f +
					candidate.CompactnessComponent +
					candidate.NeckResistanceComponent +
					candidate.TargetFitComponent +
					candidate.OvershootComponent +
					candidate.StrandingComponent);
			}
		}

		private static int CountNewlyStrandedRooms(
			FloorGrid grid,
			FloorRoom growingRoom,
			IReadOnlyList<FloorRoom> clusterRooms,
			IReadOnlyList<Vector2Int> addedCells)
		{
			HashSet<Vector2Int> claimedByCandidate = new HashSet<Vector2Int>(addedCells);
			int strandedCount = 0;
			for (int roomIndex = 0; roomIndex < clusterRooms.Count; roomIndex++)
			{
				FloorRoom otherRoom = clusterRooms[roomIndex];
				if (otherRoom.Id == growingRoom.Id || otherRoom.CurrentArea >= otherRoom.TargetArea)
				{
					continue;
				}

				bool hadAvailableFrontier = false;
				bool retainsAvailableFrontier = false;
				for (int cellIndex = 0; cellIndex < otherRoom.OwnedCells.Count; cellIndex++)
				{
					foreach (Vector2Int neighbor in grid.GetNeighbors(otherRoom.OwnedCells[cellIndex]))
					{
						if (!IsAvailableParentCell(grid, neighbor, otherRoom.ClusterId))
						{
							continue;
						}

						hadAvailableFrontier = true;
						if (!claimedByCandidate.Contains(neighbor))
						{
							retainsAvailableFrontier = true;
							break;
						}
					}

					if (retainsAvailableFrontier)
					{
						break;
					}
				}

				if (hadAvailableFrontier && !retainsAvailableFrontier)
				{
					strandedCount++;
				}
			}

			return strandedCount;
		}

		private static void Shuffle(List<RoomPatchCandidate> candidates, Random random)
		{
			for (int index = candidates.Count - 1; index > 0; index--)
			{
				int swapIndex = random.Next(index + 1);
				RoomPatchCandidate temporary = candidates[index];
				candidates[index] = candidates[swapIndex];
				candidates[swapIndex] = temporary;
			}
		}

		private readonly struct PatchBoundsKey : IEquatable<PatchBoundsKey>
		{
			private readonly int minimumX;
			private readonly int minimumY;
			private readonly int maximumX;
			private readonly int maximumY;

			private PatchBoundsKey(int minimumX, int minimumY, int maximumX, int maximumY)
			{
				this.minimumX = minimumX;
				this.minimumY = minimumY;
				this.maximumX = maximumX;
				this.maximumY = maximumY;
			}

			public static PatchBoundsKey FromCells(IReadOnlyList<Vector2Int> cells)
			{
				int minimumX = int.MaxValue;
				int minimumY = int.MaxValue;
				int maximumX = int.MinValue;
				int maximumY = int.MinValue;
				for (int cellIndex = 0; cellIndex < cells.Count; cellIndex++)
				{
					minimumX = Math.Min(minimumX, cells[cellIndex].x);
					minimumY = Math.Min(minimumY, cells[cellIndex].y);
					maximumX = Math.Max(maximumX, cells[cellIndex].x);
					maximumY = Math.Max(maximumY, cells[cellIndex].y);
				}

				return new PatchBoundsKey(minimumX, minimumY, maximumX, maximumY);
			}

			public bool Equals(PatchBoundsKey other)
			{
				return minimumX == other.minimumX && minimumY == other.minimumY &&
				       maximumX == other.maximumX && maximumY == other.maximumY;
			}

			public override bool Equals(object obj)
			{
				return obj is PatchBoundsKey && Equals((PatchBoundsKey)obj);
			}

			public override int GetHashCode()
			{
				unchecked
				{
					int hash = minimumX;
					hash = hash * 397 ^ minimumY;
					hash = hash * 397 ^ maximumX;
					hash = hash * 397 ^ maximumY;
					return hash;
				}
			}
		}
	}
}
