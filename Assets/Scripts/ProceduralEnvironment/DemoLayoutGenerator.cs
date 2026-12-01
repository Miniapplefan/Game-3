using System;
using UnityEngine;
using Random = System.Random;

namespace Game3.ProceduralEnvironment
{
	/// <summary>
	/// Creates disposable sample content for inspecting the grid. This is not part
	/// of the production procedural generation pipeline.
	/// </summary>
	public static class DemoLayoutGenerator
	{
		private readonly struct GridRectangle
		{
			public int MinX { get; }
			public int MinY { get; }
			public int MaxXExclusive { get; }
			public int MaxYExclusive { get; }

			public int Width => MaxXExclusive - MinX;
			public int Height => MaxYExclusive - MinY;
			public bool HasArea => Width > 0 && Height > 0;

			public GridRectangle(int minX, int minY, int maxXExclusive, int maxYExclusive)
			{
				MinX = minX;
				MinY = minY;
				MaxXExclusive = maxXExclusive;
				MaxYExclusive = maxYExclusive;
			}
		}

		public static void Populate(FloorGrid grid, int seed)
		{
			if (grid == null)
			{
				throw new ArgumentNullException(nameof(grid));
			}

			grid.Clear();
			Random random = new Random(seed);

			int verticalCorridorWidth = grid.Width >= 12 ? Math.Max(1, grid.Width / 16) : 1;
			int horizontalCorridorWidth = grid.Height >= 12 ? Math.Max(1, grid.Height / 16) : 1;
			int verticalCorridorStart = Math.Max(0, (grid.Width - verticalCorridorWidth) / 2);
			int horizontalCorridorStart = Math.Max(0, (grid.Height - horizontalCorridorWidth) / 2);

			int leftEnd = verticalCorridorStart;
			int rightStart = verticalCorridorStart + verticalCorridorWidth;
			int bottomEnd = horizontalCorridorStart;
			int topStart = horizontalCorridorStart + horizontalCorridorWidth;

			GridRectangle[] zones =
			{
				new GridRectangle(0, 0, leftEnd, bottomEnd),
				new GridRectangle(rightStart, 0, grid.Width, bottomEnd),
				new GridRectangle(0, topStart, leftEnd, grid.Height),
				new GridRectangle(rightStart, topStart, grid.Width, grid.Height)
			};

			int nextRoomId = 0;
			for (int clusterId = 0; clusterId < zones.Length; clusterId++)
			{
				StampZone(grid, zones[clusterId], clusterId, ref nextRoomId, random);
			}

			StampCorridor(
				grid,
				new GridRectangle(
					verticalCorridorStart,
					0,
					verticalCorridorStart + verticalCorridorWidth,
					grid.Height));

			StampCorridor(
				grid,
				new GridRectangle(
					0,
					horizontalCorridorStart,
					grid.Width,
					horizontalCorridorStart + horizontalCorridorWidth));
		}

		private static void StampZone(
			FloorGrid grid,
			GridRectangle zone,
			int clusterId,
			ref int nextRoomId,
			Random random)
		{
			if (!zone.HasArea)
			{
				return;
			}

			int maximumHorizontalInset = Math.Min(2, Math.Max(0, (zone.Width - 2) / 3));
			int maximumVerticalInset = Math.Min(2, Math.Max(0, (zone.Height - 2) / 3));

			int insetLeft = NextInclusive(random, 0, maximumHorizontalInset);
			int insetRight = NextInclusive(random, 0, maximumHorizontalInset);
			int insetBottom = NextInclusive(random, 0, maximumVerticalInset);
			int insetTop = NextInclusive(random, 0, maximumVerticalInset);

			GridRectangle cluster = new GridRectangle(
				zone.MinX + insetLeft,
				zone.MinY + insetBottom,
				zone.MaxXExclusive - insetRight,
				zone.MaxYExclusive - insetTop);

			if (!cluster.HasArea)
			{
				cluster = zone;
			}

			StampRectangle(grid, cluster, CellType.Cluster, clusterId, -1);
			StampRoomAndVoid(grid, cluster, clusterId, ref nextRoomId, random);
		}

		private static void StampRoomAndVoid(
			FloorGrid grid,
			GridRectangle cluster,
			int clusterId,
			ref int nextRoomId,
			Random random)
		{
			if (cluster.Width < 3 || cluster.Height < 3)
			{
				return;
			}

			int interiorMinX = cluster.MinX + 1;
			int interiorMinY = cluster.MinY + 1;
			int interiorMaxX = cluster.MaxXExclusive - 1;
			int interiorMaxY = cluster.MaxYExclusive - 1;

			int availableWidth = interiorMaxX - interiorMinX;
			int availableHeight = interiorMaxY - interiorMinY;
			int roomWidth = Math.Max(1, availableWidth / 2);
			int roomHeight = Math.Max(1, availableHeight / 2);
			int roomOffsetX = NextInclusive(random, 0, Math.Max(0, availableWidth - roomWidth));
			int roomOffsetY = NextInclusive(random, 0, Math.Max(0, availableHeight - roomHeight));

			GridRectangle room = new GridRectangle(
				interiorMinX + roomOffsetX,
				interiorMinY + roomOffsetY,
				interiorMinX + roomOffsetX + roomWidth,
				interiorMinY + roomOffsetY + roomHeight);

			StampRectangle(grid, room, CellType.Room, clusterId, nextRoomId);
			nextRoomId++;

			if (cluster.Width < 4 || cluster.Height < 4)
			{
				return;
			}

			// A void remains owned by its cluster but never by a room. It may replace
			// one sample room cell when the randomized room reaches this corner.
			Vector2Int voidCoordinate = new Vector2Int(interiorMaxX - 1, interiorMaxY - 1);
			grid.SetCell(voidCoordinate, CellType.Void, clusterId, -1);
		}

		private static void StampCorridor(FloorGrid grid, GridRectangle rectangle)
		{
			for (int y = rectangle.MinY; y < rectangle.MaxYExclusive; y++)
			{
				for (int x = rectangle.MinX; x < rectangle.MaxXExclusive; x++)
				{
					Vector2Int coordinate = new Vector2Int(x, y);
					if (grid.IsInBounds(coordinate) && grid.GetCell(coordinate).Type == CellType.Unclaimed)
					{
						grid.SetCell(coordinate, CellType.Corridor);
					}
				}
			}
		}

		private static void StampRectangle(
			FloorGrid grid,
			GridRectangle rectangle,
			CellType type,
			int clusterId,
			int roomId)
		{
			for (int y = rectangle.MinY; y < rectangle.MaxYExclusive; y++)
			{
				for (int x = rectangle.MinX; x < rectangle.MaxXExclusive; x++)
				{
					Vector2Int coordinate = new Vector2Int(x, y);
					if (grid.IsInBounds(coordinate))
					{
						grid.SetCell(coordinate, type, clusterId, roomId);
					}
				}
			}
		}

		private static int NextInclusive(Random random, int minimum, int maximum)
		{
			return minimum == maximum ? minimum : random.Next(minimum, maximum + 1);
		}
	}
}
