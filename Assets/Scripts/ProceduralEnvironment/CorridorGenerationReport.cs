namespace Game3.ProceduralEnvironment
{
	public sealed class CorridorGenerationReport
	{
		public int RequestedCorridorCount { get; }
		public int GeneratedCorridorCount { get; }
		public int Shortfall => RequestedCorridorCount - GeneratedCorridorCount;
		public int TotalReservedCells { get; }
		public float CoveragePercentage { get; }
		public int OverlappingCorridorCells { get; }
		public int ParallelClearanceCells { get; }
		public int ParallelConflictRejectionCount { get; }
		public int LongestStraightCenterlineRun { get; }
		public int LongestPerimeterAdjacentRun { get; }
		public bool IsComplete => GeneratedCorridorCount == RequestedCorridorCount;

		internal CorridorGenerationReport(
			int requestedCorridorCount,
			int generatedCorridorCount,
			int totalReservedCells,
			float coveragePercentage,
			int overlappingCorridorCells,
			int parallelClearanceCells,
			int parallelConflictRejectionCount,
			int longestStraightCenterlineRun,
			int longestPerimeterAdjacentRun)
		{
			RequestedCorridorCount = requestedCorridorCount;
			GeneratedCorridorCount = generatedCorridorCount;
			TotalReservedCells = totalReservedCells;
			CoveragePercentage = coveragePercentage;
			OverlappingCorridorCells = overlappingCorridorCells;
			ParallelClearanceCells = parallelClearanceCells;
			ParallelConflictRejectionCount = parallelConflictRejectionCount;
			LongestStraightCenterlineRun = longestStraightCenterlineRun;
			LongestPerimeterAdjacentRun = longestPerimeterAdjacentRun;
		}
	}
}
