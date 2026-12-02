using System;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	[Serializable]
	public sealed class FloorGenerationConfig
	{
		[Header("Grid")]
		[SerializeField, Tooltip("Grid width measured in cells.")]
		private int gridWidth = 64;

		[SerializeField, Tooltip("Grid height measured in cells.")]
		private int gridHeight = 64;

		[SerializeField, Tooltip("Length of one square grid cell in Unity world units.")]
		private float cellSize = 0.3048f;

		[SerializeField, Tooltip("Seed used by the local deterministic random-number generator.")]
		private int randomSeed = 12345;

		[Header("Cluster Seed Placement")]
		[SerializeField, Tooltip("Number of cluster seeds requested for the floor.")]
		private int targetClusterCount = 12;

		[SerializeField, Tooltip("Minimum Euclidean distance between seed-cell centers, measured in cells.")]
		private int minimumSeedSeparation = 8;

		[SerializeField, Tooltip("Attempt to anchor seeds at all four exact grid corners when at least four clusters are requested.")]
		private bool enableCornerSeeding = true;

		[Header("Cluster Growth Properties")]
		[SerializeField, Tooltip("Minimum desired eventual cluster area, measured in cells.")]
		private int minimumTargetClusterArea = 120;

		[SerializeField, Tooltip("Maximum desired eventual cluster area, measured in cells.")]
		private int maximumTargetClusterArea = 350;

		[SerializeField, Tooltip("Minimum relative frequency with which a cluster will eventually receive growth opportunities.")]
		private float minimumGrowthPriority = 0.5f;

		[SerializeField, Tooltip("Maximum relative frequency with which a cluster will eventually receive growth opportunities.")]
		private float maximumGrowthPriority = 2f;

		[SerializeField, Range(0f, 1f), Tooltip("Minimum influence of a cluster's preferred growth direction.")]
		private float minimumDirectionalStrength = 0f;

		[SerializeField, Range(0f, 1f), Tooltip("Maximum influence of a cluster's preferred growth direction.")]
		private float maximumDirectionalStrength = 1f;

		[SerializeField, Range(0f, 1f), Tooltip("Minimum preference for compact rather than irregular growth.")]
		private float minimumCompactnessPreference = 0f;

		[SerializeField, Range(0f, 1f), Tooltip("Maximum preference for compact rather than irregular growth.")]
		private float maximumCompactnessPreference = 1f;

		[Header("Corridor Generation")]
		[SerializeField, Tooltip("Number of independent corridors to attempt generating.")]
		private int corridorCount = 6;

		[SerializeField, Tooltip("Maximum number of grid-edge steps in a corridor centerline.")]
		private int maximumCorridorLength = 30;

		[SerializeField, Tooltip("Minimum nominal corridor width in cells.")]
		private int minimumCorridorWidth = 3;

		[SerializeField, Tooltip("Maximum nominal corridor width in cells.")]
		private int maximumCorridorWidth = 5;

		[SerializeField, Tooltip("Minimum forward progress before attempting a lateral adjustment.")]
		private int minimumCorridorForwardInterval = 4;

		[SerializeField, Tooltip("Maximum forward progress before attempting a lateral adjustment.")]
		private int maximumCorridorForwardInterval = 8;

		[SerializeField, Tooltip("Number of lateral cells inserted during one adjustment.")]
		private int corridorLateralStepSize = 1;

		[SerializeField, Tooltip("Maximum centerline offset from the corridor's original forward axis.")]
		private int maximumCorridorLateralDisplacement = 4;

		[SerializeField, Range(0f, 1f), Tooltip("Chance for a lateral-drift phase to last twice as long.")]
		private float extendedCorridorDriftProbability = 0.2f;

		[SerializeField, Min(2), Tooltip("Multiplier applied to minimum corridor width when reserving parallel clearance.")]
		private int corridorParallelClearanceMultiplier = 2;

		[Header("Competitive Cluster Growth")]
		[SerializeField, Tooltip("Minimum width of one rectangular cluster expansion patch.")]
		private int minimumGrowthPatchWidth = 2;

		[SerializeField, Tooltip("Maximum width of one rectangular cluster expansion patch.")]
		private int maximumGrowthPatchWidth = 4;

		[SerializeField, Tooltip("Minimum outward depth of one rectangular cluster expansion patch.")]
		private int minimumGrowthPatchDepth = 2;

		[SerializeField, Tooltip("Maximum outward depth of one rectangular cluster expansion patch.")]
		private int maximumGrowthPatchDepth = 4;

		[SerializeField, Range(0f, 1f), Tooltip("Shared preference for expansion toward the exterior boundary.")]
		private float boundaryAttractionStrength = 0.3f;

		[SerializeField, Tooltip("Maximum scheduled cluster growth opportunities before graceful termination.")]
		private int maximumGrowthIterations = 20000;

		[Header("Room Planning")]
		[SerializeField, Tooltip("Normal minimum target area for one planned room, measured in cells.")]
		private int minimumRoomArea = 40;

		[SerializeField, Tooltip("Reference room area used to determine how many rooms a cluster should contain.")]
		private int referenceRoomArea = 100;

		[SerializeField, Tooltip("Normal maximum target area for one planned room, measured in cells.")]
		private int maximumRoomArea = 220;

		[SerializeField, Tooltip("Minimum per-cluster multiplier applied to the reference room area.")]
		private float minimumClusterRoomSizeMultiplier = 0.75f;

		[SerializeField, Tooltip("Maximum per-cluster multiplier applied to the reference room area.")]
		private float maximumClusterRoomSizeMultiplier = 1.25f;

		[SerializeField, Range(0f, 1f), Tooltip("Controls variation among room target areas within a cluster.")]
		private float roomAreaVariationStrength = 0.35f;

		[Header("Competitive Room Growth")]
		[SerializeField, Tooltip("Minimum width of one rectangular room expansion patch.")]
		private int minimumRoomGrowthPatchWidth = 2;

		[SerializeField, Tooltip("Maximum width of one rectangular room expansion patch.")]
		private int maximumRoomGrowthPatchWidth = 4;

		[SerializeField, Tooltip("Minimum outward depth of one rectangular room expansion patch.")]
		private int minimumRoomGrowthPatchDepth = 2;

		[SerializeField, Tooltip("Maximum outward depth of one rectangular room expansion patch.")]
		private int maximumRoomGrowthPatchDepth = 4;

		[SerializeField, Tooltip("Maximum scheduled ordinary room-growth opportunities before coverage cleanup begins.")]
		private int maximumRoomGrowthIterations = 20000;

		[Header("Doorway Generation")]
		[SerializeField, Tooltip("Seed used only for deterministic doorway analysis and placement.")]
		private int doorwayRandomSeed = 12345;

		[SerializeField, Tooltip("Preferred doorway opening width in grid edges.")]
		private int preferredDoorwayWidth = 3;

		[SerializeField, Tooltip("Smallest permitted doorway opening width in grid edges.")]
		private int minimumDoorwayWidth = 2;

		[SerializeField, Tooltip("Required unopened boundary edges between a doorway and either end of its segment.")]
		private int minimumDoorwayCornerClearance = 1;

		[SerializeField, Tooltip("Required unopened collinear boundary edges between separate doorways.")]
		private int minimumDoorwaySpacing = 2;

		[SerializeField, Tooltip("Preferred number of entrances for rooms when geometry and connectivity allow it.")]
		private int targetEntrancesPerRoom = 2;

		[SerializeField, Tooltip("Hard minimum number of physical doorway openings required for every room.")]
		private int minimumEntrancesPerRoom = 2;

		[SerializeField, Tooltip("Hard maximum number of physical entrances permitted for one room.")]
		private int maximumEntrancesPerRoom = 4;

		[SerializeField, Range(0f, 1f), Tooltip("Fraction of remaining connection opportunities budgeted after connectivity, minimum-entrance, and corridor-frontage passes.")]
		private float additionalDoorwayConnectionProbability = 0.25f;

		[SerializeField, Range(0f, 1f), Tooltip("Strength of the preference for corridor doors on rooms with substantial usable corridor frontage.")]
		private float corridorFrontageInfluence = 1f;

		[SerializeField, Tooltip("Soft upper target for corridor-facing doorways on one room.")]
		private int maximumPreferredCorridorDoorsPerRoom = 3;

		public int GridWidth
		{
			get => gridWidth;
			set => gridWidth = value;
		}

		public int GridHeight
		{
			get => gridHeight;
			set => gridHeight = value;
		}

		public float CellSize
		{
			get => cellSize;
			set => cellSize = value;
		}

		public int RandomSeed
		{
			get => randomSeed;
			set => randomSeed = value;
		}

		public int TargetClusterCount
		{
			get => targetClusterCount;
			set => targetClusterCount = value;
		}

		public int MinimumSeedSeparation
		{
			get => minimumSeedSeparation;
			set => minimumSeedSeparation = value;
		}

		public bool EnableCornerSeeding
		{
			get => enableCornerSeeding;
			set => enableCornerSeeding = value;
		}

		public int MinimumTargetClusterArea
		{
			get => minimumTargetClusterArea;
			set => minimumTargetClusterArea = value;
		}

		public int MaximumTargetClusterArea
		{
			get => maximumTargetClusterArea;
			set => maximumTargetClusterArea = value;
		}

		public float MinimumGrowthPriority
		{
			get => minimumGrowthPriority;
			set => minimumGrowthPriority = value;
		}

		public float MaximumGrowthPriority
		{
			get => maximumGrowthPriority;
			set => maximumGrowthPriority = value;
		}

		public float MinimumDirectionalStrength
		{
			get => minimumDirectionalStrength;
			set => minimumDirectionalStrength = value;
		}

		public float MaximumDirectionalStrength
		{
			get => maximumDirectionalStrength;
			set => maximumDirectionalStrength = value;
		}

		public float MinimumCompactnessPreference
		{
			get => minimumCompactnessPreference;
			set => minimumCompactnessPreference = value;
		}

		public float MaximumCompactnessPreference
		{
			get => maximumCompactnessPreference;
			set => maximumCompactnessPreference = value;
		}

		public int CorridorCount
		{
			get => corridorCount;
			set => corridorCount = value;
		}

		public int MaximumCorridorLength
		{
			get => maximumCorridorLength;
			set => maximumCorridorLength = value;
		}

		public int MinimumCorridorWidth
		{
			get => minimumCorridorWidth;
			set => minimumCorridorWidth = value;
		}

		public int MaximumCorridorWidth
		{
			get => maximumCorridorWidth;
			set => maximumCorridorWidth = value;
		}

		public int MinimumCorridorForwardInterval
		{
			get => minimumCorridorForwardInterval;
			set => minimumCorridorForwardInterval = value;
		}

		public int MaximumCorridorForwardInterval
		{
			get => maximumCorridorForwardInterval;
			set => maximumCorridorForwardInterval = value;
		}

		public int CorridorLateralStepSize
		{
			get => corridorLateralStepSize;
			set => corridorLateralStepSize = value;
		}

		public int MaximumCorridorLateralDisplacement
		{
			get => maximumCorridorLateralDisplacement;
			set => maximumCorridorLateralDisplacement = value;
		}

		public float ExtendedCorridorDriftProbability
		{
			get => extendedCorridorDriftProbability;
			set => extendedCorridorDriftProbability = value;
		}

		public int CorridorParallelClearanceMultiplier
		{
			get => corridorParallelClearanceMultiplier;
			set => corridorParallelClearanceMultiplier = value;
		}

		public int CorridorParallelClearanceCells
		{
			get
			{
				long clearance = (long)minimumCorridorWidth * corridorParallelClearanceMultiplier;
				if (clearance < 0 || clearance > int.MaxValue)
				{
					throw new InvalidOperationException("Calculated corridor parallel clearance exceeds the supported range.");
				}

				return (int)clearance;
			}
		}

		public int MinimumGrowthPatchWidth
		{
			get => minimumGrowthPatchWidth;
			set => minimumGrowthPatchWidth = value;
		}

		public int MaximumGrowthPatchWidth
		{
			get => maximumGrowthPatchWidth;
			set => maximumGrowthPatchWidth = value;
		}

		public int MinimumGrowthPatchDepth
		{
			get => minimumGrowthPatchDepth;
			set => minimumGrowthPatchDepth = value;
		}

		public int MaximumGrowthPatchDepth
		{
			get => maximumGrowthPatchDepth;
			set => maximumGrowthPatchDepth = value;
		}

		public float BoundaryAttractionStrength
		{
			get => boundaryAttractionStrength;
			set => boundaryAttractionStrength = value;
		}

		public int MaximumGrowthIterations
		{
			get => maximumGrowthIterations;
			set => maximumGrowthIterations = value;
		}

		public int MinimumRoomArea
		{
			get => minimumRoomArea;
			set => minimumRoomArea = value;
		}

		public int ReferenceRoomArea
		{
			get => referenceRoomArea;
			set => referenceRoomArea = value;
		}

		public int MaximumRoomArea
		{
			get => maximumRoomArea;
			set => maximumRoomArea = value;
		}

		public float MinimumClusterRoomSizeMultiplier
		{
			get => minimumClusterRoomSizeMultiplier;
			set => minimumClusterRoomSizeMultiplier = value;
		}

		public float MaximumClusterRoomSizeMultiplier
		{
			get => maximumClusterRoomSizeMultiplier;
			set => maximumClusterRoomSizeMultiplier = value;
		}

		public float RoomAreaVariationStrength
		{
			get => roomAreaVariationStrength;
			set => roomAreaVariationStrength = value;
		}

		public int MinimumRoomGrowthPatchWidth
		{
			get => minimumRoomGrowthPatchWidth;
			set => minimumRoomGrowthPatchWidth = value;
		}

		public int MaximumRoomGrowthPatchWidth
		{
			get => maximumRoomGrowthPatchWidth;
			set => maximumRoomGrowthPatchWidth = value;
		}

		public int MinimumRoomGrowthPatchDepth
		{
			get => minimumRoomGrowthPatchDepth;
			set => minimumRoomGrowthPatchDepth = value;
		}

		public int MaximumRoomGrowthPatchDepth
		{
			get => maximumRoomGrowthPatchDepth;
			set => maximumRoomGrowthPatchDepth = value;
		}

		public int MaximumRoomGrowthIterations
		{
			get => maximumRoomGrowthIterations;
			set => maximumRoomGrowthIterations = value;
		}

		public int DoorwayRandomSeed
		{
			get => doorwayRandomSeed;
			set => doorwayRandomSeed = value;
		}

		public int PreferredDoorwayWidth
		{
			get => preferredDoorwayWidth;
			set => preferredDoorwayWidth = value;
		}

		public int MinimumDoorwayWidth
		{
			get => minimumDoorwayWidth;
			set => minimumDoorwayWidth = value;
		}

		public int MinimumDoorwayCornerClearance
		{
			get => minimumDoorwayCornerClearance;
			set => minimumDoorwayCornerClearance = value;
		}

		public int MinimumDoorwaySpacing
		{
			get => minimumDoorwaySpacing;
			set => minimumDoorwaySpacing = value;
		}

		public int TargetEntrancesPerRoom
		{
			get => targetEntrancesPerRoom;
			set => targetEntrancesPerRoom = value;
		}

		public int MinimumEntrancesPerRoom
		{
			get => minimumEntrancesPerRoom;
			set => minimumEntrancesPerRoom = value;
		}

		public int MaximumEntrancesPerRoom
		{
			get => maximumEntrancesPerRoom;
			set => maximumEntrancesPerRoom = value;
		}

		public float AdditionalDoorwayConnectionProbability
		{
			get => additionalDoorwayConnectionProbability;
			set => additionalDoorwayConnectionProbability = value;
		}

		public float CorridorFrontageInfluence
		{
			get => corridorFrontageInfluence;
			set => corridorFrontageInfluence = value;
		}

		public int MaximumPreferredCorridorDoorsPerRoom
		{
			get => maximumPreferredCorridorDoorsPerRoom;
			set => maximumPreferredCorridorDoorsPerRoom = value;
		}

		public void Validate()
		{
			if (gridWidth <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(GridWidth),
					gridWidth,
					"Grid width must be greater than zero.");
			}

			if (gridHeight <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(GridHeight),
					gridHeight,
					"Grid height must be greater than zero.");
			}

			if (cellSize <= 0f || float.IsNaN(cellSize) || float.IsInfinity(cellSize))
			{
				throw new ArgumentOutOfRangeException(
					nameof(CellSize),
					cellSize,
					"Cell size must be a finite value greater than zero.");
			}

			if (targetClusterCount < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(TargetClusterCount),
					targetClusterCount,
					"Target cluster count cannot be negative.");
			}

			if (minimumSeedSeparation < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(MinimumSeedSeparation),
					minimumSeedSeparation,
					"Minimum seed separation cannot be negative.");
			}

			if (minimumTargetClusterArea <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(MinimumTargetClusterArea),
					minimumTargetClusterArea,
					"Minimum target cluster area must be greater than zero.");
			}

			if (maximumTargetClusterArea < minimumTargetClusterArea)
			{
				throw new ArgumentException(
					"Maximum target cluster area must be greater than or equal to the minimum.");
			}

			ValidatePositiveRange(
				minimumGrowthPriority,
				maximumGrowthPriority,
				nameof(MinimumGrowthPriority),
				nameof(MaximumGrowthPriority));

			ValidateUnitRange(
				minimumDirectionalStrength,
				maximumDirectionalStrength,
				nameof(MinimumDirectionalStrength),
				nameof(MaximumDirectionalStrength));

			ValidateUnitRange(
				minimumCompactnessPreference,
				maximumCompactnessPreference,
				nameof(MinimumCompactnessPreference),
				nameof(MaximumCompactnessPreference));

			if (corridorCount < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(CorridorCount),
					corridorCount,
					"Corridor count cannot be negative.");
			}

			if (maximumCorridorLength < 0 || (corridorCount > 0 && maximumCorridorLength == 0))
			{
				throw new ArgumentOutOfRangeException(
					nameof(MaximumCorridorLength),
					maximumCorridorLength,
					"Maximum corridor length must be positive when corridors are requested.");
			}

			if (minimumCorridorWidth <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(MinimumCorridorWidth),
					minimumCorridorWidth,
					"Minimum corridor width must be greater than zero.");
			}

			if (maximumCorridorWidth < minimumCorridorWidth)
			{
				throw new ArgumentException("Maximum corridor width must be greater than or equal to the minimum.");
			}

			if (minimumCorridorForwardInterval <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(MinimumCorridorForwardInterval),
					minimumCorridorForwardInterval,
					"Minimum corridor forward interval must be greater than zero.");
			}

			if (maximumCorridorForwardInterval < minimumCorridorForwardInterval)
			{
				throw new ArgumentException(
					"Maximum corridor forward interval must be greater than or equal to the minimum.");
			}

			if (corridorLateralStepSize <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(CorridorLateralStepSize),
					corridorLateralStepSize,
					"Corridor lateral step size must be greater than zero.");
			}

			if (maximumCorridorLateralDisplacement < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(MaximumCorridorLateralDisplacement),
					maximumCorridorLateralDisplacement,
					"Maximum corridor lateral displacement cannot be negative.");
			}

			if (!IsFinite(extendedCorridorDriftProbability) ||
			    extendedCorridorDriftProbability < 0f ||
			    extendedCorridorDriftProbability > 1f)
			{
				throw new ArgumentOutOfRangeException(
					nameof(ExtendedCorridorDriftProbability),
					extendedCorridorDriftProbability,
					"Extended corridor drift probability must be between zero and one.");
			}

			if (corridorParallelClearanceMultiplier < 2)
			{
				throw new ArgumentOutOfRangeException(
					nameof(CorridorParallelClearanceMultiplier),
					corridorParallelClearanceMultiplier,
					"Corridor parallel clearance multiplier must be at least two.");
			}

			long calculatedParallelClearance =
				(long)minimumCorridorWidth * corridorParallelClearanceMultiplier;
			if (calculatedParallelClearance > int.MaxValue)
			{
				throw new ArgumentOutOfRangeException(
					nameof(CorridorParallelClearanceMultiplier),
					corridorParallelClearanceMultiplier,
					"Calculated corridor parallel clearance exceeds the supported range.");
			}

			if (minimumGrowthPatchWidth <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(MinimumGrowthPatchWidth),
					minimumGrowthPatchWidth,
					"Minimum growth patch width must be greater than zero.");
			}

			if (maximumGrowthPatchWidth < minimumGrowthPatchWidth)
			{
				throw new ArgumentException("Maximum growth patch width must be greater than or equal to the minimum.");
			}

			if (minimumGrowthPatchDepth <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(MinimumGrowthPatchDepth),
					minimumGrowthPatchDepth,
					"Minimum growth patch depth must be greater than zero.");
			}

			if (maximumGrowthPatchDepth < minimumGrowthPatchDepth)
			{
				throw new ArgumentException("Maximum growth patch depth must be greater than or equal to the minimum.");
			}

			if ((long)maximumGrowthPatchWidth * maximumGrowthPatchDepth > int.MaxValue)
			{
				throw new ArgumentOutOfRangeException(
					nameof(MaximumGrowthPatchDepth),
					maximumGrowthPatchDepth,
					"The maximum growth patch contains more cells than a single array-backed collection can hold.");
			}

			if (!IsFinite(boundaryAttractionStrength) ||
			    boundaryAttractionStrength < 0f ||
			    boundaryAttractionStrength > 1f)
			{
				throw new ArgumentOutOfRangeException(
					nameof(BoundaryAttractionStrength),
					boundaryAttractionStrength,
					"Boundary attraction strength must be between zero and one.");
			}

			if (maximumGrowthIterations <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(MaximumGrowthIterations),
					maximumGrowthIterations,
					"Maximum growth iterations must be greater than zero.");
			}

			if (minimumRoomArea <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(MinimumRoomArea),
					minimumRoomArea,
					"Minimum room area must be greater than zero.");
			}

			if (maximumRoomArea < minimumRoomArea)
			{
				throw new ArgumentException(
					"Maximum room area must be greater than or equal to the minimum.");
			}

			if (referenceRoomArea < minimumRoomArea || referenceRoomArea > maximumRoomArea)
			{
				throw new ArgumentOutOfRangeException(
					nameof(ReferenceRoomArea),
					referenceRoomArea,
					"Reference room area must lie between the configured minimum and maximum room areas.");
			}

			ValidatePositiveRange(
				minimumClusterRoomSizeMultiplier,
				maximumClusterRoomSizeMultiplier,
				nameof(MinimumClusterRoomSizeMultiplier),
				nameof(MaximumClusterRoomSizeMultiplier));

			if (!IsFinite(roomAreaVariationStrength) ||
			    roomAreaVariationStrength < 0f ||
			    roomAreaVariationStrength > 1f)
			{
				throw new ArgumentOutOfRangeException(
					nameof(RoomAreaVariationStrength),
					roomAreaVariationStrength,
					"Room area variation strength must be between zero and one.");
			}

			if (minimumRoomGrowthPatchWidth <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(MinimumRoomGrowthPatchWidth),
					minimumRoomGrowthPatchWidth,
					"Minimum room-growth patch width must be greater than zero.");
			}

			if (maximumRoomGrowthPatchWidth < minimumRoomGrowthPatchWidth)
			{
				throw new ArgumentException(
					"Maximum room-growth patch width must be greater than or equal to the minimum.");
			}

			if (minimumRoomGrowthPatchDepth <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(MinimumRoomGrowthPatchDepth),
					minimumRoomGrowthPatchDepth,
					"Minimum room-growth patch depth must be greater than zero.");
			}

			if (maximumRoomGrowthPatchDepth < minimumRoomGrowthPatchDepth)
			{
				throw new ArgumentException(
					"Maximum room-growth patch depth must be greater than or equal to the minimum.");
			}

			if ((long)maximumRoomGrowthPatchWidth * maximumRoomGrowthPatchDepth > int.MaxValue)
			{
				throw new ArgumentOutOfRangeException(
					nameof(MaximumRoomGrowthPatchDepth),
					maximumRoomGrowthPatchDepth,
					"The maximum room-growth patch contains more cells than a collection can hold.");
			}

			if (maximumRoomGrowthIterations <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(MaximumRoomGrowthIterations),
					maximumRoomGrowthIterations,
					"Maximum room-growth iterations must be greater than zero.");
			}

			if (minimumDoorwayWidth <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(MinimumDoorwayWidth),
					minimumDoorwayWidth,
					"Minimum doorway width must be greater than zero.");
			}

			if (preferredDoorwayWidth < minimumDoorwayWidth)
			{
				throw new ArgumentException(
					"Preferred doorway width must be greater than or equal to the minimum doorway width.");
			}

			if (minimumDoorwayCornerClearance < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(MinimumDoorwayCornerClearance),
					minimumDoorwayCornerClearance,
					"Minimum doorway corner clearance cannot be negative.");
			}

			if (minimumDoorwaySpacing < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(MinimumDoorwaySpacing),
					minimumDoorwaySpacing,
					"Minimum doorway spacing cannot be negative.");
			}

			if (minimumEntrancesPerRoom <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(MinimumEntrancesPerRoom),
					minimumEntrancesPerRoom,
					"Minimum entrances per room must be greater than zero.");
			}

			if (targetEntrancesPerRoom < minimumEntrancesPerRoom)
			{
				throw new ArgumentOutOfRangeException(
					nameof(TargetEntrancesPerRoom),
					targetEntrancesPerRoom,
					"Target entrances per room must be greater than or equal to the minimum.");
			}

			if (maximumEntrancesPerRoom < targetEntrancesPerRoom)
			{
				throw new ArgumentException(
					"Maximum entrances per room must be greater than or equal to the target.");
			}

			if (!IsFinite(additionalDoorwayConnectionProbability) ||
			    additionalDoorwayConnectionProbability < 0f ||
			    additionalDoorwayConnectionProbability > 1f)
			{
				throw new ArgumentOutOfRangeException(
					nameof(AdditionalDoorwayConnectionProbability),
					additionalDoorwayConnectionProbability,
					"Additional doorway connection probability must be between zero and one.");
			}

			if (!IsFinite(corridorFrontageInfluence) ||
			    corridorFrontageInfluence < 0f ||
			    corridorFrontageInfluence > 1f)
			{
				throw new ArgumentOutOfRangeException(
					nameof(CorridorFrontageInfluence),
					corridorFrontageInfluence,
					"Corridor frontage influence must be between zero and one.");
			}

			if (maximumPreferredCorridorDoorsPerRoom < 0 ||
			    maximumPreferredCorridorDoorsPerRoom > maximumEntrancesPerRoom)
			{
				throw new ArgumentOutOfRangeException(
					nameof(MaximumPreferredCorridorDoorsPerRoom),
					maximumPreferredCorridorDoorsPerRoom,
					"Maximum preferred corridor doors must be nonnegative and no greater than the maximum entrances per room.");
			}
		}

		private static void ValidatePositiveRange(
			float minimum,
			float maximum,
			string minimumName,
			string maximumName)
		{
			if (!IsFinite(minimum) || minimum <= 0f)
			{
				throw new ArgumentOutOfRangeException(
					minimumName,
					minimum,
					$"{minimumName} must be a finite value greater than zero.");
			}

			if (!IsFinite(maximum) || maximum <= 0f)
			{
				throw new ArgumentOutOfRangeException(
					maximumName,
					maximum,
					$"{maximumName} must be a finite value greater than zero.");
			}

			if (maximum < minimum)
			{
				throw new ArgumentException($"{maximumName} must be greater than or equal to {minimumName}.");
			}
		}

		private static void ValidateUnitRange(
			float minimum,
			float maximum,
			string minimumName,
			string maximumName)
		{
			if (!IsFinite(minimum) || minimum < 0f || minimum > 1f)
			{
				throw new ArgumentOutOfRangeException(
					minimumName,
					minimum,
					$"{minimumName} must be a finite value between zero and one.");
			}

			if (!IsFinite(maximum) || maximum < 0f || maximum > 1f)
			{
				throw new ArgumentOutOfRangeException(
					maximumName,
					maximum,
					$"{maximumName} must be a finite value between zero and one.");
			}

			if (maximum < minimum)
			{
				throw new ArgumentException($"{maximumName} must be greater than or equal to {minimumName}.");
			}
		}

		private static bool IsFinite(float value)
		{
			return !float.IsNaN(value) && !float.IsInfinity(value);
		}
	}
}
