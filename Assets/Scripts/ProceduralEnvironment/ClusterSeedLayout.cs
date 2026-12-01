using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Game3.ProceduralEnvironment
{
	public sealed class ClusterSeedLayout
	{
		private readonly ReadOnlyCollection<FloorCluster> clusters;

		public FloorGrid Grid { get; }
		public IReadOnlyList<FloorCluster> Clusters => clusters;
		public SeedPlacementReport Report { get; }

		internal ClusterSeedLayout(
			FloorGrid grid,
			IList<FloorCluster> clusters,
			SeedPlacementReport report)
		{
			Grid = grid ?? throw new ArgumentNullException(nameof(grid));
			Report = report ?? throw new ArgumentNullException(nameof(report));
			this.clusters = new List<FloorCluster>(clusters).AsReadOnly();
		}
	}
}
