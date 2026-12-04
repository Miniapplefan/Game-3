using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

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

		[Header("Visual Materials")]
		[SerializeField, Tooltip("Optional material for the generated floor. When unassigned, the wall material is reused before falling back to neutral gray.")]
		private Material floorGrayboxMaterial;

		[FormerlySerializedAs("grayboxMaterial")]
		[SerializeField, Tooltip("Optional material for all generated wall groups. A neutral Standard material is used when unassigned.")]
		private Material wallGrayboxMaterial;

		[SerializeField, Tooltip("Optional material for the generated ceiling. When unassigned, the wall material is reused before falling back to neutral gray.")]
		private Material ceilingGrayboxMaterial;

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

		[Header("Wall Smoothing")]
		[SerializeField, Tooltip("Replace selected grid staircases with straight diagonal wall paths.")]
		private bool enableWallSmoothing;

		[SerializeField, Range(0f, 1f), Tooltip("Deterministic probability that an otherwise valid staircase is smoothed.")]
		private float smoothingProbability = 0.35f;

		[SerializeField, Tooltip("Seed used only for deterministic wall-smoothing selection.")]
		private int smoothingSeed = 12345;

		[SerializeField, Min(2), Tooltip("Minimum endpoint distance of a smoothing candidate, measured in cells.")]
		private int minimumStairSpanCells = 4;

		[SerializeField, Min(2), Tooltip("Minimum number of alternating horizontal and vertical legs required for a smoothing candidate. Use 3 for single doglegs; 2 also allows ordinary L-corners.")]
		private int minimumStairLegCount = 4;

		[SerializeField, Min(1), Tooltip("Maximum length of one horizontal or vertical leg inside a staircase candidate, measured in cells.")]
		private int maximumStairLegCells = 2;

		[SerializeField, Min(0f), Tooltip("Maximum perpendicular distance between a source staircase vertex and its replacement segment, measured in cells.")]
		private float maximumSmoothingDeviationCells = 0.75f;

		[SerializeField, Min(0), Tooltip("Number of straight solid wall edges retained beside path endpoints, including doorway shoulders.")]
		private int doorwayKeepoutCells = 1;

		[SerializeField, Range(0f, 45f), Tooltip("Smallest accepted diagonal angle relative to either grid axis.")]
		private float minimumDiagonalAngle = 15f;

		[SerializeField, Min(0f), Tooltip("Minimum centerline clearance from a proposed diagonal to unrelated walls, measured in cells.")]
		private float minimumWallClearanceCells = 1f;

		[SerializeField, Tooltip("Draw original wall edges in gray and accepted diagonal spans in cyan.")]
		private bool showWallSmoothingGizmos;

		public float WallHeight { get => wallHeight; set => wallHeight = value; }
		public float WallThickness { get => wallThickness; set => wallThickness = value; }
		public float DoorwayHeight { get => doorwayHeight; set => doorwayHeight = value; }
		public float FloorElevation { get => floorElevation; set => floorElevation = value; }
		public float CeilingElevation => floorElevation + wallHeight;
		public bool GenerateCeiling { get => generateCeiling; set => generateCeiling = value; }
		public bool CeilingVisible { get => ceilingVisible; set => ceilingVisible = value; }
		public bool GenerateColliders { get => generateColliders; set => generateColliders = value; }
		public bool GeometryVisible { get => geometryVisible; set => geometryVisible = value; }
		public Material FloorGrayboxMaterial { get => floorGrayboxMaterial != null ? floorGrayboxMaterial : wallGrayboxMaterial; set => floorGrayboxMaterial = value; }
		public Material WallGrayboxMaterial { get => wallGrayboxMaterial; set => wallGrayboxMaterial = value; }
		public Material CeilingGrayboxMaterial { get => ceilingGrayboxMaterial != null ? ceilingGrayboxMaterial : wallGrayboxMaterial; set => ceilingGrayboxMaterial = value; }
		public Material GrayboxMaterial
		{
			get => wallGrayboxMaterial;
			set
			{
				floorGrayboxMaterial = value;
				wallGrayboxMaterial = value;
				ceilingGrayboxMaterial = value;
			}
		}
		public PhysicMaterial FloorPhysicsMaterial { get => floorPhysicsMaterial; set => floorPhysicsMaterial = value; }
		public PhysicMaterial WallPhysicsMaterial { get => wallPhysicsMaterial; set => wallPhysicsMaterial = value; }
		public PhysicMaterial CeilingPhysicsMaterial { get => ceilingPhysicsMaterial; set => ceilingPhysicsMaterial = value; }
		public int FloorLayer { get => floorLayer; set => floorLayer = value; }
		public int WallLayer { get => wallLayer; set => wallLayer = value; }
		public int CeilingLayer { get => ceilingLayer; set => ceilingLayer = value; }
		public bool ShowWallOwnershipGizmos { get => showWallOwnershipGizmos; set => showWallOwnershipGizmos = value; }
		public bool EnableWallSmoothing { get => enableWallSmoothing; set => enableWallSmoothing = value; }
		public float SmoothingProbability { get => smoothingProbability; set => smoothingProbability = value; }
		public int SmoothingSeed { get => smoothingSeed; set => smoothingSeed = value; }
		public int MinimumStairSpanCells { get => minimumStairSpanCells; set => minimumStairSpanCells = value; }
		public int MinimumStairLegCount { get => minimumStairLegCount; set => minimumStairLegCount = value; }
		public int MaximumStairLegCells { get => maximumStairLegCells; set => maximumStairLegCells = value; }
		public float MaximumSmoothingDeviationCells { get => maximumSmoothingDeviationCells; set => maximumSmoothingDeviationCells = value; }
		public int DoorwayKeepoutCells { get => doorwayKeepoutCells; set => doorwayKeepoutCells = value; }
		public float MinimumDiagonalAngle { get => minimumDiagonalAngle; set => minimumDiagonalAngle = value; }
		public float MinimumWallClearanceCells { get => minimumWallClearanceCells; set => minimumWallClearanceCells = value; }
		public bool ShowWallSmoothingGizmos { get => showWallSmoothingGizmos; set => showWallSmoothingGizmos = value; }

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
			if (!IsFinite(smoothingProbability) || smoothingProbability < 0f || smoothingProbability > 1f)
				throw new ArgumentOutOfRangeException(nameof(SmoothingProbability), smoothingProbability, "Smoothing probability must be between zero and one.");
			if (minimumStairSpanCells < 2)
				throw new ArgumentOutOfRangeException(nameof(MinimumStairSpanCells), minimumStairSpanCells, "Minimum staircase span must be at least two cells.");
			if (minimumStairLegCount < 2)
				throw new ArgumentOutOfRangeException(nameof(MinimumStairLegCount), minimumStairLegCount, "Minimum staircase leg count must be at least two.");
			if (maximumStairLegCells < 1)
				throw new ArgumentOutOfRangeException(nameof(MaximumStairLegCells), maximumStairLegCells, "Maximum staircase leg length must be at least one cell.");
			if (!IsFinite(maximumSmoothingDeviationCells) || maximumSmoothingDeviationCells < 0f)
				throw new ArgumentOutOfRangeException(nameof(MaximumSmoothingDeviationCells), maximumSmoothingDeviationCells, "Maximum smoothing deviation cannot be negative.");
			if (doorwayKeepoutCells < 0)
				throw new ArgumentOutOfRangeException(nameof(DoorwayKeepoutCells), doorwayKeepoutCells, "Doorway keepout cannot be negative.");
			if (!IsFinite(minimumDiagonalAngle) || minimumDiagonalAngle < 0f || minimumDiagonalAngle > 45f)
				throw new ArgumentOutOfRangeException(nameof(MinimumDiagonalAngle), minimumDiagonalAngle, "Minimum diagonal angle must be between zero and 45 degrees.");
			if (!IsFinite(minimumWallClearanceCells) || minimumWallClearanceCells < 0f)
				throw new ArgumentOutOfRangeException(nameof(MinimumWallClearanceCells), minimumWallClearanceCells, "Minimum wall clearance cannot be negative.");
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
				floorGrayboxMaterial = floorGrayboxMaterial,
				wallGrayboxMaterial = wallGrayboxMaterial,
				ceilingGrayboxMaterial = ceilingGrayboxMaterial,
				floorPhysicsMaterial = floorPhysicsMaterial,
				wallPhysicsMaterial = wallPhysicsMaterial,
				ceilingPhysicsMaterial = ceilingPhysicsMaterial,
				floorLayer = floorLayer,
				wallLayer = wallLayer,
				ceilingLayer = ceilingLayer,
				showWallOwnershipGizmos = showWallOwnershipGizmos,
				enableWallSmoothing = enableWallSmoothing,
				smoothingProbability = smoothingProbability,
				smoothingSeed = smoothingSeed,
				minimumStairSpanCells = minimumStairSpanCells,
				minimumStairLegCount = minimumStairLegCount,
				maximumStairLegCells = maximumStairLegCells,
				maximumSmoothingDeviationCells = maximumSmoothingDeviationCells,
				doorwayKeepoutCells = doorwayKeepoutCells,
				minimumDiagonalAngle = minimumDiagonalAngle,
				minimumWallClearanceCells = minimumWallClearanceCells,
				showWallSmoothingGizmos = showWallSmoothingGizmos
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
