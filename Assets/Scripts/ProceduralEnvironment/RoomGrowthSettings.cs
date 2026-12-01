namespace Game3.ProceduralEnvironment
{
	internal sealed class RoomGrowthSettings
	{
		public int MinimumPatchWidth { get; }
		public int MaximumPatchWidth { get; }
		public int MinimumPatchDepth { get; }
		public int MaximumPatchDepth { get; }
		public int MaximumIterations { get; }
		public int MinimumRoomArea { get; }
		public int MaximumRoomArea { get; }

		public RoomGrowthSettings(FloorGenerationConfig configuration)
		{
			MinimumPatchWidth = configuration.MinimumRoomGrowthPatchWidth;
			MaximumPatchWidth = configuration.MaximumRoomGrowthPatchWidth;
			MinimumPatchDepth = configuration.MinimumRoomGrowthPatchDepth;
			MaximumPatchDepth = configuration.MaximumRoomGrowthPatchDepth;
			MaximumIterations = configuration.MaximumRoomGrowthIterations;
			MinimumRoomArea = configuration.MinimumRoomArea;
			MaximumRoomArea = configuration.MaximumRoomArea;
		}
	}
}
