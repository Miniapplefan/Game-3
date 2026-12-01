using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	internal static class CompetitiveGrowthDiagnostics
	{
		public static ClusterGrowthReport Build(
			FloorGrid grid,
			IReadOnlyList<FloorCluster> clusters,
			int requestedClusterCount,
			int growthIterations,
			int successfulExpansions,
			int coverageCleanupClaims,
			bool primaryGrowthSafetyLimitReached,
			ClusterGrowthPhase phase,
			SeedPlacementReport seedPlacementReport,
			GrowthRejectionCounter rejections,
			GrowthTerminationReason terminationReason)
		{
			int clusterCells = 0;
			int corridorCells = 0;
			int unclaimedCells = 0;
			foreach (GridCell cell in grid)
			{
				switch (cell.Type)
				{
					case CellType.Cluster:
						clusterCells++;
						break;

					case CellType.Corridor:
						corridorCells++;
						break;

					case CellType.Unclaimed:
						unclaimedCells++;
						break;
				}
			}

			List<ClusterGrowthMetrics> clusterMetrics = new List<ClusterGrowthMetrics>(clusters.Count);
			for (int i = 0; i < clusters.Count; i++)
			{
				clusterMetrics.Add(new ClusterGrowthMetrics(
					clusters[i],
					CountExteriorBoundaryCells(grid, clusters[i])));
			}

			List<int> componentSizes = FindUnclaimedComponentSizes(grid);
			componentSizes.Sort((first, second) => second.CompareTo(first));
			int narrowResidualCells = CountNarrowResidualCells(grid);
			int longestExteriorRun = FindLongestUnclaimedExteriorRun(grid);
			float inverseCellCount = grid.Count > 0 ? 100f / grid.Count : 0f;

			return new ClusterGrowthReport(
				requestedClusterCount,
				clusterMetrics,
				growthIterations,
				successfulExpansions,
				coverageCleanupClaims,
				primaryGrowthSafetyLimitReached,
				phase,
				seedPlacementReport.AvailableComponentSizes,
				seedPlacementReport.MandatoryComponentSeedCount,
				seedPlacementReport.SeparationOverrideCount,
				new GrowthRejectionSummary(rejections),
				terminationReason,
				clusterCells,
				clusterCells * inverseCellCount,
				corridorCells,
				corridorCells * inverseCellCount,
				unclaimedCells,
				unclaimedCells * inverseCellCount,
				componentSizes,
				narrowResidualCells,
				longestExteriorRun);
		}

		private static int CountExteriorBoundaryCells(FloorGrid grid, FloorCluster cluster)
		{
			int count = 0;
			for (int i = 0; i < cluster.OwnedCells.Count; i++)
			{
				Vector2Int cell = cluster.OwnedCells[i];
				if (cell.x == 0 || cell.x == grid.Width - 1 || cell.y == 0 || cell.y == grid.Height - 1)
				{
					count++;
				}
			}

			return count;
		}

		private static List<int> FindUnclaimedComponentSizes(FloorGrid grid)
		{
			bool[] visited = new bool[grid.Count];
			List<int> sizes = new List<int>();
			Queue<Vector2Int> queue = new Queue<Vector2Int>();

			for (int y = 0; y < grid.Height; y++)
			{
				for (int x = 0; x < grid.Width; x++)
				{
					Vector2Int start = new Vector2Int(x, y);
					int startIndex = x + y * grid.Width;
					if (visited[startIndex] || grid.GetCell(start).Type != CellType.Unclaimed)
					{
						continue;
					}

					visited[startIndex] = true;
					queue.Enqueue(start);
					int componentSize = 0;
					while (queue.Count > 0)
					{
						Vector2Int current = queue.Dequeue();
						componentSize++;
						foreach (Vector2Int neighbor in grid.GetNeighbors(current))
						{
							int neighborIndex = neighbor.x + neighbor.y * grid.Width;
							if (!visited[neighborIndex] && grid.GetCell(neighbor).Type == CellType.Unclaimed)
							{
								visited[neighborIndex] = true;
								queue.Enqueue(neighbor);
							}
						}
					}

					sizes.Add(componentSize);
				}
			}

			return sizes;
		}

		private static int CountNarrowResidualCells(FloorGrid grid)
		{
			int count = 0;
			for (int y = 0; y < grid.Height; y++)
			{
				for (int x = 0; x < grid.Width; x++)
				{
					Vector2Int cell = new Vector2Int(x, y);
					if (grid.GetCell(cell).Type != CellType.Unclaimed)
					{
						continue;
					}

					int horizontalSpan = CountSpan(grid, cell, Vector2Int.left) +
					                     CountSpan(grid, cell, Vector2Int.right) + 1;
					int verticalSpan = CountSpan(grid, cell, Vector2Int.down) +
					                   CountSpan(grid, cell, Vector2Int.up) + 1;
					if (horizontalSpan <= 2 || verticalSpan <= 2)
					{
						count++;
					}
				}
			}

			return count;
		}

		private static int CountSpan(FloorGrid grid, Vector2Int origin, Vector2Int direction)
		{
			int count = 0;
			Vector2Int current = origin + direction;
			while (grid.IsInBounds(current) && grid.GetCell(current).Type == CellType.Unclaimed)
			{
				count++;
				current += direction;
			}

			return count;
		}

		private static int FindLongestUnclaimedExteriorRun(FloorGrid grid)
		{
			int longest = 0;
			longest = Math.Max(longest, ScanHorizontalEdge(grid, 0));
			longest = Math.Max(longest, ScanHorizontalEdge(grid, grid.Height - 1));
			longest = Math.Max(longest, ScanVerticalEdge(grid, 0));
			longest = Math.Max(longest, ScanVerticalEdge(grid, grid.Width - 1));
			return longest;
		}

		private static int ScanHorizontalEdge(FloorGrid grid, int y)
		{
			int current = 0;
			int longest = 0;
			for (int x = 0; x < grid.Width; x++)
			{
				if (grid.GetCell(new Vector2Int(x, y)).Type == CellType.Unclaimed)
				{
					current++;
					longest = Math.Max(longest, current);
				}
				else
				{
					current = 0;
				}
			}

			return longest;
		}

		private static int ScanVerticalEdge(FloorGrid grid, int x)
		{
			int current = 0;
			int longest = 0;
			for (int y = 0; y < grid.Height; y++)
			{
				if (grid.GetCell(new Vector2Int(x, y)).Type == CellType.Unclaimed)
				{
					current++;
					longest = Math.Max(longest, current);
				}
				else
				{
					current = 0;
				}
			}

			return longest;
		}
	}
}
