using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Game3.ProceduralEnvironment
{
	public sealed class CorridorLayout
	{
		private readonly ReadOnlyCollection<FloorCorridor> corridors;

		public FloorGrid Grid { get; }
		public IReadOnlyList<FloorCorridor> Corridors => corridors;
		public CorridorGenerationReport Report { get; }

		internal CorridorLayout(
			FloorGrid grid,
			IList<FloorCorridor> corridors,
			CorridorGenerationReport report)
		{
			Grid = grid ?? throw new ArgumentNullException(nameof(grid));
			Report = report ?? throw new ArgumentNullException(nameof(report));
			this.corridors = new List<FloorCorridor>(corridors).AsReadOnly();
		}
	}
}
