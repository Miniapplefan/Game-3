using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	/// <summary>
	/// Immutable data for one grid location. Ownership changes are performed through FloorGrid.
	/// </summary>
	public readonly struct GridCell
	{
		public Vector2Int Coordinate { get; }
		public CellType Type { get; }
		public int ClusterId { get; }
		public int RoomId { get; }

		internal GridCell(Vector2Int coordinate, CellType type, int clusterId, int roomId)
		{
			Coordinate = coordinate;
			Type = type;
			ClusterId = clusterId;
			RoomId = roomId;
		}
	}
}
