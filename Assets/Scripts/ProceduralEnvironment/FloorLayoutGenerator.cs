using System;
using Random = System.Random;

namespace Game3.ProceduralEnvironment
{
	/// <summary>
	/// Production entry point for floor layout generation. Later milestones can add
	/// generation stages here without coupling them to the debug demonstration.
	/// </summary>
	public static class FloorLayoutGenerator
	{
		private const int ClusterSeedStageSalt = unchecked((int)0x6A09E667);
		private const int ClusterGrowthStageSalt = unchecked((int)0xBB67AE85);
		private const int RoomPlanningStageSalt = unchecked((int)0x3C6EF372);
		private const int RoomGrowthStageSalt = unchecked((int)0xA54FF53A);
		private const int DoorwayStageSalt = unchecked((int)0x510E527F);

		public static FloorGrid Create(FloorGenerationConfig configuration)
		{
			if (configuration == null)
			{
				throw new ArgumentNullException(nameof(configuration));
			}

			configuration.Validate();

			return new FloorGrid(
				configuration.GridWidth,
				configuration.GridHeight,
				configuration.CellSize);
		}

		public static ClusterSeedLayout CreateClusterSeedLayout(FloorGenerationConfig configuration)
		{
			FloorGrid grid = Create(configuration);
			Random random = new Random(configuration.RandomSeed);
			return ClusterSeeder.Seed(grid, configuration, random);
		}

		public static CorridorLayout CreateCorridorLayout(FloorGenerationConfig configuration)
		{
			FloorGrid grid = Create(configuration);
			Random random = new Random(configuration.RandomSeed);
			return CorridorGenerator.Generate(grid, configuration, random);
		}

		public static ClusterGrowthSimulation InitializeCompetitiveGrowth(
			FloorGenerationConfig configuration)
		{
			FloorGrid grid = Create(configuration);
			Random corridorRandom = new Random(configuration.RandomSeed);
			CorridorLayout corridorLayout = CorridorGenerator.Generate(grid, configuration, corridorRandom);

			Random clusterSeedRandom = new Random(DeriveStageSeed(
				configuration.RandomSeed,
				ClusterSeedStageSalt));
			ClusterSeedLayout seedLayout = ClusterSeeder.SeedIntoAvailableCells(
				grid,
				configuration,
				clusterSeedRandom);

			Random growthRandom = new Random(DeriveStageSeed(
				configuration.RandomSeed,
				ClusterGrowthStageSalt));
			return new ClusterGrowthSimulation(
				grid,
				corridorLayout.Corridors,
				seedLayout.Clusters,
				corridorLayout.Report,
				seedLayout.Report,
				configuration,
				growthRandom);
		}

		public static CompetitiveGrowthLayout CreateCompetitiveGrowthLayout(
			FloorGenerationConfig configuration)
		{
			ClusterGrowthSimulation simulation = InitializeCompetitiveGrowth(configuration);
			simulation.RunToCompletion();
			return simulation.CreateLayout();
		}

		public static RoomPlanningLayout CreateRoomPlanningLayout(
			FloorGenerationConfig configuration)
		{
			CompetitiveGrowthLayout growthLayout = CreateCompetitiveGrowthLayout(configuration);
			return CreateRoomPlanningLayout(growthLayout, configuration);
		}

		public static RoomPlanningLayout CreateRoomPlanningLayout(
			CompetitiveGrowthLayout completedLayout,
			FloorGenerationConfig configuration)
		{
			if (completedLayout == null)
			{
				throw new ArgumentNullException(nameof(completedLayout));
			}

			if (configuration == null)
			{
				throw new ArgumentNullException(nameof(configuration));
			}

			configuration.Validate();
			Random roomRandom = new Random(DeriveStageSeed(
				configuration.RandomSeed,
				RoomPlanningStageSalt));
			return RoomPlanner.Plan(completedLayout, configuration, roomRandom);
		}

		public static RoomGrowthSimulation InitializeRoomGrowth(
			FloorGenerationConfig configuration)
		{
			RoomPlanningLayout roomPlanningLayout = CreateRoomPlanningLayout(configuration);
			return InitializeRoomGrowth(roomPlanningLayout, configuration);
		}

		public static RoomGrowthSimulation InitializeRoomGrowth(
			RoomPlanningLayout roomPlanningLayout,
			FloorGenerationConfig configuration)
		{
			if (roomPlanningLayout == null)
			{
				throw new ArgumentNullException(nameof(roomPlanningLayout));
			}

			if (configuration == null)
			{
				throw new ArgumentNullException(nameof(configuration));
			}

			configuration.Validate();
			int roomGrowthSeed = DeriveStageSeed(configuration.RandomSeed, RoomGrowthStageSalt);
			return new RoomGrowthSimulation(roomPlanningLayout, configuration, roomGrowthSeed);
		}

		public static RoomSubdivisionLayout CreateRoomSubdivisionLayout(
			FloorGenerationConfig configuration)
		{
			RoomGrowthSimulation simulation = InitializeRoomGrowth(configuration);
			simulation.RunToCompletion();
			return simulation.CreateLayout();
		}

		public static RoomSubdivisionLayout CreateRoomSubdivisionLayout(
			RoomPlanningLayout roomPlanningLayout,
			FloorGenerationConfig configuration)
		{
			RoomGrowthSimulation simulation = InitializeRoomGrowth(roomPlanningLayout, configuration);
			simulation.RunToCompletion();
			return simulation.CreateLayout();
		}

		public static DoorwayAnalysis AnalyzeDoorways(FloorGenerationConfig configuration)
		{
			RoomSubdivisionLayout roomLayout = CreateRoomSubdivisionLayout(configuration);
			return AnalyzeDoorways(roomLayout, configuration);
		}

		public static DoorwayAnalysis AnalyzeDoorways(
			RoomSubdivisionLayout roomLayout,
			FloorGenerationConfig configuration)
		{
			if (roomLayout == null)
			{
				throw new ArgumentNullException(nameof(roomLayout));
			}

			if (configuration == null)
			{
				throw new ArgumentNullException(nameof(configuration));
			}

			configuration.Validate();
			return DoorwayAnalyzer.Analyze(roomLayout, configuration);
		}

		public static DoorwayPlacementSimulation InitializeDoorwayPlacement(
			FloorGenerationConfig configuration)
		{
			RoomSubdivisionLayout roomLayout = CreateRoomSubdivisionLayout(configuration);
			return InitializeDoorwayPlacement(roomLayout, configuration);
		}

		public static DoorwayPlacementSimulation InitializeDoorwayPlacement(
			RoomSubdivisionLayout roomLayout,
			FloorGenerationConfig configuration)
		{
			DoorwayAnalysis analysis = AnalyzeDoorways(roomLayout, configuration);
			int doorwaySeed = DeriveStageSeed(configuration.DoorwayRandomSeed, DoorwayStageSalt);
			return new DoorwayPlacementSimulation(analysis, configuration, doorwaySeed);
		}

		public static DoorwayLayout CreateDoorwayLayout(FloorGenerationConfig configuration)
		{
			DoorwayPlacementSimulation simulation = InitializeDoorwayPlacement(configuration);
			simulation.RunToCompletion();
			return simulation.CreateLayout();
		}

		public static DoorwayLayout CreateDoorwayLayout(
			RoomSubdivisionLayout roomLayout,
			FloorGenerationConfig configuration)
		{
			DoorwayPlacementSimulation simulation = InitializeDoorwayPlacement(
				roomLayout,
				configuration);
			simulation.RunToCompletion();
			return simulation.CreateLayout();
		}

		private static int DeriveStageSeed(int baseSeed, int stageSalt)
		{
			unchecked
			{
				uint value = (uint)(baseSeed ^ stageSalt);
				value ^= value >> 16;
				value *= 0x7FEB352Du;
				value ^= value >> 15;
				value *= 0x846CA68Bu;
				value ^= value >> 16;
				return (int)value;
			}
		}
	}
}
