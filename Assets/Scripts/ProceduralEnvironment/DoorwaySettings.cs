using System;

namespace Game3.ProceduralEnvironment
{
	internal sealed class DoorwaySettings
	{
		public int PreferredWidth { get; }
		public int MinimumWidth { get; }
		public int MinimumCornerClearance { get; }
		public int MinimumSpacing { get; }
		public int MinimumEntrancesPerRoom { get; }
		public int TargetEntrancesPerRoom { get; }
		public int MaximumEntrancesPerRoom { get; }
		public float AdditionalConnectionProbability { get; }
		public float CorridorFrontageInfluence { get; }
		public int MaximumPreferredCorridorDoorsPerRoom { get; }

		public DoorwaySettings(FloorGenerationConfig configuration)
		{
			if (configuration == null)
			{
				throw new ArgumentNullException(nameof(configuration));
			}

			PreferredWidth = configuration.PreferredDoorwayWidth;
			MinimumWidth = configuration.MinimumDoorwayWidth;
			MinimumCornerClearance = configuration.MinimumDoorwayCornerClearance;
			MinimumSpacing = configuration.MinimumDoorwaySpacing;
			MinimumEntrancesPerRoom = configuration.MinimumEntrancesPerRoom;
			TargetEntrancesPerRoom = configuration.TargetEntrancesPerRoom;
			MaximumEntrancesPerRoom = configuration.MaximumEntrancesPerRoom;
			AdditionalConnectionProbability = configuration.AdditionalDoorwayConnectionProbability;
			CorridorFrontageInfluence = configuration.CorridorFrontageInfluence;
			MaximumPreferredCorridorDoorsPerRoom = configuration.MaximumPreferredCorridorDoorsPerRoom;
		}
	}
}
