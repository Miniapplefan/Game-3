using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	public static class ClusterFrontierFinder
	{
		public static IReadOnlyList<Vector2Int> Find(FloorGrid grid, FloorCluster cluster)
		{
			if (grid == null)
			{
				throw new ArgumentNullException(nameof(grid));
			}

			if (cluster == null)
			{
				throw new ArgumentNullException(nameof(cluster));
			}

			List<Vector2Int> frontier = new List<Vector2Int>();
			for (int i = 0; i < cluster.OwnedCells.Count; i++)
			{
				Vector2Int ownedCell = cluster.OwnedCells[i];
				foreach (Vector2Int neighbor in grid.GetNeighbors(ownedCell))
				{
					if (grid.GetCell(neighbor).Type == CellType.Unclaimed)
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
			return frontier.AsReadOnly();
		}
	}
}
