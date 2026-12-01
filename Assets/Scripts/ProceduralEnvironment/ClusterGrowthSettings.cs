namespace Game3.ProceduralEnvironment
{
	internal sealed class ClusterGrowthSettings
	{
		public int MinimumPatchWidth { get; }
		public int MaximumPatchWidth { get; }
		public int MinimumPatchDepth { get; }
		public int MaximumPatchDepth { get; }
		public float BoundaryAttractionStrength { get; }
		public int MaximumIterations { get; }

		public ClusterGrowthSettings(FloorGenerationConfig configuration)
		{
			MinimumPatchWidth = configuration.MinimumGrowthPatchWidth;
			MaximumPatchWidth = configuration.MaximumGrowthPatchWidth;
			MinimumPatchDepth = configuration.MinimumGrowthPatchDepth;
			MaximumPatchDepth = configuration.MaximumGrowthPatchDepth;
			BoundaryAttractionStrength = configuration.BoundaryAttractionStrength;
			MaximumIterations = configuration.MaximumGrowthIterations;
		}
	}
}
