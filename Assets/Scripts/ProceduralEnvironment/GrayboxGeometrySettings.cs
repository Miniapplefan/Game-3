using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	[Serializable]
	public sealed class GrayboxGeometrySettings
	{
		[SerializeField, Tooltip("Full wall height measured upward from the configured floor elevation.")]
		private float wallHeight = 2.6f;

		[SerializeField, Tooltip("Physical wall thickness centered on each canonical grid edge.")]
		private float wallThickness = 0.12f;

		[SerializeField, Tooltip("Clear vertical height of each open doorway.")]
		private float doorwayHeight = 2.1f;

		[SerializeField, Tooltip("Vertical offset of the floor relative to the procedural origin.")]
		private float floorElevation;

		[SerializeField, Tooltip("Create the single building-wide ceiling plane.")]
		private bool generateCeiling = true;

		[SerializeField, Tooltip("Show the ceiling renderer. Ceiling collision remains independent of visibility.")]
		private bool ceilingVisible = true;

		[SerializeField, Tooltip("Create static mesh colliders for the floor, ceiling, and wall groups.")]
		private bool generateColliders = true;

		[SerializeField, Tooltip("Show generated floor, ceiling, and wall renderers without disabling their colliders.")]
		private bool geometryVisible = true;

		[SerializeField, Tooltip("Optional shared material. A neutral Standard material is generated when this is unassigned.")]
		private Material grayboxMaterial;

		[Header("Physics Materials")]
		[SerializeField, Tooltip("Optional physics material applied to the generated floor collider.")]
		private PhysicMaterial floorPhysicsMaterial;

		[SerializeField, Tooltip("Optional physics material applied to every generated wall collider.")]
		private PhysicMaterial wallPhysicsMaterial;

		[SerializeField, Tooltip("Optional physics material applied to the generated ceiling collider.")]
		private PhysicMaterial ceilingPhysicsMaterial;

		[Header("Generated Layers")]
		[SerializeField, SingleLayer, Tooltip("Layer assigned to the generated floor object.")]
		private int floorLayer;

		[SerializeField, SingleLayer, Tooltip("Layer assigned to the generated wall hierarchy and wall objects.")]
		private int wallLayer;

		[SerializeField, SingleLayer, Tooltip("Layer assigned to the generated ceiling object.")]
		private int ceilingLayer;

		[SerializeField, Tooltip("Draw stable room-colored wire bounds for merged wall ownership groups.")]
		private bool showWallOwnershipGizmos;

		public float WallHeight { get => wallHeight; set => wallHeight = value; }
		public float WallThickness { get => wallThickness; set => wallThickness = value; }
		public float DoorwayHeight { get => doorwayHeight; set => doorwayHeight = value; }
		public float FloorElevation { get => floorElevation; set => floorElevation = value; }
		public float CeilingElevation => floorElevation + wallHeight;
		public bool GenerateCeiling { get => generateCeiling; set => generateCeiling = value; }
		public bool CeilingVisible { get => ceilingVisible; set => ceilingVisible = value; }
		public bool GenerateColliders { get => generateColliders; set => generateColliders = value; }
		public bool GeometryVisible { get => geometryVisible; set => geometryVisible = value; }
		public Material GrayboxMaterial { get => grayboxMaterial; set => grayboxMaterial = value; }
		public PhysicMaterial FloorPhysicsMaterial { get => floorPhysicsMaterial; set => floorPhysicsMaterial = value; }
		public PhysicMaterial WallPhysicsMaterial { get => wallPhysicsMaterial; set => wallPhysicsMaterial = value; }
		public PhysicMaterial CeilingPhysicsMaterial { get => ceilingPhysicsMaterial; set => ceilingPhysicsMaterial = value; }
		public int FloorLayer { get => floorLayer; set => floorLayer = value; }
		public int WallLayer { get => wallLayer; set => wallLayer = value; }
		public int CeilingLayer { get => ceilingLayer; set => ceilingLayer = value; }
		public bool ShowWallOwnershipGizmos { get => showWallOwnershipGizmos; set => showWallOwnershipGizmos = value; }

		public void Validate(float cellSize)
		{
			if (!IsFinite(cellSize) || cellSize <= 0f)
				throw new ArgumentOutOfRangeException(nameof(cellSize), cellSize, "Cell size must be finite and greater than zero.");
			if (!IsFinite(wallHeight) || wallHeight <= 0f)
				throw new ArgumentOutOfRangeException(nameof(WallHeight), wallHeight, "Wall height must be finite and greater than zero.");
			if (!IsFinite(wallThickness) || wallThickness <= 0f)
				throw new ArgumentOutOfRangeException(nameof(WallThickness), wallThickness, "Wall thickness must be finite and greater than zero.");
			if (!IsFinite(doorwayHeight) || doorwayHeight <= 0f)
				throw new ArgumentOutOfRangeException(nameof(DoorwayHeight), doorwayHeight, "Doorway height must be finite and greater than zero.");
			if (doorwayHeight >= wallHeight)
				throw new ArgumentException("Doorway height must be lower than wall height.");
			if (!IsFinite(floorElevation))
				throw new ArgumentOutOfRangeException(nameof(FloorElevation), floorElevation, "Floor elevation must be finite.");
			ValidateLayer(floorLayer, nameof(FloorLayer));
			ValidateLayer(wallLayer, nameof(WallLayer));
			ValidateLayer(ceilingLayer, nameof(CeilingLayer));
		}

		internal GrayboxGeometrySettings Snapshot()
		{
			return new GrayboxGeometrySettings
			{
				wallHeight = wallHeight,
				wallThickness = wallThickness,
				doorwayHeight = doorwayHeight,
				floorElevation = floorElevation,
				generateCeiling = generateCeiling,
				ceilingVisible = ceilingVisible,
				generateColliders = generateColliders,
				geometryVisible = geometryVisible,
				grayboxMaterial = grayboxMaterial,
				floorPhysicsMaterial = floorPhysicsMaterial,
				wallPhysicsMaterial = wallPhysicsMaterial,
				ceilingPhysicsMaterial = ceilingPhysicsMaterial,
				floorLayer = floorLayer,
				wallLayer = wallLayer,
				ceilingLayer = ceilingLayer,
				showWallOwnershipGizmos = showWallOwnershipGizmos
			};
		}

		internal void AddWarnings(float cellSize, ICollection<string> warnings)
		{
			if (wallThickness >= cellSize)
				warnings.Add($"Wall thickness {wallThickness:0.###} is at least one full cell ({cellSize:0.###}) and may substantially narrow walkable space.");
		}

		private static bool IsFinite(float value)
		{
			return !float.IsNaN(value) && !float.IsInfinity(value);
		}

		private static void ValidateLayer(int layer, string propertyName)
		{
			if (layer < 0 || layer > 31)
				throw new ArgumentOutOfRangeException(propertyName, layer, "Generated geometry layers must be between 0 and 31.");
		}
	}
}
