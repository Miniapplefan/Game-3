using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	/// <summary>
	/// Rectangular square grid stored in row-major order: index = x + y * width.
	/// Grid Y maps to world Z; world Y remains the vertical axis.
	/// </summary>
	public sealed class FloorGrid : IEnumerable<GridCell>
	{
		private const int UnassignedId = -1;

		private readonly GridCell[] cells;

		public int Width { get; }
		public int Height { get; }
		public float CellSize { get; }
		public int Count => cells.Length;

		public FloorGrid(int width, int height, float cellSize)
		{
			ValidateDimensions(width, height, cellSize);

			long requestedCellCount = (long)width * height;
			if (requestedCellCount > int.MaxValue)
			{
				throw new ArgumentOutOfRangeException(
					nameof(width),
					"The requested grid contains more cells than a single array can hold.");
			}

			Width = width;
			Height = height;
			CellSize = cellSize;
			cells = new GridCell[(int)requestedCellCount];

			Clear();
		}

		public bool IsInBounds(Vector2Int coordinate)
		{
			return coordinate.x >= 0 && coordinate.x < Width &&
			       coordinate.y >= 0 && coordinate.y < Height;
		}

		public GridCell GetCell(Vector2Int coordinate)
		{
			EnsureInBounds(coordinate);
			return cells[ToIndex(coordinate)];
		}

		/// <summary>
		/// Replaces a cell while enforcing the ownership rules for its classification.
		/// </summary>
		public void SetCell(
			Vector2Int coordinate,
			CellType type,
			int clusterId = UnassignedId,
			int roomId = UnassignedId)
		{
			EnsureInBounds(coordinate);
			ValidateOwnership(type, clusterId, roomId);

			cells[ToIndex(coordinate)] = new GridCell(coordinate, type, clusterId, roomId);
		}

		/// <summary>
		/// Returns valid neighbors in deterministic north, east, south, west order.
		/// </summary>
		public IEnumerable<Vector2Int> GetNeighbors(Vector2Int coordinate)
		{
			EnsureInBounds(coordinate);

			Vector2Int north = new Vector2Int(coordinate.x, coordinate.y + 1);
			if (IsInBounds(north))
			{
				yield return north;
			}

			Vector2Int east = new Vector2Int(coordinate.x + 1, coordinate.y);
			if (IsInBounds(east))
			{
				yield return east;
			}

			Vector2Int south = new Vector2Int(coordinate.x, coordinate.y - 1);
			if (IsInBounds(south))
			{
				yield return south;
			}

			Vector2Int west = new Vector2Int(coordinate.x - 1, coordinate.y);
			if (IsInBounds(west))
			{
				yield return west;
			}
		}

		public void Clear()
		{
			for (int y = 0; y < Height; y++)
			{
				for (int x = 0; x < Width; x++)
				{
					Vector2Int coordinate = new Vector2Int(x, y);
					cells[ToIndex(coordinate)] = new GridCell(
						coordinate,
						CellType.Unclaimed,
						UnassignedId,
						UnassignedId);
				}
			}
		}

		/// <summary>
		/// Converts a grid coordinate to its world-space center. The origin is the
		/// southwest corner of the grid, before the half-cell center offset.
		/// </summary>
		public Vector3 GridToWorldCenter(Vector2Int coordinate, Vector3 worldOrigin)
		{
			EnsureInBounds(coordinate);

			return worldOrigin + new Vector3(
				(coordinate.x + 0.5f) * CellSize,
				0f,
				(coordinate.y + 0.5f) * CellSize);
		}

		/// <summary>
		/// Converts world XZ position to a grid coordinate. The returned coordinate
		/// may be outside the grid; use IsInBounds when accepting arbitrary positions.
		/// </summary>
		public Vector2Int WorldToGrid(Vector3 worldPosition, Vector3 worldOrigin)
		{
			Vector3 relative = worldPosition - worldOrigin;
			return new Vector2Int(
				Mathf.FloorToInt(relative.x / CellSize),
				Mathf.FloorToInt(relative.z / CellSize));
		}

		public IEnumerator<GridCell> GetEnumerator()
		{
			for (int i = 0; i < cells.Length; i++)
			{
				yield return cells[i];
			}
		}

		IEnumerator IEnumerable.GetEnumerator()
		{
			return GetEnumerator();
		}

		private int ToIndex(Vector2Int coordinate)
		{
			return coordinate.x + coordinate.y * Width;
		}

		private void EnsureInBounds(Vector2Int coordinate)
		{
			if (!IsInBounds(coordinate))
			{
				throw new ArgumentOutOfRangeException(
					nameof(coordinate),
					coordinate,
					$"Coordinate {coordinate} is outside the {Width}x{Height} grid.");
			}
		}

		private static void ValidateDimensions(int width, int height, float cellSize)
		{
			if (width <= 0)
			{
				throw new ArgumentOutOfRangeException(nameof(width), width, "Grid width must be greater than zero.");
			}

			if (height <= 0)
			{
				throw new ArgumentOutOfRangeException(nameof(height), height, "Grid height must be greater than zero.");
			}

			if (cellSize <= 0f || float.IsNaN(cellSize) || float.IsInfinity(cellSize))
			{
				throw new ArgumentOutOfRangeException(
					nameof(cellSize),
					cellSize,
					"Cell size must be a finite value greater than zero.");
			}
		}

		private static void ValidateOwnership(CellType type, int clusterId, int roomId)
		{
			switch (type)
			{
				case CellType.Unclaimed:
				case CellType.Corridor:
					if (clusterId != UnassignedId || roomId != UnassignedId)
					{
						throw new ArgumentException($"{type} cells cannot have cluster or room ownership.");
					}

					break;

				case CellType.Cluster:
				case CellType.Void:
					if (clusterId < 0 || roomId != UnassignedId)
					{
						throw new ArgumentException(
							$"{type} cells require a nonnegative cluster ID and an unassigned room ID.");
					}

					break;

				case CellType.Room:
					if (clusterId < 0 || roomId < 0)
					{
						throw new ArgumentException("Room cells require nonnegative cluster and room IDs.");
					}

					break;

				default:
					throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown cell classification.");
			}
		}
	}
}
