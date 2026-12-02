using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Game3.ProceduralEnvironment
{
	public enum ProceduralPreviewMode
	{
		Demonstration,
		ClusterSeeds,
		Corridors,
		CompetitiveGrowth,
		RoomPlanning,
		RoomGrowth,
		CompletedRooms,
		DoorwayAnalysis,
		DoorwayPlacement,
		CompletedDoorways
	}

	[DisallowMultipleComponent]
	public sealed class ProceduralEnvironmentDebugView : MonoBehaviour
	{
		private static readonly FloorCluster[] NoClusters = new FloorCluster[0];
		private static readonly FloorCorridor[] NoCorridors = new FloorCorridor[0];

		[SerializeField] private FloorGenerationConfig configuration = new FloorGenerationConfig();
		[SerializeField] private ProceduralPreviewMode previewMode = ProceduralPreviewMode.ClusterSeeds;
		[SerializeField, Range(0.5f, 1f)] private float cellFillRatio = 0.92f;

		[Header("Competitive Growth Playback")]
		[SerializeField, Tooltip("Run competitive growth one committed patch or cleanup claim at a time instead of completing immediately.")]
		private bool animateCompetitiveGrowth;

		[SerializeField, Min(0.01f), Tooltip("Seconds between committed cluster growth steps during animated growth.")]
		private float growthStepIntervalSeconds = 0.25f;

		[Header("Doorway Debug Overlay")]
		[SerializeField, Tooltip("Draw potential doorway boundary segments before and during placement.")]
		private bool showPotentialDoorways = true;

		[SerializeField, Tooltip("Draw room nodes, doorway links, and corridor-component paths.")]
		private bool showDoorwayConnectivityGraph = true;

		[SerializeField, Tooltip("Highlight rooms below the hard entrance minimum and rooms with only one distinct neighbor.")]
		private bool highlightDoorwayDiagnostics = true;

		[SerializeField, Tooltip("Color disconnected room components inside each cluster for doorway diagnostics.")]
		private bool showInternalClusterConnectivity;

		[SerializeField, Tooltip("Highlight corridor-facing and candidate-usable room boundary edges.")]
		private bool showCorridorFrontage;

		[NonSerialized] private FloorGrid currentGrid;
		[NonSerialized] private ClusterSeedLayout currentSeedLayout;
		[NonSerialized] private CorridorLayout currentCorridorLayout;
		[NonSerialized] private ClusterGrowthSimulation currentGrowthSimulation;
		[NonSerialized] private ClusterGrowthReport currentGrowthReport;
		[NonSerialized] private RoomPlanningLayout currentRoomPlanningLayout;
		[NonSerialized] private RoomGrowthSimulation currentRoomGrowthSimulation;
		[NonSerialized] private RoomSubdivisionLayout currentRoomSubdivisionLayout;
		[NonSerialized] private DoorwayPlacementSimulation currentDoorwaySimulation;
		[NonSerialized] private DoorwayLayout currentDoorwayLayout;
		[NonSerialized] private bool timedGrowthRunning;
		[NonSerialized] private double nextTimedGrowthStep;

		public FloorGenerationConfig Configuration => configuration;
		public ProceduralPreviewMode PreviewMode
		{
			get => previewMode;
			set => previewMode = value;
		}

		public FloorGrid CurrentGrid => currentGrid;
		public IReadOnlyList<FloorCluster> CurrentClusters =>
			currentSeedLayout != null
				? currentSeedLayout.Clusters
				: currentRoomPlanningLayout != null
					? currentRoomPlanningLayout.Clusters
					: currentGrowthSimulation != null ? currentGrowthSimulation.Clusters : NoClusters;
		public SeedPlacementReport CurrentSeedReport =>
			currentSeedLayout != null
				? currentSeedLayout.Report
				: currentRoomPlanningLayout != null
					? currentRoomPlanningLayout.GrowthLayout.SeedPlacementReport
					: currentGrowthSimulation != null ? currentGrowthSimulation.SeedPlacementReport : null;
		public IReadOnlyList<FloorCorridor> CurrentCorridors =>
			currentCorridorLayout != null
				? currentCorridorLayout.Corridors
				: currentRoomPlanningLayout != null
					? currentRoomPlanningLayout.Corridors
					: currentGrowthSimulation != null ? currentGrowthSimulation.Corridors : NoCorridors;
		public CorridorGenerationReport CurrentCorridorReport =>
			currentCorridorLayout != null
				? currentCorridorLayout.Report
				: currentRoomPlanningLayout != null
					? currentRoomPlanningLayout.GrowthLayout.CorridorReport
					: currentGrowthSimulation != null ? currentGrowthSimulation.CorridorReport : null;
		public ClusterGrowthSimulation CurrentGrowthSimulation => currentGrowthSimulation;
		public ClusterGrowthReport CurrentGrowthReport => currentGrowthReport;
		public RoomPlanningLayout CurrentRoomPlanningLayout => currentRoomPlanningLayout;
		public RoomPlanningReport CurrentRoomPlanningReport =>
			currentRoomPlanningLayout != null ? currentRoomPlanningLayout.Report : null;
		public RoomGrowthSimulation CurrentRoomGrowthSimulation => currentRoomGrowthSimulation;
		public RoomSubdivisionLayout CurrentRoomSubdivisionLayout => currentRoomSubdivisionLayout;
		public RoomGrowthReport CurrentRoomGrowthReport =>
			currentRoomSubdivisionLayout != null ? currentRoomSubdivisionLayout.Report : null;
		public DoorwayPlacementSimulation CurrentDoorwaySimulation => currentDoorwaySimulation;
		public DoorwayLayout CurrentDoorwayLayout => currentDoorwayLayout;
		public DoorwayGenerationReport CurrentDoorwayReport =>
			currentDoorwayLayout != null ? currentDoorwayLayout.Report : null;
		public event Action<DoorwayLayout> CurrentDoorwayLayoutChanged;
		public bool AnimateCompetitiveGrowth
		{
			get => animateCompetitiveGrowth;
			set
			{
				animateCompetitiveGrowth = value;
				if (!animateCompetitiveGrowth)
				{
					StopTimedGrowth();
				}
			}
		}
		public float GrowthStepIntervalSeconds
		{
			get => growthStepIntervalSeconds;
			set
			{
				growthStepIntervalSeconds = Mathf.Max(0.01f, value);
				if (timedGrowthRunning)
				{
					nextTimedGrowthStep = GetPlaybackTime() + growthStepIntervalSeconds;
				}
			}
		}
		public bool IsTimedGrowthRunning => timedGrowthRunning;

		[ContextMenu("Initialize Empty Grid")]
		public void InitializeEmptyGrid()
		{
			TryInitializeEmptyGrid();
		}

		[ContextMenu("Generate Selected Preview")]
		public void GenerateSelectedPreview()
		{
			switch (previewMode)
			{
				case ProceduralPreviewMode.Demonstration:
					TryGenerateDemoLayout();
					break;

				case ProceduralPreviewMode.ClusterSeeds:
					TryGenerateClusterSeeds();
					break;

				case ProceduralPreviewMode.Corridors:
					TryGenerateCorridors();
					break;

				case ProceduralPreviewMode.CompetitiveGrowth:
					RegenerateCompetitiveGrowthToCompletion();
					break;

				case ProceduralPreviewMode.RoomPlanning:
					TryGenerateRoomPlanningLayout();
					break;

				case ProceduralPreviewMode.RoomGrowth:
					TryInitializeRoomGrowth();
					break;

				case ProceduralPreviewMode.CompletedRooms:
					TryGenerateCompletedRoomLayout();
					break;

				case ProceduralPreviewMode.DoorwayAnalysis:
					TryInitializeDoorwayPlacement(true);
					break;

				case ProceduralPreviewMode.DoorwayPlacement:
					RegenerateDoorwaysOnCurrentLayout();
					break;

				case ProceduralPreviewMode.CompletedDoorways:
					RegenerateDoorwaysOnCurrentLayout();
					break;

				default:
					Debug.LogError($"Unknown procedural preview mode: {previewMode}.", this);
					break;
			}
		}

		[ContextMenu("Generate Demo Layout")]
		public void GenerateDemoLayout()
		{
			previewMode = ProceduralPreviewMode.Demonstration;
			TryGenerateDemoLayout();
		}

		[ContextMenu("Generate Cluster Seeds")]
		public void GenerateClusterSeeds()
		{
			previewMode = ProceduralPreviewMode.ClusterSeeds;
			TryGenerateClusterSeeds();
		}

		[ContextMenu("Generate Corridors")]
		public void GenerateCorridors()
		{
			previewMode = ProceduralPreviewMode.Corridors;
			TryGenerateCorridors();
		}

		[ContextMenu("Initialize Corridors And Seeds")]
		public void InitializeCompetitiveGrowth()
		{
			previewMode = ProceduralPreviewMode.CompetitiveGrowth;
			TryInitializeCompetitiveGrowth();
		}

		[ContextMenu("Generate Room Planning Layout")]
		public void GenerateRoomPlanningLayout()
		{
			previewMode = ProceduralPreviewMode.RoomPlanning;
			TryGenerateRoomPlanningLayout();
		}

		[ContextMenu("Plan Rooms For Current Clusters")]
		public void PlanRoomsForCurrentClusters()
		{
			StopTimedGrowth();
			ClearDoorwayState();
			if (currentRoomGrowthSimulation != null)
			{
				currentRoomGrowthSimulation.RestorePlanningGrid();
				currentRoomGrowthSimulation = null;
				currentRoomSubdivisionLayout = null;
			}

			CompetitiveGrowthLayout existingGrowthLayout = currentRoomPlanningLayout != null
				? currentRoomPlanningLayout.GrowthLayout
				: currentGrowthSimulation != null && currentGrowthSimulation.IsComplete
					? currentGrowthSimulation.CreateLayout()
					: null;
			if (existingGrowthLayout == null)
			{
				Debug.LogError(
					"Room planning requires the current competitive-growth simulation to be complete.",
					this);
				return;
			}

			try
			{
				RoomPlanningLayout replacement = FloorLayoutGenerator.CreateRoomPlanningLayout(
					existingGrowthLayout,
					configuration);
				previewMode = ProceduralPreviewMode.RoomPlanning;
				currentGrid = replacement.Grid;
				currentRoomPlanningLayout = replacement;
				currentGrowthReport = existingGrowthLayout.GrowthReport;
				LogRoomPlanningLayout(replacement);
			}
			catch (Exception exception)
			{
				Debug.LogError($"Unable to plan rooms for the current clusters: {exception.Message}", this);
			}
		}

		[ContextMenu("Clear Room Plan")]
		public void ClearRoomPlan()
		{
			StopTimedGrowth();
			ClearRoomPlanningState();

			previewMode = ProceduralPreviewMode.CompetitiveGrowth;
		}

		[ContextMenu("Initialize Room Growth")]
		public void InitializeRoomGrowth()
		{
			previewMode = ProceduralPreviewMode.RoomGrowth;
			TryInitializeRoomGrowth();
		}

		[ContextMenu("Advance One Room Growth Step")]
		public void AdvanceRoomGrowthOneStep()
		{
			StopTimedGrowth();
			ClearDoorwayState();
			previewMode = ProceduralPreviewMode.RoomGrowth;
			if (currentRoomGrowthSimulation == null && !TryInitializeRoomGrowth())
			{
				return;
			}

			RoomGrowthPhase previousPhase = currentRoomGrowthSimulation.Phase;
			bool committed = currentRoomGrowthSimulation.AdvanceOneStep();
			currentRoomSubdivisionLayout = currentRoomGrowthSimulation.CreateLayout();
			LogRoomGrowthStep(currentRoomGrowthSimulation, committed);
			if (previousPhase != currentRoomGrowthSimulation.Phase)
			{
				LogRoomGrowthPhaseTransition(previousPhase, currentRoomGrowthSimulation.Phase);
			}

			if (currentRoomGrowthSimulation.IsComplete)
			{
				previewMode = ProceduralPreviewMode.CompletedRooms;
				LogRoomSubdivisionLayout(currentRoomSubdivisionLayout);
			}
		}

		[ContextMenu("Run Room Growth To Completion")]
		public void RunRoomGrowthToCompletion()
		{
			StopTimedGrowth();
			ClearDoorwayState();
			if (currentRoomGrowthSimulation == null && !TryInitializeRoomGrowth())
			{
				return;
			}

			currentRoomGrowthSimulation.RunToCompletion();
			currentRoomSubdivisionLayout = currentRoomGrowthSimulation.CreateLayout();
			previewMode = currentRoomGrowthSimulation.IsComplete
				? ProceduralPreviewMode.CompletedRooms
				: ProceduralPreviewMode.RoomGrowth;
			LogRoomSubdivisionLayout(currentRoomSubdivisionLayout);
		}

		[ContextMenu("Reset Room Growth With Current Seed")]
		public void ResetRoomGrowthWithCurrentSeed()
		{
			StopTimedGrowth();
			previewMode = ProceduralPreviewMode.RoomGrowth;
			TryInitializeRoomGrowth();
		}

		[ContextMenu("Generate Completed Room Layout")]
		public void GenerateCompletedRoomLayout()
		{
			previewMode = ProceduralPreviewMode.CompletedRooms;
			TryGenerateCompletedRoomLayout();
		}

		[ContextMenu("Return To Room Planning")]
		public void ReturnToRoomPlanning()
		{
			StopTimedGrowth();
			ClearDoorwayState();
			if (currentRoomGrowthSimulation != null)
			{
				currentRoomGrowthSimulation.RestorePlanningGrid();
			}

			currentRoomGrowthSimulation = null;
			currentRoomSubdivisionLayout = null;
			if (currentRoomPlanningLayout != null)
			{
				currentGrid = currentRoomPlanningLayout.Grid;
				previewMode = ProceduralPreviewMode.RoomPlanning;
			}
		}

		[ContextMenu("Analyze Doorway Connections")]
		public void AnalyzeDoorwayConnections()
		{
			previewMode = ProceduralPreviewMode.DoorwayAnalysis;
			TryInitializeDoorwayPlacement(true);
		}

		[ContextMenu("Generate Doorway Backbone")]
		public void GenerateDoorwayBackbone()
		{
			StopTimedGrowth();
			if ((currentDoorwaySimulation == null ||
			     (currentDoorwaySimulation.Phase != DoorwayPlacementPhase.InternalClusterConnectivity &&
			      currentDoorwaySimulation.Phase != DoorwayPlacementPhase.GlobalConnectivity)) &&
			    !TryInitializeDoorwayPlacement(true))
			{
				return;
			}

			currentDoorwaySimulation.RunBackboneToCompletion();
			SetDoorwayState(currentDoorwaySimulation, currentDoorwaySimulation.CreateLayout());
			previewMode = currentDoorwaySimulation.IsComplete
				? ProceduralPreviewMode.CompletedDoorways
				: ProceduralPreviewMode.DoorwayPlacement;
			LogDoorwayLayout(currentDoorwayLayout, "Doorway backbone generated");
		}

		[ContextMenu("Advance One Doorway Step")]
		public void AdvanceOneDoorwayStep()
		{
			StopTimedGrowth();
			if (currentDoorwaySimulation == null && !TryInitializeDoorwayPlacement(true))
			{
				return;
			}

			DoorwayPlacementPhase previousPhase = currentDoorwaySimulation.Phase;
			bool committed = currentDoorwaySimulation.AdvanceOneStep();
			SetDoorwayState(currentDoorwaySimulation, currentDoorwaySimulation.CreateLayout());
			previewMode = currentDoorwaySimulation.IsComplete
				? ProceduralPreviewMode.CompletedDoorways
				: ProceduralPreviewMode.DoorwayPlacement;
			LogDoorwayStep(currentDoorwaySimulation, committed, previousPhase);
			if (currentDoorwaySimulation.IsComplete || currentDoorwaySimulation.HasFailed)
			{
				LogDoorwayLayout(currentDoorwayLayout, "Doorway placement finished");
			}
		}

		[ContextMenu("Complete Doorway Placement")]
		public void CompleteDoorwayPlacement()
		{
			StopTimedGrowth();
			if (currentDoorwaySimulation == null && !TryInitializeDoorwayPlacement(true))
			{
				return;
			}

			currentDoorwaySimulation.RunToCompletion();
			SetDoorwayState(currentDoorwaySimulation, currentDoorwaySimulation.CreateLayout());
			previewMode = currentDoorwaySimulation.IsComplete
				? ProceduralPreviewMode.CompletedDoorways
				: ProceduralPreviewMode.DoorwayPlacement;
			LogDoorwayLayout(currentDoorwayLayout, "Doorway placement completed");
		}

		[ContextMenu("Clear Doorways")]
		public void ClearDoorways()
		{
			StopTimedGrowth();
			ClearDoorwayState();
			if (currentRoomSubdivisionLayout != null)
			{
				currentGrid = currentRoomSubdivisionLayout.Grid;
				previewMode = ProceduralPreviewMode.CompletedRooms;
			}
		}

		[ContextMenu("Regenerate Doorways On Current Layout")]
		public void RegenerateDoorwaysOnCurrentLayout()
		{
			previewMode = ProceduralPreviewMode.DoorwayPlacement;
			if (!TryInitializeDoorwayPlacement(true))
			{
				return;
			}

			currentDoorwaySimulation.RunToCompletion();
			SetDoorwayState(currentDoorwaySimulation, currentDoorwaySimulation.CreateLayout());
			previewMode = currentDoorwaySimulation.IsComplete
				? ProceduralPreviewMode.CompletedDoorways
				: ProceduralPreviewMode.DoorwayPlacement;
			LogDoorwayLayout(currentDoorwayLayout, "Doorways regenerated on current layout");
		}

		[ContextMenu("Generate Complete Environment")]
		public void GenerateCompleteEnvironment()
		{
			DoorwayLayout ignored;
			TryGenerateCompleteEnvironment(out ignored);
		}

		public bool TryGenerateCompleteEnvironment(out DoorwayLayout generatedLayout)
		{
			generatedLayout = null;
			StopTimedGrowth();
			try
			{
				RoomGrowthSimulation roomSimulation = FloorLayoutGenerator.InitializeRoomGrowth(configuration);
				roomSimulation.RunToCompletion();
				RoomSubdivisionLayout roomLayout = roomSimulation.CreateLayout();
				DoorwayPlacementSimulation doorwaySimulation =
					FloorLayoutGenerator.InitializeDoorwayPlacement(roomLayout, configuration);
				doorwaySimulation.RunToCompletion();
				DoorwayLayout doorwayLayout = doorwaySimulation.CreateLayout();

				ClearRoomPlanningState();
				currentGrid = roomLayout.Grid;
				currentSeedLayout = null;
				currentCorridorLayout = null;
				currentGrowthSimulation = null;
				currentGrowthReport = roomLayout.RoomPlanningLayout.GrowthLayout.GrowthReport;
				currentRoomPlanningLayout = roomLayout.RoomPlanningLayout;
				currentRoomGrowthSimulation = roomSimulation;
				currentRoomSubdivisionLayout = roomLayout;
				SetDoorwayState(doorwaySimulation, doorwayLayout);
				previewMode = doorwaySimulation.IsComplete
					? ProceduralPreviewMode.CompletedDoorways
					: ProceduralPreviewMode.DoorwayPlacement;
				LogDoorwayLayout(doorwayLayout, "Complete environment generated");
				generatedLayout = doorwayLayout;
				return true;
			}
			catch (Exception exception)
			{
				Debug.LogError($"Unable to generate the complete doorway environment: {exception.Message}", this);
				return false;
			}
		}

		[ContextMenu("Return To Completed Rooms")]
		public void ReturnToCompletedRooms()
		{
			StopTimedGrowth();
			ClearDoorwayState();
			if (currentRoomSubdivisionLayout != null)
			{
				currentGrid = currentRoomSubdivisionLayout.Grid;
				previewMode = ProceduralPreviewMode.CompletedRooms;
			}
		}

		[ContextMenu("Advance Growth One Step")]
		public void AdvanceGrowthOneStep()
		{
			StopTimedGrowth();
			ClearRoomPlanningState();
			previewMode = ProceduralPreviewMode.CompetitiveGrowth;
			if (currentGrowthSimulation == null)
			{
				if (!TryInitializeCompetitiveGrowth())
				{
					return;
				}
			}

			bool expanded = currentGrowthSimulation.AdvanceOneStep();
			currentGrowthReport = currentGrowthSimulation.CreateLayout().GrowthReport;
			LogGrowthStep(currentGrowthSimulation, expanded);
		}

		public void AdvanceGrowthOneExpansion()
		{
			AdvanceGrowthOneStep();
		}

		[ContextMenu("Run Growth To Completion")]
		public void RunCompetitiveGrowthToCompletion()
		{
			ClearRoomPlanningState();
			previewMode = ProceduralPreviewMode.CompetitiveGrowth;
			if (currentGrowthSimulation == null)
			{
				if (!TryInitializeCompetitiveGrowth())
				{
					return;
				}
			}

			if (animateCompetitiveGrowth)
			{
				StartTimedGrowth();
				return;
			}

			StopTimedGrowth();
			currentGrowthSimulation.RunToCompletion();
			CompetitiveGrowthLayout layout = currentGrowthSimulation.CreateLayout();
			currentGrowthReport = layout.GrowthReport;
			LogCompetitiveGrowthLayout(layout);
		}

		private void RegenerateCompetitiveGrowthToCompletion()
		{
			if (!TryInitializeCompetitiveGrowth())
			{
				return;
			}

			if (animateCompetitiveGrowth)
			{
				StartTimedGrowth();
				return;
			}

			currentGrowthSimulation.RunToCompletion();
			CompetitiveGrowthLayout layout = currentGrowthSimulation.CreateLayout();
			currentGrowthReport = layout.GrowthReport;
			LogCompetitiveGrowthLayout(layout);
		}

		[ContextMenu("Reset Growth With Current Seed")]
		public void ResetCompetitiveGrowthWithCurrentSeed()
		{
			ClearRoomPlanningState();
			previewMode = ProceduralPreviewMode.CompetitiveGrowth;
			TryInitializeCompetitiveGrowth();
		}

		[ContextMenu("Pause Timed Growth")]
		public void PauseTimedGrowth()
		{
			StopTimedGrowth();
		}

		[ContextMenu("Clear Layout")]
		public void ClearLayout()
		{
			StopTimedGrowth();
			ClearRoomPlanningState();
			if (currentGrid != null)
			{
				currentGrid.Clear();
			}

			currentSeedLayout = null;
			currentCorridorLayout = null;
			currentGrowthSimulation = null;
			currentGrowthReport = null;
			currentRoomPlanningLayout = null;
		}

		[ContextMenu("Regenerate With Current Seed")]
		public void RegenerateWithCurrentSeed()
		{
			GenerateSelectedPreview();
		}

		private void TryInitializeEmptyGrid()
		{
			StopTimedGrowth();
			try
			{
				FloorGrid replacement = FloorLayoutGenerator.Create(configuration);
				ClearRoomPlanningState();
				currentGrid = replacement;
				currentSeedLayout = null;
				currentCorridorLayout = null;
				currentGrowthSimulation = null;
				currentGrowthReport = null;
				currentRoomPlanningLayout = null;
			}
			catch (Exception exception)
			{
				Debug.LogError($"Unable to create procedural environment grid: {exception.Message}", this);
			}
		}

		private void TryGenerateDemoLayout()
		{
			StopTimedGrowth();
			try
			{
				FloorGrid replacement = FloorLayoutGenerator.Create(configuration);
				DemoLayoutGenerator.Populate(replacement, configuration.RandomSeed);

				ClearRoomPlanningState();
				currentGrid = replacement;
				currentSeedLayout = null;
				currentCorridorLayout = null;
				currentGrowthSimulation = null;
				currentGrowthReport = null;
				currentRoomPlanningLayout = null;
			}
			catch (Exception exception)
			{
				Debug.LogError($"Unable to create demonstration layout: {exception.Message}", this);
			}
		}

		private void TryGenerateClusterSeeds()
		{
			StopTimedGrowth();
			try
			{
				ClusterSeedLayout replacement = FloorLayoutGenerator.CreateClusterSeedLayout(configuration);
				ClearRoomPlanningState();
				currentGrid = replacement.Grid;
				currentSeedLayout = replacement;
				currentCorridorLayout = null;
				currentGrowthSimulation = null;
				currentGrowthReport = null;
				currentRoomPlanningLayout = null;
				LogSeedLayout(replacement);
			}
			catch (Exception exception)
			{
				Debug.LogError($"Unable to create cluster seed layout: {exception.Message}", this);
			}
		}

		private void TryGenerateCorridors()
		{
			StopTimedGrowth();
			try
			{
				CorridorLayout replacement = FloorLayoutGenerator.CreateCorridorLayout(configuration);
				ClearRoomPlanningState();
				currentGrid = replacement.Grid;
				currentSeedLayout = null;
				currentCorridorLayout = replacement;
				currentGrowthSimulation = null;
				currentGrowthReport = null;
				currentRoomPlanningLayout = null;
				LogCorridorLayout(replacement);
			}
			catch (Exception exception)
			{
				Debug.LogError($"Unable to create corridor layout: {exception.Message}", this);
			}
		}

		private bool TryInitializeCompetitiveGrowth()
		{
			StopTimedGrowth();
			try
			{
				ClusterGrowthSimulation replacement = FloorLayoutGenerator.InitializeCompetitiveGrowth(configuration);
				ClearRoomPlanningState();
				currentGrid = replacement.Grid;
				currentSeedLayout = null;
				currentCorridorLayout = null;
				currentGrowthSimulation = replacement;
				currentGrowthReport = replacement.CreateLayout().GrowthReport;
				currentRoomPlanningLayout = null;
				LogGrowthInitialization(replacement);
				return true;
			}
			catch (Exception exception)
			{
				Debug.LogError($"Unable to initialize competitive cluster growth: {exception.Message}", this);
				return false;
			}
		}

		private void TryGenerateRoomPlanningLayout()
		{
			StopTimedGrowth();
			try
			{
				ClusterGrowthSimulation replacementSimulation =
					FloorLayoutGenerator.InitializeCompetitiveGrowth(configuration);
				replacementSimulation.RunToCompletion();
				CompetitiveGrowthLayout growthLayout = replacementSimulation.CreateLayout();
				RoomPlanningLayout replacementPlan = FloorLayoutGenerator.CreateRoomPlanningLayout(
					growthLayout,
					configuration);

				ClearRoomPlanningState();
				currentGrid = replacementPlan.Grid;
				currentSeedLayout = null;
				currentCorridorLayout = null;
				currentGrowthSimulation = replacementSimulation;
				currentGrowthReport = growthLayout.GrowthReport;
				currentRoomPlanningLayout = replacementPlan;
				LogRoomPlanningLayout(replacementPlan);
			}
			catch (Exception exception)
			{
				Debug.LogError($"Unable to create room-planning layout: {exception.Message}", this);
			}
		}

		private bool TryInitializeRoomGrowth()
		{
			StopTimedGrowth();
			try
			{
				if (currentRoomGrowthSimulation != null)
				{
					configuration.Validate();
					currentRoomGrowthSimulation.RestorePlanningGrid();
					currentRoomGrowthSimulation = null;
					currentRoomSubdivisionLayout = null;
					RoomGrowthSimulation replacementFromCurrentPlan =
						FloorLayoutGenerator.InitializeRoomGrowth(
							currentRoomPlanningLayout,
							configuration);
					ClearDoorwayState();
					currentRoomGrowthSimulation = replacementFromCurrentPlan;
					currentRoomSubdivisionLayout = replacementFromCurrentPlan.CreateLayout();
					currentGrid = replacementFromCurrentPlan.Grid;
					LogRoomGrowthInitialization(replacementFromCurrentPlan);
					return true;
				}

				RoomPlanningLayout planningLayout = currentRoomPlanningLayout ??
				                                    FloorLayoutGenerator.CreateRoomPlanningLayout(configuration);
				RoomGrowthSimulation replacement = FloorLayoutGenerator.InitializeRoomGrowth(
					planningLayout,
					configuration);
				ClearDoorwayState();
				if (currentRoomPlanningLayout == null)
				{
					currentGrowthSimulation = null;
					currentGrowthReport = planningLayout.GrowthLayout.GrowthReport;
				}

				currentGrid = replacement.Grid;
				currentSeedLayout = null;
				currentCorridorLayout = null;
				currentRoomPlanningLayout = planningLayout;
				currentRoomGrowthSimulation = replacement;
				currentRoomSubdivisionLayout = replacement.CreateLayout();
				LogRoomGrowthInitialization(replacement);
				return true;
			}
			catch (Exception exception)
			{
				Debug.LogError($"Unable to initialize room growth: {exception.Message}", this);
				return false;
			}
		}

		private void TryGenerateCompletedRoomLayout()
		{
			StopTimedGrowth();
			try
			{
				RoomGrowthSimulation replacement = FloorLayoutGenerator.InitializeRoomGrowth(configuration);
				replacement.RunToCompletion();
				RoomSubdivisionLayout replacementLayout = replacement.CreateLayout();

				ClearRoomPlanningState();
				currentGrid = replacement.Grid;
				currentSeedLayout = null;
				currentCorridorLayout = null;
				currentGrowthSimulation = null;
				currentGrowthReport = replacement.RoomPlanningLayout.GrowthLayout.GrowthReport;
				currentRoomPlanningLayout = replacement.RoomPlanningLayout;
				currentRoomGrowthSimulation = replacement;
				currentRoomSubdivisionLayout = replacementLayout;
				previewMode = replacement.IsComplete
					? ProceduralPreviewMode.CompletedRooms
					: ProceduralPreviewMode.RoomGrowth;
				LogRoomSubdivisionLayout(replacementLayout);
			}
			catch (Exception exception)
			{
				Debug.LogError($"Unable to create completed room layout: {exception.Message}", this);
			}
		}

		private bool TryInitializeDoorwayPlacement(bool reuseCurrentRoomLayout)
		{
			StopTimedGrowth();
			try
			{
				RoomSubdivisionLayout sourceLayout = reuseCurrentRoomLayout &&
				                                     currentRoomSubdivisionLayout != null &&
				                                     currentRoomSubdivisionLayout.Report.IsComplete
					? currentRoomSubdivisionLayout
					: null;
				RoomGrowthSimulation replacementRoomSimulation = null;
				if (sourceLayout == null)
				{
					replacementRoomSimulation = FloorLayoutGenerator.InitializeRoomGrowth(configuration);
					replacementRoomSimulation.RunToCompletion();
					sourceLayout = replacementRoomSimulation.CreateLayout();
				}

				DoorwayPlacementSimulation replacement =
					FloorLayoutGenerator.InitializeDoorwayPlacement(sourceLayout, configuration);
				DoorwayLayout replacementLayout = replacement.CreateLayout();

				if (replacementRoomSimulation != null)
				{
					ClearRoomPlanningState();
					currentGrid = sourceLayout.Grid;
					currentSeedLayout = null;
					currentCorridorLayout = null;
					currentGrowthSimulation = null;
					currentGrowthReport = sourceLayout.RoomPlanningLayout.GrowthLayout.GrowthReport;
					currentRoomPlanningLayout = sourceLayout.RoomPlanningLayout;
					currentRoomGrowthSimulation = replacementRoomSimulation;
					currentRoomSubdivisionLayout = sourceLayout;
				}

				currentGrid = sourceLayout.Grid;
				SetDoorwayState(replacement, replacementLayout);
				LogDoorwayAnalysis(replacement.Analysis);
				return true;
			}
			catch (Exception exception)
			{
				Debug.LogError($"Unable to initialize doorway placement: {exception.Message}", this);
				return false;
			}
		}

		private void ClearDoorwayState()
		{
			SetDoorwayState(null, null);
		}

		private void SetDoorwayState(DoorwayPlacementSimulation simulation, DoorwayLayout layout)
		{
			bool layoutChanged = !ReferenceEquals(currentDoorwayLayout, layout);
			currentDoorwaySimulation = simulation;
			currentDoorwayLayout = layout;
			if (layoutChanged) CurrentDoorwayLayoutChanged?.Invoke(layout);
		}

		private void ClearRoomGrowthState(bool restorePlanningGrid)
		{
			ClearDoorwayState();
			if (restorePlanningGrid && currentRoomGrowthSimulation != null)
			{
				currentRoomGrowthSimulation.RestorePlanningGrid();
			}

			currentRoomGrowthSimulation = null;
			currentRoomSubdivisionLayout = null;
		}

		private void ClearRoomPlanningState()
		{
			ClearRoomGrowthState(true);
			if (currentRoomPlanningLayout != null)
			{
				for (int clusterIndex = 0;
				     clusterIndex < currentRoomPlanningLayout.Clusters.Count;
				     clusterIndex++)
				{
					currentRoomPlanningLayout.Clusters[clusterIndex].ClearPlannedRooms();
				}
			}

			currentRoomPlanningLayout = null;
		}

		private void StartTimedGrowth()
		{
			if (currentGrowthSimulation == null)
			{
				return;
			}

			if (currentGrowthSimulation.IsComplete)
			{
				CompetitiveGrowthLayout completedLayout = currentGrowthSimulation.CreateLayout();
				currentGrowthReport = completedLayout.GrowthReport;
				LogCompetitiveGrowthLayout(completedLayout);
				return;
			}

			timedGrowthRunning = true;
			nextTimedGrowthStep = GetPlaybackTime() + Mathf.Max(0.01f, growthStepIntervalSeconds);
#if UNITY_EDITOR
			if (!Application.isPlaying)
			{
				EditorApplication.update -= HandleEditorGrowthUpdate;
				EditorApplication.update += HandleEditorGrowthUpdate;
			}
#endif
		}

		private void StopTimedGrowth()
		{
			timedGrowthRunning = false;
#if UNITY_EDITOR
			EditorApplication.update -= HandleEditorGrowthUpdate;
#endif
		}

		private void Update()
		{
			if (Application.isPlaying && timedGrowthRunning)
			{
				AdvanceTimedGrowth(GetPlaybackTime());
			}
		}

		private void OnValidate()
		{
			growthStepIntervalSeconds = Mathf.Max(0.01f, growthStepIntervalSeconds);
			if (!animateCompetitiveGrowth)
			{
				StopTimedGrowth();
			}
			else if (timedGrowthRunning)
			{
				nextTimedGrowthStep = GetPlaybackTime() + growthStepIntervalSeconds;
			}
		}

		private void OnDisable()
		{
			StopTimedGrowth();
		}

#if UNITY_EDITOR
		private void HandleEditorGrowthUpdate()
		{
			if (!Application.isPlaying && timedGrowthRunning)
			{
				AdvanceTimedGrowth(EditorApplication.timeSinceStartup);
			}
		}
#endif

		private void AdvanceTimedGrowth(double currentTime)
		{
			if (!timedGrowthRunning || currentGrowthSimulation == null || currentTime < nextTimedGrowthStep)
			{
				return;
			}

			ClusterGrowthPhase previousPhase = currentGrowthSimulation.Phase;
			currentGrowthSimulation.AdvanceOneStep();
			if (previousPhase != currentGrowthSimulation.Phase)
			{
				LogGrowthPhaseTransition(previousPhase, currentGrowthSimulation.Phase);
			}

			CompetitiveGrowthLayout layout = currentGrowthSimulation.CreateLayout();
			currentGrowthReport = layout.GrowthReport;
			if (currentGrowthSimulation.IsComplete)
			{
				StopTimedGrowth();
				LogCompetitiveGrowthLayout(layout);
			}
			else
			{
				nextTimedGrowthStep = currentTime + Mathf.Max(0.01f, growthStepIntervalSeconds);
			}

#if UNITY_EDITOR
			SceneView.RepaintAll();
#endif
		}

		private static double GetPlaybackTime()
		{
#if UNITY_EDITOR
			if (!Application.isPlaying)
			{
				return EditorApplication.timeSinceStartup;
			}
#endif
			return Time.realtimeSinceStartup;
		}

		private void OnDrawGizmos()
		{
			if (currentGrid == null)
			{
				return;
			}

			float safeFillRatio = Mathf.Clamp(cellFillRatio, 0.5f, 1f);
			float filledSize = currentGrid.CellSize * safeFillRatio;
			float thickness = Mathf.Max(0.005f, currentGrid.CellSize * 0.02f);
			Vector3 cellSize = new Vector3(filledSize, thickness, filledSize);
			Vector3 worldOrigin = transform.position;

			foreach (GridCell cell in currentGrid)
			{
				Gizmos.color = GetCellColor(cell);
				Gizmos.DrawCube(
					currentGrid.GridToWorldCenter(cell.Coordinate, worldOrigin),
					cellSize);
			}

			if (currentSeedLayout != null)
			{
				DrawSeedMarkers(currentSeedLayout, worldOrigin, thickness);
			}

			if (currentCorridorLayout != null)
			{
				DrawCorridors(currentCorridorLayout, worldOrigin, thickness);
			}

			if (currentDoorwaySimulation != null)
			{
				DrawDoorwayState(currentDoorwaySimulation, worldOrigin, thickness);
			}
			else if (currentRoomGrowthSimulation != null)
			{
				DrawRoomGrowthState(currentRoomGrowthSimulation, worldOrigin, thickness);
			}
			else if (currentRoomPlanningLayout != null)
			{
				DrawRoomPlanningState(currentRoomPlanningLayout, worldOrigin, thickness);
			}
			else if (currentGrowthSimulation != null)
			{
				DrawGrowthState(currentGrowthSimulation, worldOrigin, thickness);
			}
		}

		private static void DrawSeedMarkers(
			ClusterSeedLayout seedLayout,
			Vector3 worldOrigin,
			float gridThickness)
		{
			float cellSize = seedLayout.Grid.CellSize;
			float markerRadius = cellSize * 0.28f;
			float elevation = gridThickness * 0.5f + markerRadius;

			for (int i = 0; i < seedLayout.Clusters.Count; i++)
			{
				FloorCluster cluster = seedLayout.Clusters[i];
				Color clusterColor = ProceduralDebugPalette.GetClusterColor(cluster.Id);
				Vector3 markerPosition =
					seedLayout.Grid.GridToWorldCenter(cluster.SeedPosition, worldOrigin) + Vector3.up * elevation;

				Gizmos.color = clusterColor;
				Gizmos.DrawSphere(markerPosition, markerRadius);

				if (cluster.DirectionalStrength > 0f)
				{
					DrawDirectionArrow(markerPosition, cluster, cellSize, clusterColor);
				}
			}
		}

		private static void DrawDirectionArrow(
			Vector3 start,
			FloorCluster cluster,
			float cellSize,
			Color color)
		{
			Vector3 direction = new Vector3(
				cluster.PreferredDirection.x,
				0f,
				cluster.PreferredDirection.y).normalized;
			float length = cellSize * Mathf.Lerp(0.5f, 3f, cluster.DirectionalStrength);
			Vector3 end = start + direction * length;
			Vector3 perpendicular = new Vector3(-direction.z, 0f, direction.x);
			float headLength = Mathf.Min(length * 0.3f, cellSize * 0.55f);
			float headWidth = headLength * 0.5f;

			Gizmos.color = color;
			Gizmos.DrawLine(start, end);
			Gizmos.DrawLine(end, end - direction * headLength + perpendicular * headWidth);
			Gizmos.DrawLine(end, end - direction * headLength - perpendicular * headWidth);
		}

		private static void DrawCorridors(
			CorridorLayout corridorLayout,
			Vector3 worldOrigin,
			float gridThickness)
		{
			float cellSize = corridorLayout.Grid.CellSize;
			float elevation = gridThickness * 0.5f + cellSize * 0.12f;
			float startMarkerRadius = cellSize * 0.22f;

			for (int corridorIndex = 0; corridorIndex < corridorLayout.Corridors.Count; corridorIndex++)
			{
				FloorCorridor corridor = corridorLayout.Corridors[corridorIndex];
				Color corridorColor = ColorForId(corridor.Id, 0.72f, 0.82f, 1f);
				Gizmos.color = corridorColor;

				for (int pointIndex = 1; pointIndex < corridor.Centerline.Count; pointIndex++)
				{
					Vector3 previous = corridorLayout.Grid.GridToWorldCenter(
						corridor.Centerline[pointIndex - 1],
						worldOrigin) + Vector3.up * elevation;
					Vector3 current = corridorLayout.Grid.GridToWorldCenter(
						corridor.Centerline[pointIndex],
						worldOrigin) + Vector3.up * elevation;
					Gizmos.DrawLine(previous, current);
				}

				Vector3 start = corridorLayout.Grid.GridToWorldCenter(
					corridor.StartPosition,
					worldOrigin) + Vector3.up * elevation;
				Gizmos.DrawSphere(start, startMarkerRadius);
				DrawCorridorForwardArrow(start, corridor.ForwardDirection, cellSize, corridorColor);
			}
		}

		private static void DrawCorridorForwardArrow(
			Vector3 start,
			CardinalDirection forwardDirection,
			float cellSize,
			Color color)
		{
			Vector2Int gridDirection = CorridorGenerator.ToVector(forwardDirection);
			Vector3 direction = new Vector3(gridDirection.x, 0f, gridDirection.y);
			float length = cellSize * 1.5f;
			Vector3 end = start + direction * length;
			Vector3 perpendicular = new Vector3(-direction.z, 0f, direction.x);
			float headLength = cellSize * 0.4f;
			float headWidth = headLength * 0.5f;

			Gizmos.color = color;
			Gizmos.DrawLine(start, end);
			Gizmos.DrawLine(end, end - direction * headLength + perpendicular * headWidth);
			Gizmos.DrawLine(end, end - direction * headLength - perpendicular * headWidth);
		}

		private static void DrawGrowthState(
			ClusterGrowthSimulation simulation,
			Vector3 worldOrigin,
			float gridThickness)
		{
			float cellSize = simulation.Grid.CellSize;
			float markerRadius = cellSize * 0.18f;
			float markerElevation = gridThickness * 0.5f + markerRadius;
			for (int i = 0; i < simulation.Clusters.Count; i++)
			{
				FloorCluster cluster = simulation.Clusters[i];
				Gizmos.color = ProceduralDebugPalette.GetClusterColor(cluster.Id);
				Vector3 seedCenter = simulation.Grid.GridToWorldCenter(cluster.SeedPosition, worldOrigin);
				Gizmos.DrawSphere(seedCenter + Vector3.up * markerElevation, markerRadius);
			}

			ClusterExpansionPatch lastPatch = simulation.LastCommittedPatch;
			if (lastPatch == null)
			{
				return;
			}

			Gizmos.color = new Color(1f, 0.92f, 0.1f);
			Vector3 patchCellSize = new Vector3(cellSize * 0.94f, gridThickness * 3f, cellSize * 0.94f);
			for (int i = 0; i < lastPatch.AddedCells.Count; i++)
			{
				Vector3 center = simulation.Grid.GridToWorldCenter(lastPatch.AddedCells[i], worldOrigin);
				Gizmos.DrawWireCube(center + Vector3.up * gridThickness, patchCellSize);
			}
		}

		private static void DrawRoomPlanningState(
			RoomPlanningLayout layout,
			Vector3 worldOrigin,
			float gridThickness)
		{
			float cellSize = layout.Grid.CellSize;
			float markerRadius = cellSize * 0.26f;
			float elevation = gridThickness * 0.5f + markerRadius;
			Vector3 targetMarkerSize = new Vector3(
				cellSize * 0.58f,
				gridThickness * 2.5f,
				cellSize * 0.58f);

			for (int roomIndex = 0; roomIndex < layout.Rooms.Count; roomIndex++)
			{
				PlannedRoom room = layout.Rooms[roomIndex];
				Color roomColor = ProceduralDebugPalette.GetRoomColor(
					room.ClusterId,
					room.ShadeIndex);
				Vector3 center = layout.Grid.GridToWorldCenter(room.SeedPosition, worldOrigin);
				Vector3 markerPosition = center + Vector3.up * elevation;

				Gizmos.color = roomColor;
				Gizmos.DrawSphere(markerPosition, markerRadius);
				Gizmos.DrawWireCube(center + Vector3.up * gridThickness, targetMarkerSize);
			}
		}

		private static void DrawRoomGrowthState(
			RoomGrowthSimulation simulation,
			Vector3 worldOrigin,
			float gridThickness)
		{
			DrawRoomPlanningState(simulation.RoomPlanningLayout, worldOrigin, gridThickness);
			RoomExpansionPatch lastPatch = simulation.LastCommittedPatch;
			if (lastPatch == null)
			{
				return;
			}

			float cellSize = simulation.Grid.CellSize;
			Gizmos.color = lastPatch.IsCleanupClaim
				? new Color(1f, 0.55f, 0.08f)
				: new Color(1f, 0.95f, 0.16f);
			Vector3 patchCellSize = new Vector3(
				cellSize * 0.92f,
				gridThickness * 3.5f,
				cellSize * 0.92f);
			for (int cellIndex = 0; cellIndex < lastPatch.AddedCells.Count; cellIndex++)
			{
				Vector3 center = simulation.Grid.GridToWorldCenter(
					lastPatch.AddedCells[cellIndex],
					worldOrigin);
				Gizmos.DrawWireCube(center + Vector3.up * gridThickness, patchCellSize);
			}
		}

		private void DrawDoorwayState(
			DoorwayPlacementSimulation simulation,
			Vector3 worldOrigin,
			float gridThickness)
		{
			FloorGrid grid = simulation.Grid;
			float elevation = gridThickness * 3f;
			if (showPotentialDoorways)
			{
				Gizmos.color = new Color(0.15f, 0.75f, 1f, 0.38f);
				for (int segmentIndex = 0;
				     segmentIndex < simulation.Analysis.BoundarySegments.Count;
				     segmentIndex++)
				{
					SharedBoundarySegment segment = simulation.Analysis.BoundarySegments[segmentIndex];
					for (int edgeIndex = 0; edgeIndex < segment.Edges.Count; edgeIndex++)
					{
						DrawGridEdgeLine(grid, segment.Edges[edgeIndex].Edge, worldOrigin, elevation);
					}
				}

				if (previewMode == ProceduralPreviewMode.DoorwayAnalysis)
				{
					Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.55f);
					for (int candidateIndex = 0;
					     candidateIndex < simulation.Analysis.Candidates.Count;
					     candidateIndex++)
					{
						DoorwayCandidate candidate = simulation.Analysis.Candidates[candidateIndex];
						if (!simulation.IsCandidateAvailable(candidate.Id))
						{
							continue;
						}

						Vector3 midpoint = CalculateDoorwayMidpoint(
							grid,
							candidate,
							worldOrigin,
							elevation + gridThickness);
						Gizmos.DrawSphere(midpoint, grid.CellSize * 0.025f);
					}
				}
			}

			for (int doorwayIndex = 0; doorwayIndex < simulation.Doorways.Count; doorwayIndex++)
			{
				PlacedDoorway doorway = simulation.Doorways[doorwayIndex];
				Gizmos.color = GetDoorwayPurposeColor(doorway.Purpose);
				for (int edgeIndex = 0; edgeIndex < doorway.Candidate.Edges.Count; edgeIndex++)
				{
					DrawDoorwayOpening(
						grid,
						doorway.Candidate.Edges[edgeIndex].Edge,
						worldOrigin,
						elevation,
						gridThickness);
				}
			}

			if (showDoorwayConnectivityGraph)
			{
				DrawDoorwayGraph(simulation, worldOrigin, elevation + gridThickness * 2f);
			}

			if (showCorridorFrontage)
			{
				DrawCorridorFrontage(simulation, worldOrigin, elevation + gridThickness * 1.5f);
			}

			if (showInternalClusterConnectivity)
			{
				DrawInternalClusterConnectivity(simulation, worldOrigin, gridThickness);
			}

			if (highlightDoorwayDiagnostics)
			{
				DrawDoorwayDiagnosticRooms(simulation, worldOrigin, gridThickness);
			}
		}

		private static void DrawGridEdgeLine(
			FloorGrid grid,
			GridEdge edge,
			Vector3 worldOrigin,
			float elevation)
		{
			Vector3 start = GridLatticeToWorld(grid, edge.LowerLeft, worldOrigin, elevation);
			Vector2Int endCoordinate = edge.Orientation == BoundaryOrientation.Horizontal
				? edge.LowerLeft + Vector2Int.right
				: edge.LowerLeft + Vector2Int.up;
			Vector3 end = GridLatticeToWorld(grid, endCoordinate, worldOrigin, elevation);
			Gizmos.DrawLine(start, end);
		}

		private static void DrawDoorwayOpening(
			FloorGrid grid,
			GridEdge edge,
			Vector3 worldOrigin,
			float elevation,
			float gridThickness)
		{
			Vector3 start = GridLatticeToWorld(grid, edge.LowerLeft, worldOrigin, elevation);
			Vector2Int endCoordinate = edge.Orientation == BoundaryOrientation.Horizontal
				? edge.LowerLeft + Vector2Int.right
				: edge.LowerLeft + Vector2Int.up;
			Vector3 end = GridLatticeToWorld(grid, endCoordinate, worldOrigin, elevation);
			Vector3 center = (start + end) * 0.5f;
			Vector3 size = edge.Orientation == BoundaryOrientation.Horizontal
				? new Vector3(grid.CellSize * 0.92f, gridThickness * 5f, grid.CellSize * 0.09f)
				: new Vector3(grid.CellSize * 0.09f, gridThickness * 5f, grid.CellSize * 0.92f);
			Gizmos.DrawCube(center, size);
		}

		private static void DrawDoorwayGraph(
			DoorwayPlacementSimulation simulation,
			Vector3 worldOrigin,
			float elevation)
		{
			FloorGrid grid = simulation.Grid;
			Gizmos.color = new Color(0.25f, 0.65f, 1f, 0.45f);
			for (int componentIndex = 0;
			     componentIndex < simulation.Analysis.CorridorComponents.Count;
			     componentIndex++)
			{
				CorridorComponent component = simulation.Analysis.CorridorComponents[componentIndex];
				for (int cellIndex = 0; cellIndex < component.Cells.Count; cellIndex++)
				{
					Vector3 center = grid.GridToWorldCenter(component.Cells[cellIndex], worldOrigin);
					Gizmos.DrawWireCube(
						center + Vector3.up * elevation,
						new Vector3(grid.CellSize * 0.34f, grid.CellSize * 0.03f, grid.CellSize * 0.34f));
				}
			}

			Dictionary<int, Vector3> roomCenters = new Dictionary<int, Vector3>();
			for (int roomIndex = 0; roomIndex < simulation.RoomSubdivisionLayout.Rooms.Count; roomIndex++)
			{
				FloorRoom room = simulation.RoomSubdivisionLayout.Rooms[roomIndex];
				Vector3 center = CalculateRoomCenter(grid, room, worldOrigin) + Vector3.up * elevation;
				roomCenters.Add(room.Id, center);
				Gizmos.color = ProceduralDebugPalette.GetRoomColor(room.ClusterId, room.ShadeIndex);
				Gizmos.DrawSphere(center, grid.CellSize * 0.1f);
			}

			for (int doorwayIndex = 0; doorwayIndex < simulation.Doorways.Count; doorwayIndex++)
			{
				PlacedDoorway doorway = simulation.Doorways[doorwayIndex];
				Vector3 midpoint = CalculateDoorwayMidpoint(grid, doorway.Candidate, worldOrigin, elevation);
				Color linkColor = GetDoorwayPurposeColor(doorway.Purpose);
				linkColor.a = 0.75f;
				Gizmos.color = linkColor;
				DrawSpaceToDoorLink(grid, doorway.FirstSpace, doorway.Candidate, true, roomCenters, midpoint, worldOrigin, elevation);
				DrawSpaceToDoorLink(grid, doorway.SecondSpace, doorway.Candidate, false, roomCenters, midpoint, worldOrigin, elevation);
			}
		}

		private static void DrawSpaceToDoorLink(
			FloorGrid grid,
			NavigationSpace space,
			DoorwayCandidate candidate,
			bool firstSpace,
			IReadOnlyDictionary<int, Vector3> roomCenters,
			Vector3 doorwayMidpoint,
			Vector3 worldOrigin,
			float elevation)
		{
			if (space.Kind == NavigationSpaceKind.Room)
			{
				Gizmos.DrawLine(roomCenters[space.Id], doorwayMidpoint);
				return;
			}

			DoorwayEdge middleEdge = candidate.Edges[candidate.Edges.Count / 2];
			Vector2Int corridorCell = firstSpace ? middleEdge.FirstCell : middleEdge.SecondCell;
			Vector3 corridorCenter = grid.GridToWorldCenter(corridorCell, worldOrigin) + Vector3.up * elevation;
			Gizmos.DrawLine(doorwayMidpoint, corridorCenter);
		}

		private void DrawDoorwayDiagnosticRooms(
			DoorwayPlacementSimulation simulation,
			Vector3 worldOrigin,
			float gridThickness)
		{
			for (int roomIndex = 0; roomIndex < simulation.RoomSubdivisionLayout.Rooms.Count; roomIndex++)
			{
				FloorRoom room = simulation.RoomSubdivisionLayout.Rooms[roomIndex];
				int entranceCount = simulation.GetEntranceCount(room.Id);
				int neighborCount = simulation.GetDistinctNeighborCount(room.Id);
				bool belowMinimum = entranceCount < configuration.MinimumEntrancesPerRoom;
				if (!belowMinimum && neighborCount > 1)
				{
					continue;
				}

				Gizmos.color = belowMinimum
					? new Color(1f, 0.05f, 0.05f, 0.8f)
					: new Color(1f, 0.85f, 0.05f, 0.7f);
				for (int cellIndex = 0; cellIndex < room.OwnedCells.Count; cellIndex++)
				{
					Vector3 center = simulation.Grid.GridToWorldCenter(room.OwnedCells[cellIndex], worldOrigin);
					Gizmos.DrawWireCube(
						center + Vector3.up * gridThickness * 1.5f,
						new Vector3(
							simulation.Grid.CellSize * 0.84f,
							gridThickness * 3f,
							simulation.Grid.CellSize * 0.84f));
				}
			}
		}

		private static void DrawCorridorFrontage(
			DoorwayPlacementSimulation simulation,
			Vector3 worldOrigin,
			float elevation)
		{
			HashSet<GridEdge> usableEdges = new HashSet<GridEdge>();
			for (int candidateIndex = 0; candidateIndex < simulation.Analysis.Candidates.Count; candidateIndex++)
			{
				DoorwayCandidate candidate = simulation.Analysis.Candidates[candidateIndex];
				if (candidate.FirstSpace.Kind != NavigationSpaceKind.CorridorComponent &&
				    candidate.SecondSpace.Kind != NavigationSpaceKind.CorridorComponent)
				{
					continue;
				}

				for (int edgeIndex = 0; edgeIndex < candidate.Edges.Count; edgeIndex++)
				{
					usableEdges.Add(candidate.Edges[edgeIndex].Edge);
				}
			}

			for (int segmentIndex = 0; segmentIndex < simulation.Analysis.BoundarySegments.Count; segmentIndex++)
			{
				SharedBoundarySegment segment = simulation.Analysis.BoundarySegments[segmentIndex];
				if (segment.FirstSpace.Kind != NavigationSpaceKind.CorridorComponent &&
				    segment.SecondSpace.Kind != NavigationSpaceKind.CorridorComponent)
				{
					continue;
				}

				for (int edgeIndex = 0; edgeIndex < segment.Edges.Count; edgeIndex++)
				{
					GridEdge edge = segment.Edges[edgeIndex].Edge;
					Gizmos.color = usableEdges.Contains(edge)
						? new Color(0.1f, 1f, 0.65f, 0.9f)
						: new Color(0.1f, 0.45f, 1f, 0.55f);
					DrawGridEdgeLine(simulation.Grid, edge, worldOrigin, elevation);
				}
			}
		}

		private static void DrawInternalClusterConnectivity(
			DoorwayPlacementSimulation simulation,
			Vector3 worldOrigin,
			float gridThickness)
		{
			Dictionary<int, List<FloorRoom>> roomsByCluster = new Dictionary<int, List<FloorRoom>>();
			for (int roomIndex = 0; roomIndex < simulation.RoomSubdivisionLayout.Rooms.Count; roomIndex++)
			{
				FloorRoom room = simulation.RoomSubdivisionLayout.Rooms[roomIndex];
				List<FloorRoom> rooms;
				if (!roomsByCluster.TryGetValue(room.ClusterId, out rooms))
				{
					rooms = new List<FloorRoom>();
					roomsByCluster.Add(room.ClusterId, rooms);
				}
				rooms.Add(room);
			}

			foreach (KeyValuePair<int, List<FloorRoom>> clusterPair in roomsByCluster)
			{
				if (simulation.GetInternalComponentCount(clusterPair.Key) <= 1)
				{
					continue;
				}

				Dictionary<int, List<int>> adjacency = new Dictionary<int, List<int>>();
				for (int roomIndex = 0; roomIndex < clusterPair.Value.Count; roomIndex++)
				{
					adjacency.Add(clusterPair.Value[roomIndex].Id, new List<int>());
				}
				for (int doorwayIndex = 0; doorwayIndex < simulation.Doorways.Count; doorwayIndex++)
				{
					PlacedDoorway doorway = simulation.Doorways[doorwayIndex];
					if (doorway.FirstSpace.Kind != NavigationSpaceKind.Room ||
					    doorway.SecondSpace.Kind != NavigationSpaceKind.Room ||
					    !adjacency.ContainsKey(doorway.FirstSpace.Id) ||
					    !adjacency.ContainsKey(doorway.SecondSpace.Id))
					{
						continue;
					}
					adjacency[doorway.FirstSpace.Id].Add(doorway.SecondSpace.Id);
					adjacency[doorway.SecondSpace.Id].Add(doorway.FirstSpace.Id);
				}

				HashSet<int> visited = new HashSet<int>();
				int componentIndex = 0;
				for (int roomIndex = 0; roomIndex < clusterPair.Value.Count; roomIndex++)
				{
					FloorRoom startRoom = clusterPair.Value[roomIndex];
					if (!visited.Add(startRoom.Id)) continue;
					Queue<int> queue = new Queue<int>();
					queue.Enqueue(startRoom.Id);
					Color color = ColorForId(clusterPair.Key * 17 + componentIndex, 0.06f, 0.9f, 1f);
					while (queue.Count > 0)
					{
						int roomId = queue.Dequeue();
						FloorRoom room;
						if (!simulation.TryGetRoom(roomId, out room)) continue;
						Gizmos.color = color;
						for (int cellIndex = 0; cellIndex < room.OwnedCells.Count; cellIndex++)
						{
							Vector3 center = simulation.Grid.GridToWorldCenter(room.OwnedCells[cellIndex], worldOrigin);
							Gizmos.DrawWireCube(center + Vector3.up * gridThickness * 2f,
								new Vector3(simulation.Grid.CellSize * 0.72f, gridThickness * 4f, simulation.Grid.CellSize * 0.72f));
						}
						for (int neighborIndex = 0; neighborIndex < adjacency[roomId].Count; neighborIndex++)
						{
							int neighbor = adjacency[roomId][neighborIndex];
							if (visited.Add(neighbor)) queue.Enqueue(neighbor);
						}
					}
					componentIndex++;
				}
			}
		}

		private static Color GetDoorwayPurposeColor(DoorwayPurpose purpose)
		{
			switch (purpose)
			{
				case DoorwayPurpose.InternalClusterBackbone:
					return new Color(0.05f, 1f, 0.65f);
				case DoorwayPurpose.GlobalBackbone:
					return new Color(0.05f, 1f, 1f);
				case DoorwayPurpose.RequiredEntrance:
					return new Color(1f, 0.9f, 0.1f);
				case DoorwayPurpose.CorridorFrontage:
					return new Color(0.25f, 0.55f, 1f);
				case DoorwayPurpose.LongShortcut:
					return new Color(1f, 0.2f, 0.65f);
				default:
					return new Color(1f, 0.45f, 0.05f);
			}
		}

		private static Vector3 CalculateRoomCenter(
			FloorGrid grid,
			FloorRoom room,
			Vector3 worldOrigin)
		{
			Vector3 total = Vector3.zero;
			for (int cellIndex = 0; cellIndex < room.OwnedCells.Count; cellIndex++)
			{
				total += grid.GridToWorldCenter(room.OwnedCells[cellIndex], worldOrigin);
			}

			return total / Math.Max(1, room.OwnedCells.Count);
		}

		private static Vector3 CalculateDoorwayMidpoint(
			FloorGrid grid,
			DoorwayCandidate candidate,
			Vector3 worldOrigin,
			float elevation)
		{
			Vector3 total = Vector3.zero;
			for (int edgeIndex = 0; edgeIndex < candidate.Edges.Count; edgeIndex++)
			{
				GridEdge edge = candidate.Edges[edgeIndex].Edge;
				Vector3 start = GridLatticeToWorld(grid, edge.LowerLeft, worldOrigin, elevation);
				Vector2Int endCoordinate = edge.Orientation == BoundaryOrientation.Horizontal
					? edge.LowerLeft + Vector2Int.right
					: edge.LowerLeft + Vector2Int.up;
				Vector3 end = GridLatticeToWorld(grid, endCoordinate, worldOrigin, elevation);
				total += (start + end) * 0.5f;
			}

			return total / Math.Max(1, candidate.Edges.Count);
		}

		private static Vector3 GridLatticeToWorld(
			FloorGrid grid,
			Vector2Int lattice,
			Vector3 worldOrigin,
			float elevation)
		{
			return worldOrigin + new Vector3(
				lattice.x * grid.CellSize,
				elevation,
				lattice.y * grid.CellSize);
		}

		private void LogSeedLayout(ClusterSeedLayout layout)
		{
			SeedPlacementReport report = layout.Report;
			StringBuilder message = new StringBuilder();
			message.AppendLine("Cluster seed layout generated");
			message.Append("Requested: ").Append(report.RequestedCount)
				.Append(", placed: ").Append(report.PlacedCount)
				.Append(", shortfall: ").Append(report.Shortfall)
				.Append(", randomized candidates evaluated: ").Append(report.CandidatesEvaluated)
				.AppendLine();
			message.Append("Corner anchoring attempted: ").Append(report.CornerAnchoringAttempted)
				.Append(", anchors placed: ").Append(report.CornerAnchorsPlaced.Count)
				.AppendLine();
			if (report.AvailableComponentCount > 0)
			{
				message.Append("Available components: ").Append(report.AvailableComponentCount)
					.Append(", mandatory component seeds: ").Append(report.MandatoryComponentSeedCount)
					.Append(", separation overrides: ").Append(report.SeparationOverrideCount)
					.AppendLine();
			}
			if (report.CornerAnchorsPlaced.Count > 0)
			{
				message.Append("Corner anchor coordinates: ");
				for (int i = 0; i < report.CornerAnchorsPlaced.Count; i++)
				{
					if (i > 0)
					{
						message.Append(", ");
					}

					message.Append(report.CornerAnchorsPlaced[i]);
				}

				message.AppendLine();
			}

			for (int i = 0; i < layout.Clusters.Count; i++)
			{
				FloorCluster cluster = layout.Clusters[i];
				message.Append("Cluster ").Append(cluster.Id)
					.Append(" | seed ").Append(cluster.SeedPosition)
					.Append(" | target area ").Append(cluster.TargetArea)
					.Append(" | priority ").Append(cluster.GrowthPriority.ToString("0.###"))
					.Append(" | direction ").Append(cluster.PreferredDirection)
					.Append(" | direction strength ").Append(cluster.DirectionalStrength.ToString("0.###"))
					.Append(" | compactness ").Append(cluster.CompactnessPreference.ToString("0.###"))
					.AppendLine();
			}

			Debug.Log(message.ToString(), this);
		}

		private void LogCorridorLayout(CorridorLayout layout)
		{
			CorridorGenerationReport report = layout.Report;
			StringBuilder message = new StringBuilder();
			message.AppendLine("Corridor layout generated");
			message.Append("Requested: ").Append(report.RequestedCorridorCount)
				.Append(", generated: ").Append(report.GeneratedCorridorCount)
				.Append(", shortfall: ").Append(report.Shortfall)
				.Append(", reserved cells: ").Append(report.TotalReservedCells)
				.Append(", coverage: ").Append(report.CoveragePercentage.ToString("0.##")).Append('%')
				.Append(", overlapping cells: ").Append(report.OverlappingCorridorCells)
				.AppendLine();
			message.Append("Parallel clearance: ").Append(report.ParallelClearanceCells)
				.Append(" cells, parallel-conflict rejections: ")
				.Append(report.ParallelConflictRejectionCount)
				.AppendLine();
			message.Append("Longest straight run: ").Append(report.LongestStraightCenterlineRun)
				.Append(", longest perimeter-adjacent run: ").Append(report.LongestPerimeterAdjacentRun)
				.AppendLine();

			for (int i = 0; i < layout.Corridors.Count; i++)
			{
				FloorCorridor corridor = layout.Corridors[i];
				message.Append("Corridor ").Append(corridor.Id)
					.Append(" | start ").Append(corridor.StartPosition)
					.Append(" | direction ").Append(corridor.ForwardDirection)
					.Append(" | width ").Append(corridor.NominalWidth)
					.Append(" | length ").Append(corridor.LengthInSteps)
					.Append(" | lateral adjustments ").Append(corridor.LateralAdjustmentCount)
					.Append(" | drift reversals ").Append(corridor.DriftReversalCount)
					.Append(" | max lateral offset ").Append(corridor.MaximumLateralOffset)
					.Append(" | longest straight run ").Append(corridor.LongestStraightCenterlineRun)
					.Append(" | perimeter run ").Append(corridor.LongestPerimeterAdjacentRun)
					.Append(" | footprint cells ").Append(corridor.Footprint.Count)
					.AppendLine();
			}

			Debug.Log(message.ToString(), this);
		}

		private void LogGrowthInitialization(ClusterGrowthSimulation simulation)
		{
			StringBuilder message = new StringBuilder();
			message.AppendLine("Competitive cluster growth initialized");
			message.Append("Corridors: ").Append(simulation.Corridors.Count)
				.Append(", clusters: ").Append(simulation.Clusters.Count)
				.Append(", seed shortfall: ").Append(simulation.SeedPlacementReport.Shortfall)
				.Append(", available components: ").Append(simulation.SeedPlacementReport.AvailableComponentCount)
				.Append(", forced component seeds: ").Append(
					simulation.SeedPlacementReport.MandatoryComponentSeedCount)
				.Append(", separation overrides: ").Append(
					simulation.SeedPlacementReport.SeparationOverrideCount)
				.Append(", phase: ").Append(simulation.Phase)
				.AppendLine();
			AppendClusterGrowthStates(message, simulation.Clusters);
			Debug.Log(message.ToString(), this);
		}

		private void LogGrowthStep(ClusterGrowthSimulation simulation, bool expanded)
		{
			StringBuilder message = new StringBuilder();
			message.Append("Growth step | committed: ").Append(expanded)
				.Append(" | phase: ").Append(simulation.Phase)
				.Append(" | iterations: ").Append(simulation.GrowthIterations)
				.Append(" | successful expansions: ").Append(simulation.SuccessfulExpansions)
				.Append(" | cleanup claims: ").Append(simulation.CoverageCleanupClaims)
				.Append(" | remaining unclaimed: ").Append(simulation.RemainingUnclaimedCells)
				.Append(" | termination: ").Append(simulation.TerminationReason)
				.AppendLine();

			ClusterExpansionPatch patch = simulation.LastCommittedPatch;
			if (expanded && patch != null)
			{
				message.Append("Cluster ").Append(patch.ClusterId)
					.Append(" committed ").Append(patch.AddedCells.Count).Append(" cells")
					.Append(" | direction ").Append(patch.Direction)
					.Append(" | patch ").Append(patch.Width).Append('x').Append(patch.Depth)
					.Append(" | score ").Append(patch.TotalScore.ToString("0.###"))
					.Append(" | directional ").Append(patch.DirectionalComponent.ToString("0.###"))
					.Append(" | compactness ").Append(patch.CompactnessComponent.ToString("0.###"))
					.Append(" | boundary ").Append(patch.BoundaryComponent.ToString("0.###"))
					.AppendLine();
			}

			Debug.Log(message.ToString(), this);
		}

		private void LogGrowthPhaseTransition(
			ClusterGrowthPhase previousPhase,
			ClusterGrowthPhase currentPhase)
		{
			Debug.Log(
				$"Competitive cluster growth phase changed\nFrom: {previousPhase} | To: {currentPhase}",
				this);
		}

		private void LogCompetitiveGrowthLayout(CompetitiveGrowthLayout layout)
		{
			ClusterGrowthReport report = layout.GrowthReport;
			StringBuilder message = new StringBuilder();
			message.AppendLine("Competitive cluster growth complete");
			message.Append("Termination: ").Append(report.TerminationReason)
				.Append(" | phase: ").Append(report.Phase)
				.Append(" | iterations: ").Append(report.GrowthIterations)
				.Append(" | successful expansions: ").Append(report.SuccessfulExpansions)
				.Append(" | cleanup claims: ").Append(report.CoverageCleanupClaims)
				.Append(" | primary safety limit: ").Append(report.PrimaryGrowthSafetyLimitReached)
				.Append(" | rejected candidates: ").Append(report.Rejections.Total)
				.AppendLine();
			message.Append("Clusters: ").Append(report.ActualClusterCount).Append('/').Append(report.RequestedClusterCount)
				.Append(" | initial components: ").Append(report.InitialAvailableComponentSizes.Count)
				.Append(" | forced clusters: ").Append(report.ForcedComponentClusters)
				.Append(" | separation overrides: ").Append(report.SeparationOverrides)
				.Append(" | reached target: ").Append(report.ReachedTargetClusterCount)
				.Append(" | blocked: ").Append(report.BlockedClusterCount)
				.Append(" | safety-limited: ").Append(report.SafetyLimitClusterCount)
				.AppendLine();
			message.Append("Target overshoot: ").Append(report.TargetOvershootCells)
				.Append(" cells across ").Append(report.ClustersExceedingTarget).Append(" clusters")
				.AppendLine();
			message.Append("Initial available component sizes: ");
			if (report.InitialAvailableComponentSizes.Count == 0)
			{
				message.Append("none");
			}
			else
			{
				for (int i = 0; i < report.InitialAvailableComponentSizes.Count; i++)
				{
					if (i > 0)
					{
						message.Append(", ");
					}

					message.Append(report.InitialAvailableComponentSizes[i]);
				}
			}

			message.AppendLine();
			message.Append("Cluster coverage: ").Append(report.ClusterCoveragePercentage.ToString("0.##")).Append('%')
				.Append(" | corridor coverage: ").Append(report.CorridorCoveragePercentage.ToString("0.##")).Append('%')
				.Append(" | unclaimed: ").Append(report.UnclaimedCells)
				.Append(" (").Append(report.UnclaimedPercentage.ToString("0.##")).Append("%)")
				.AppendLine();
			message.Append("Unclaimed components: ").Append(report.UnclaimedComponentSizes.Count)
				.Append(", largest: ").Append(
					report.UnclaimedComponentSizes.Count > 0 ? report.UnclaimedComponentSizes[0] : 0)
				.Append(" | narrow residual cells: ").Append(report.NarrowResidualCells)
				.Append(" | longest exterior unclaimed run: ").Append(report.LongestUnclaimedExteriorRun)
				.AppendLine();
			message.Append("Rejections | bounds ").Append(report.Rejections.OutOfBounds)
				.Append(" | corridor ").Append(report.Rejections.Corridor)
				.Append(" | foreign cluster ").Append(report.Rejections.ForeignCluster)
				.Append(" | other occupied ").Append(report.Rejections.OtherOccupied)
				.Append(" | no territory ").Append(report.Rejections.NoNewTerritory)
				.Append(" | no contact ").Append(report.Rejections.NoExistingContact)
				.Append(" | duplicate ").Append(report.Rejections.Duplicate)
				.Append(" | invalidated ").Append(report.Rejections.CommitInvalidated)
				.AppendLine();
			AppendClusterGrowthStates(message, layout.Clusters);
			Debug.Log(message.ToString(), this);
		}

		private void LogRoomPlanningLayout(RoomPlanningLayout layout)
		{
			RoomPlanningReport report = layout.Report;
			StringBuilder message = new StringBuilder();
			message.AppendLine("Room planning complete");
			message.Append("Clusters: ").Append(report.TotalClusterCount)
				.Append(" | planned rooms: ").Append(report.TotalPlannedRoomCount)
				.Append(" | average rooms per cluster: ")
				.Append(report.AverageRoomsPerCluster.ToString("0.##"))
				.Append(" | single-room clusters: ").Append(report.SingleRoomClusterCount)
				.AppendLine();
			message.Append("Room area average: ").Append(report.AveragePlannedRoomArea.ToString("0.##"))
				.Append(" | range: ").Append(report.MinimumPlannedRoomArea)
				.Append('-').Append(report.MaximumPlannedRoomArea)
				.Append(" | warnings: ").Append(report.WarningCount)
				.Append(" | failures: ").Append(report.PlanningFailureCount)
				.AppendLine();

			for (int planIndex = 0; planIndex < layout.ClusterPlans.Count; planIndex++)
			{
				ClusterRoomPlan plan = layout.ClusterPlans[planIndex];
				int minimumArea = int.MaxValue;
				int maximumArea = 0;
				long totalArea = 0;
				for (int roomIndex = 0; roomIndex < plan.Rooms.Count; roomIndex++)
				{
					int area = plan.Rooms[roomIndex].TargetArea;
					minimumArea = Math.Min(minimumArea, area);
					maximumArea = Math.Max(maximumArea, area);
					totalArea += area;
				}

				message.Append("Cluster ").Append(plan.ClusterId)
					.Append(" | area ").Append(plan.ClusterArea)
					.Append(" | multiplier ").Append(plan.RoomSizeMultiplier.ToString("0.###"))
					.Append(" | rooms ").Append(plan.PlannedRoomCount)
					.Append(" | average target ")
					.Append((totalArea / (float)plan.PlannedRoomCount).ToString("0.##"))
					.Append(" | target range ").Append(minimumArea).Append('-').Append(maximumArea)
					.Append(" | preferred spacing ").Append(plan.PreferredSeedSpacing)
					.Append(" | minimum separation ").Append(plan.MinimumSeedSeparation)
					.Append(" | bounds ").Append(plan.Bounds)
					.Append(" | centroid ").Append(plan.Centroid)
					.AppendLine();

				for (int roomIndex = 0; roomIndex < plan.Rooms.Count; roomIndex++)
				{
					PlannedRoom room = plan.Rooms[roomIndex];
					message.Append("  Room ").Append(room.Id)
						.Append(" | seed ").Append(room.SeedPosition)
						.Append(" | target ").Append(room.TargetArea)
						.Append(" | shade ").Append(room.ShadeIndex)
						.AppendLine();
				}

				for (int warningIndex = 0; warningIndex < plan.Warnings.Count; warningIndex++)
				{
					message.Append("  Warning: ").Append(plan.Warnings[warningIndex]).AppendLine();
				}
			}

			Debug.Log(message.ToString(), this);
		}

		private void LogRoomGrowthInitialization(RoomGrowthSimulation simulation)
		{
			StringBuilder message = new StringBuilder();
			message.AppendLine("Competitive room growth initialized");
			message.Append("Clusters: ").Append(simulation.Clusters.Count)
				.Append(" | rooms: ").Append(simulation.Rooms.Count)
				.Append(" | current cluster: ").Append(simulation.CurrentClusterId)
				.Append(" | phase: ").Append(simulation.Phase)
				.AppendLine();
			for (int roomIndex = 0; roomIndex < simulation.Rooms.Count; roomIndex++)
			{
				FloorRoom room = simulation.Rooms[roomIndex];
				message.Append("Room ").Append(room.Id)
					.Append(" | cluster ").Append(room.ClusterId)
					.Append(" | seed ").Append(room.SeedPosition)
					.Append(" | area ").Append(room.CurrentArea).Append('/').Append(room.TargetArea)
					.Append(" | priority variation ").Append(room.PriorityVariation.ToString("0.###"))
					.Append(" | status ").Append(room.GrowthStatus)
					.AppendLine();
			}

			Debug.Log(message.ToString(), this);
		}

		private void LogRoomGrowthStep(RoomGrowthSimulation simulation, bool committed)
		{
			StringBuilder message = new StringBuilder();
			message.Append("Room growth step | committed: ").Append(committed)
				.Append(" | phase: ").Append(simulation.Phase)
				.Append(" | cluster: ").Append(simulation.CurrentClusterId)
				.Append(" | iterations: ").Append(simulation.OrdinaryGrowthIterations)
				.Append(" | expansions: ").Append(simulation.SuccessfulExpansions)
				.Append(" | cleanup claims: ").Append(simulation.CleanupClaims)
				.AppendLine();
			RoomExpansionPatch patch = simulation.LastCommittedPatch;
			if (committed && patch != null)
			{
				message.Append("Room ").Append(patch.RoomId)
					.Append(" | cluster ").Append(patch.ClusterId)
					.Append(" | added ").Append(patch.AddedCells.Count)
					.Append(" | patch ").Append(patch.Width).Append('x').Append(patch.Depth)
					.Append(" | cleanup ").Append(patch.IsCleanupClaim)
					.Append(" | score ").Append(patch.TotalScore.ToString("0.###"))
					.AppendLine();
			}

			if (simulation.HasFailed)
			{
				message.Append("Failure: ").Append(simulation.FailureReason).AppendLine();
			}

			Debug.Log(message.ToString(), this);
		}

		private void LogRoomGrowthPhaseTransition(
			RoomGrowthPhase previousPhase,
			RoomGrowthPhase currentPhase)
		{
			Debug.Log(
				$"Competitive room growth phase changed\nFrom: {previousPhase} | To: {currentPhase}",
				this);
		}

		private void LogRoomSubdivisionLayout(RoomSubdivisionLayout layout)
		{
			RoomGrowthReport report = layout.Report;
			StringBuilder message = new StringBuilder();
			message.AppendLine("Room subdivision report");
			message.Append("Phase: ").Append(report.Phase)
				.Append(" | complete: ").Append(report.IsComplete)
				.Append(" | iterations: ").Append(report.OrdinaryGrowthIterations)
				.Append(" | expansions: ").Append(report.SuccessfulExpansions)
				.Append(" | cleanup claims: ").Append(report.CleanupClaims)
				.Append(" | safety limit: ").Append(report.SafetyLimitReached)
				.Append(" | rejected candidates: ").Append(report.Rejections.Total)
				.AppendLine();
			if (!string.IsNullOrEmpty(report.FailureReason))
			{
				message.Append("Failure: ").Append(report.FailureReason).AppendLine();
			}

			message.Append("Shared room boundaries: ").Append(report.RoomBoundaries.Count)
				.Append(" | room-corridor boundaries: ").Append(report.CorridorBoundaries.Count)
				.AppendLine();
			for (int clusterIndex = 0; clusterIndex < report.ClusterMetrics.Count; clusterIndex++)
			{
				ClusterSubdivisionMetrics cluster = report.ClusterMetrics[clusterIndex];
				message.Append("Cluster ").Append(cluster.ClusterId)
					.Append(" | rooms ").Append(cluster.RoomCount)
					.Append(" | area ").Append(cluster.AssignedRoomArea).Append('/').Append(cluster.OriginalArea)
					.Append(" | cleanup ").Append(cluster.CleanupClaims)
					.Append(" | complete ").Append(cluster.CoverageComplete);
				if (!string.IsNullOrEmpty(cluster.FailureReason))
				{
					message.Append(" | failure ").Append(cluster.FailureReason);
				}

				message.AppendLine();
			}

			for (int roomIndex = 0; roomIndex < report.RoomMetrics.Count; roomIndex++)
			{
				RoomGrowthMetrics room = report.RoomMetrics[roomIndex];
				message.Append("Room ").Append(room.RoomId)
					.Append(" | cluster ").Append(room.ClusterId)
					.Append(" | area ").Append(room.ActualArea).Append('/').Append(room.TargetArea)
					.Append(" | delta ").Append(room.AreaDifference)
					.Append(" | expansions ").Append(room.SuccessfulExpansions)
					.Append(" | cleanup ").Append(room.CleanupClaims)
					.Append(" | bounds ").Append(room.Bounds.width).Append('x').Append(room.Bounds.height)
					.Append(" | connected ").Append(room.IsConnected)
					.Append(" | projections ").Append(room.OneCellProjectionCount)
					.Append(" | aspect ").Append(room.BoundingAspectRatio.ToString("0.##"))
					.Append(" | fill ").Append((room.BoundingFillRatio * 100f).ToString("0.##")).Append('%')
					.Append(" | status ").Append(room.Status)
					.AppendLine();
				for (int warningIndex = 0; warningIndex < room.Warnings.Count; warningIndex++)
				{
					message.Append("  Warning: ").Append(room.Warnings[warningIndex]).AppendLine();
				}
			}

			Debug.Log(message.ToString(), this);
		}

		private void LogDoorwayAnalysis(DoorwayAnalysis analysis)
		{
			StringBuilder message = new StringBuilder();
			int frontageRooms = 0;
			int usableFrontageEdges = 0;
			int corridorDoorCapacity = 0;
			for (int frontageIndex = 0; frontageIndex < analysis.RoomFrontages.Count; frontageIndex++)
			{
				RoomCorridorFrontage frontage = analysis.RoomFrontages[frontageIndex];
				if (frontage.CorridorAdjacentEdges > 0) frontageRooms++;
				usableFrontageEdges += frontage.UsableCorridorEdges;
				corridorDoorCapacity += frontage.MaximumNonconflictingDoorCapacity;
			}
			message.AppendLine("Doorway analysis initialized");
			message.Append("Rooms: ").Append(analysis.SourceLayout.Rooms.Count)
				.Append(" | corridor components: ").Append(analysis.CorridorComponents.Count)
				.Append(" | boundary segments: ").Append(analysis.BoundarySegments.Count)
				.Append(" | potential connections: ").Append(analysis.Connections.Count)
				.Append(" | physical candidates: ").Append(analysis.Candidates.Count)
				.AppendLine();
			message.Append("Width rejections: ").Append(analysis.WidthRejections)
				.Append(" | corner-clearance rejections: ").Append(analysis.CornerClearanceRejections);
			message.AppendLine()
				.Append("Corridor-frontage rooms: ").Append(frontageRooms)
				.Append(" | usable frontage edges: ").Append(usableFrontageEdges)
				.Append(" | nonconflicting corridor-door capacity: ").Append(corridorDoorCapacity);
			Debug.Log(message.ToString(), this);
		}

		private void LogDoorwayStep(
			DoorwayPlacementSimulation simulation,
			bool committed,
			DoorwayPlacementPhase previousPhase)
		{
			StringBuilder message = new StringBuilder();
			message.Append("Doorway step | committed: ").Append(committed)
				.Append(" | phase: ").Append(simulation.Phase)
				.Append(" | placed: ").Append(simulation.Doorways.Count)
				.Append(" | backbone: ").Append(simulation.BackboneDoorwaysPlaced)
				.Append(" | additional: ").Append(simulation.AdditionalConnectionsPlaced)
				.Append('/').Append(simulation.AdditionalConnectionBudget)
				.AppendLine();
			if (previousPhase != simulation.Phase)
			{
				message.Append("Phase transition: ").Append(previousPhase)
					.Append(" -> ").Append(simulation.Phase)
					.AppendLine();
			}

			PlacedDoorway doorway = simulation.LastPlacedDoorway;
			if (committed && doorway != null)
			{
				message.Append("Door ").Append(doorway.Id)
					.Append(" | ").Append(doorway.FirstSpace)
					.Append(" <-> ").Append(doorway.SecondSpace)
					.Append(" | purpose ").Append(doorway.Purpose)
					.Append(" | width ").Append(doorway.WidthCells)
					.Append(" | start ").Append(doorway.StartEdge)
					.Append(" | existing route ").Append(doorway.ExistingRouteLength)
					.Append(" | shortcut savings ").Append(doorway.ShortcutSavings);
			}

			Debug.Log(message.ToString(), this);
		}

		private void LogDoorwayLayout(DoorwayLayout layout, string title)
		{
			DoorwayGenerationReport report = layout.Report;
			StringBuilder message = new StringBuilder();
			message.AppendLine(title);
			message.Append("Phase: ").Append(report.Phase)
				.Append(" | status: ").Append(report.Status)
				.Append(" | rooms: ").Append(report.RoomCount)
				.Append(" | corridor components: ").Append(report.CorridorComponentCount)
				.AppendLine();
			message.Append("Segments: ").Append(report.BoundarySegmentCount)
				.Append(" | connections: ").Append(report.PotentialConnectionCount)
				.Append(" | candidates: ").Append(report.CandidateCount)
				.Append(" | regions initial/potential/connectivity/final: ")
				.Append(report.InitialRegionCount).Append('/')
				.Append(report.PotentialGraphRegionCount).Append('/')
				.Append(report.RegionsAfterConnectivity).Append('/')
				.Append(report.FinalRegionCount)
				.AppendLine();
			message.Append("Doorways: ").Append(report.TotalDoorways)
				.Append(" | internal backbone: ").Append(report.InternalBackboneDoorways)
				.Append(" | global backbone: ").Append(report.GlobalBackboneDoorways)
				.Append(" | required entrances: ").Append(report.RequiredEntranceDoorways)
				.Append(" | frontage: ").Append(report.FrontageDoorways)
				.Append(" | local loops: ").Append(report.LocalLoopDoorways)
				.Append(" (short ").Append(report.ShortLoopDoorways)
				.Append(", moderate ").Append(report.ModerateLoopDoorways).Append(')')
				.Append(" | long shortcuts: ").Append(report.LongShortcutDoorways)
				.Append(" | room-room: ").Append(report.RoomToRoomDoorways)
				.Append(" | room-corridor: ").Append(report.RoomToCorridorDoorways)
				.Append(" | cross-cluster: ").Append(report.CrossClusterDoorways)
				.AppendLine();
			message.Append("Entrance distribution 0/1/2/3+: ")
				.Append(report.RoomsWithZeroEntrances).Append('/')
				.Append(report.RoomsWithOneEntrance).Append('/')
				.Append(report.RoomsWithTwoEntrances).Append('/')
				.Append(report.RoomsWithThreeOrMoreEntrances)
				.Append(" | multiple sides: ").Append(report.RoomsWithMultipleEntranceSides)
				.Append(" | outside main component: ").Append(report.RoomsOutsideMainComponent)
				.AppendLine();
			message.Append("Hard requirements | rooms below minimum: ").Append(report.RoomsBelowMinimum)
				.Append(" | one distinct neighbor: ").Append(report.RoomsWithOneDistinctNeighbor)
				.Append(" | internally disconnected clusters: ").Append(report.InternallyDisconnectedClusters)
				.Append(" | frontage targets met: ").Append(report.RoomsMeetingCorridorPreference)
				.Append('/').Append(report.RoomsWithCorridorFrontage)
				.Append(" | relocations: ").Append(report.DoorwayRelocations)
				.AppendLine();
			message.Append("Additional budget: ").Append(report.AdditionalConnectionsPlaced)
				.Append('/').Append(report.AdditionalConnectionBudget)
				.Append(" | dynamic rejections: ").Append(report.Rejections.Total)
				.Append(" | width rejections: ").Append(report.WidthRejections)
				.Append(" | corner rejections: ").Append(report.CornerClearanceRejections)
				.AppendLine();
			message.Append("Constraint failures geometry/configuration/bounded-search: ")
				.Append(report.GeometryImpossibleFailures).Append('/')
				.Append(report.ConfigurationConflictFailures).Append('/')
				.Append(report.BoundedSearchFailures)
				.AppendLine();

			if (!string.IsNullOrEmpty(report.FailureReason))
			{
				message.Append("Failure: ").Append(report.FailureReason).AppendLine();
			}

			for (int warningIndex = 0; warningIndex < report.Warnings.Count; warningIndex++)
			{
				message.Append("Warning: ").Append(report.Warnings[warningIndex]).AppendLine();
			}

			for (int failureIndex = 0; failureIndex < report.ConstraintFailures.Count; failureIndex++)
			{
				DoorwayConstraintFailure failure = report.ConstraintFailures[failureIndex];
				message.Append("Constraint ").Append(failure.Kind)
					.Append(" | room ").Append(failure.RoomId)
					.Append(" | cluster ").Append(failure.ClusterId)
					.Append(" | ").Append(failure.Message)
					.AppendLine();
			}

			for (int clusterIndex = 0; clusterIndex < report.ClusterMetrics.Count; clusterIndex++)
			{
				ClusterDoorwayMetrics cluster = report.ClusterMetrics[clusterIndex];
				message.Append("Cluster ").Append(cluster.ClusterId)
					.Append(" | rooms ").Append(cluster.RoomCount)
					.Append(" | internal components ").Append(cluster.InternalComponentCount)
					.Append(" | internal doors ").Append(cluster.InternalDoorways)
					.Append(" | cross-cluster doors ").Append(cluster.CrossClusterDoorways)
					.Append(" | corridor doors ").Append(cluster.CorridorDoorways)
					.Append(" | rooms below minimum ").Append(cluster.RoomsBelowMinimum)
					.AppendLine();
			}

			for (int roomIndex = 0; roomIndex < report.RoomMetrics.Count; roomIndex++)
			{
				RoomDoorwayMetrics room = report.RoomMetrics[roomIndex];
				message.Append("Room ").Append(room.RoomId)
					.Append(" | cluster ").Append(room.ClusterId)
					.Append(" | doors ").Append(room.DoorwayCount)
					.Append(" | neighbors ").Append(room.DistinctNeighbors.Count)
					.Append(" | sides ");
				for (int sideIndex = 0; sideIndex < room.DoorwaySides.Count; sideIndex++)
				{
					if (sideIndex > 0) message.Append(',');
					message.Append(room.DoorwaySides[sideIndex]);
				}
				message.Append(" | internal/cross/corridor ")
					.Append(room.InternalRoomConnections).Append('/')
					.Append(room.CrossClusterConnections).Append('/')
					.Append(room.CorridorConnections)
					.Append(" | minimum/target deficit ")
					.Append(room.MinimumEntranceDeficit).Append('/')
					.Append(room.TargetEntranceDeficit)
					.Append(" | remaining capacity ").Append(room.RemainingPhysicalDoorCapacity)
					.Append(" | corridor frontage ").Append(room.CorridorFrontageEdges)
					.Append('/').Append(room.TotalPerimeterEdges)
					.Append(" (").Append((room.CorridorFrontageProportion * 100f).ToString("0.#")).Append("%)")
					.Append(" | usable ").Append(room.UsableCorridorFrontageEdges)
					.Append(" | corridor target ").Append(room.CorridorConnections).Append('/').Append(room.DesiredCorridorDoors)
					.AppendLine();
				for (int warningIndex = 0; warningIndex < room.Warnings.Count; warningIndex++)
				{
					message.Append("  Warning: ").Append(room.Warnings[warningIndex]).AppendLine();
				}
			}

			for (int doorwayIndex = 0; doorwayIndex < report.DoorwayMetrics.Count; doorwayIndex++)
			{
				DoorwayPlacementMetrics doorway = report.DoorwayMetrics[doorwayIndex];
				message.Append("Door ").Append(doorway.DoorwayId)
					.Append(" | candidate ").Append(doorway.CandidateId)
					.Append(" | ").Append(doorway.FirstSpace)
					.Append(" <-> ").Append(doorway.SecondSpace)
					.Append(" | purpose ").Append(doorway.Purpose)
					.Append(" | width ").Append(doorway.WidthCells)
					.Append(" | prior route ").Append(doorway.ExistingRouteLength)
					.Append(" | savings ").Append(doorway.ShortcutSavings)
					.AppendLine();
			}

			Debug.Log(message.ToString(), this);
		}

		private static void AppendClusterGrowthStates(
			StringBuilder message,
			IReadOnlyList<FloorCluster> clusters)
		{
			for (int i = 0; i < clusters.Count; i++)
			{
				FloorCluster cluster = clusters[i];
				message.Append("Cluster ").Append(cluster.Id)
					.Append(" | area ").Append(cluster.CurrentArea).Append('/').Append(cluster.TargetArea)
					.Append(" | expansions ").Append(cluster.SuccessfulExpansions)
					.Append(" | cleanup claims ").Append(cluster.CoverageClaims)
					.Append(" | priority ").Append(cluster.GrowthPriority.ToString("0.###"))
					.Append(" | direction ").Append(cluster.PreferredDirection)
					.Append(" | directional strength ").Append(cluster.DirectionalStrength.ToString("0.###"))
					.Append(" | compactness ").Append(cluster.CompactnessPreference.ToString("0.###"))
					.Append(" | status ").Append(cluster.GrowthStatus)
					.AppendLine();
			}
		}

		private Color GetCellColor(GridCell cell)
		{
			switch (cell.Type)
			{
				case CellType.Unclaimed:
					return new Color(0.16f, 0.16f, 0.16f);

				case CellType.Cluster:
					return ProceduralDebugPalette.GetClusterColor(cell.ClusterId);

				case CellType.Corridor:
					return new Color(0.72f, 0.72f, 0.72f);

				case CellType.Room:
					FloorRoom room;
					if (currentDoorwaySimulation != null &&
					    currentDoorwaySimulation.TryGetRoom(cell.RoomId, out room))
					{
						return ProceduralDebugPalette.GetRoomColor(room.ClusterId, room.ShadeIndex);
					}

					if (currentRoomGrowthSimulation != null &&
					    currentRoomGrowthSimulation.TryGetRoom(cell.RoomId, out room))
					{
						return ProceduralDebugPalette.GetRoomColor(room.ClusterId, room.ShadeIndex);
					}

					return ColorForId(cell.RoomId, 0.48f, 0.55f, 1f);

				case CellType.Void:
					return new Color(0.025f, 0.025f, 0.025f);

				default:
					return Color.magenta;
			}
		}

		private static Color ColorForId(int id, float hueOffset, float saturation, float value)
		{
			const float GoldenRatioConjugate = 0.61803398875f;
			float hue = Mathf.Repeat(hueOffset + id * GoldenRatioConjugate, 1f);
			return Color.HSVToRGB(hue, saturation, value);
		}

	}
}
