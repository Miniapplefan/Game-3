using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	public sealed class SeedPlacementReport
	{
		private readonly ReadOnlyCollection<Vector2Int> cornerAnchorsPlaced;
		private readonly ReadOnlyCollection<int> availableComponentSizes;

		public int RequestedCount { get; }
		public int PlacedCount { get; }
		public int Shortfall => Math.Max(0, RequestedCount - PlacedCount);
		public int CandidatesEvaluated { get; }
		public bool CornerAnchoringAttempted { get; }
		public IReadOnlyList<Vector2Int> CornerAnchorsPlaced => cornerAnchorsPlaced;
		public int AvailableComponentCount => availableComponentSizes.Count;
		public IReadOnlyList<int> AvailableComponentSizes => availableComponentSizes;
		public int MandatoryComponentSeedCount { get; }
		public int SeparationOverrideCount { get; }
		public bool IsComplete => PlacedCount >= RequestedCount;

		internal SeedPlacementReport(
			int requestedCount,
			int placedCount,
			int candidatesEvaluated,
			bool cornerAnchoringAttempted,
			IList<Vector2Int> cornerAnchorsPlaced,
			IList<int> availableComponentSizes,
			int mandatoryComponentSeedCount,
			int separationOverrideCount)
		{
			RequestedCount = requestedCount;
			PlacedCount = placedCount;
			CandidatesEvaluated = candidatesEvaluated;
			CornerAnchoringAttempted = cornerAnchoringAttempted;
			this.cornerAnchorsPlaced = new List<Vector2Int>(cornerAnchorsPlaced).AsReadOnly();
			this.availableComponentSizes = new List<int>(availableComponentSizes).AsReadOnly();
			MandatoryComponentSeedCount = mandatoryComponentSeedCount;
			SeparationOverrideCount = separationOverrideCount;
		}
	}
}
