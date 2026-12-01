using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Game3.ProceduralEnvironment
{
	public sealed class CompetitiveGrowthLayout
	{
		private readonly ReadOnlyCollection<FloorCorridor> corridors;
		private readonly ReadOnlyCollection<FloorCluster> clusters;

		public FloorGrid Grid { get; }
		public IReadOnlyList<FloorCorridor> Corridors => corridors;
		public IReadOnlyList<FloorCluster> Clusters => clusters;
		public CorridorGenerationReport CorridorReport { get; }
		public SeedPlacementReport SeedPlacementReport { get; }
		public ClusterGrowthReport GrowthReport { get; }

		internal CompetitiveGrowthLayout(
			FloorGrid grid,
			IList<FloorCorridor> corridors,
			IList<FloorCluster> clusters,
			CorridorGenerationReport corridorReport,
			SeedPlacementReport seedPlacementReport,
			ClusterGrowthReport growthReport)
		{
			Grid = grid ?? throw new ArgumentNullException(nameof(grid));
			CorridorReport = corridorReport ?? throw new ArgumentNullException(nameof(corridorReport));
			SeedPlacementReport = seedPlacementReport ?? throw new ArgumentNullException(nameof(seedPlacementReport));
			GrowthReport = growthReport ?? throw new ArgumentNullException(nameof(growthReport));
			this.corridors = new List<FloorCorridor>(corridors).AsReadOnly();
			this.clusters = new List<FloorCluster>(clusters).AsReadOnly();
		}
	}
}
