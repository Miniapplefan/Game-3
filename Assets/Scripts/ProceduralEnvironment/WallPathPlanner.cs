using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	internal sealed class WallPathPlanningResult
	{
		public List<WallPathSection> Paths { get; } = new List<WallPathSection>();
		public int CandidateCount { get; set; }
		public int AcceptedCount { get; set; }
		public int SmoothedSourceEdgeCount { get; set; }
		public int DeviationRejectionCount { get; set; }
		public int ClearanceRejectionCount { get; set; }
		public int SelectionRejectionCount { get; set; }
		public int OverlapRejectionCount { get; set; }
	}

	internal static class WallPathPlanner
	{
		public static WallPathPlanningResult Create(
			IReadOnlyList<WallBoundaryEdge> boundaries,
			IReadOnlyList<MergedWallSection> lintels,
			GrayboxGeometryParameters settings)
		{
			WallPathPlanningResult result = new WallPathPlanningResult();
			List<TracedPath> tracedPaths = TraceSolidPaths(boundaries);
			for (int i = 0; i < tracedPaths.Count; i++)
				result.Paths.Add(CreatePathSection(tracedPaths[i], boundaries, settings, result));

			AppendLintelPaths(boundaries, lintels, result.Paths);
			result.Paths.Sort(ComparePaths);
			return result;
		}

		private static List<TracedPath> TraceSolidPaths(IReadOnlyList<WallBoundaryEdge> boundaries)
		{
			Dictionary<BoundaryInterfaceKey, List<WallBoundaryEdge>> groups =
				new Dictionary<BoundaryInterfaceKey, List<WallBoundaryEdge>>();
			for (int i = 0; i < boundaries.Count; i++)
			{
				WallBoundaryEdge boundary = boundaries[i];
				if (boundary.IsDoorwayOpening) continue;
				BoundaryInterfaceKey key = new BoundaryInterfaceKey(boundary);
				List<WallBoundaryEdge> edges;
				if (!groups.TryGetValue(key, out edges))
				{
					edges = new List<WallBoundaryEdge>();
					groups.Add(key, edges);
				}
				edges.Add(boundary);
			}

			List<BoundaryInterfaceKey> orderedKeys = new List<BoundaryInterfaceKey>(groups.Keys);
			orderedKeys.Sort(CompareInterfaceKeys);
			List<TracedPath> paths = new List<TracedPath>();
			for (int keyIndex = 0; keyIndex < orderedKeys.Count; keyIndex++)
				TraceGroup(orderedKeys[keyIndex], groups[orderedKeys[keyIndex]], paths);
			return paths;
		}

		private static void TraceGroup(
			BoundaryInterfaceKey key,
			List<WallBoundaryEdge> edges,
			ICollection<TracedPath> output)
		{
			edges.Sort((a, b) => CompareEdges(a.Edge, b.Edge));
			Dictionary<Vector2Int, List<int>> adjacency = new Dictionary<Vector2Int, List<int>>();
			for (int i = 0; i < edges.Count; i++)
			{
				AddAdjacentEdge(adjacency, EdgeStart(edges[i].Edge), i);
				AddAdjacentEdge(adjacency, EdgeEnd(edges[i].Edge), i);
			}
			foreach (List<int> adjacent in adjacency.Values) adjacent.Sort();

			bool[] visited = new bool[edges.Count];
			List<Vector2Int> vertices = new List<Vector2Int>(adjacency.Keys);
			vertices.Sort(ComparePoints);
			for (int vertexIndex = 0; vertexIndex < vertices.Count; vertexIndex++)
			{
				Vector2Int vertex = vertices[vertexIndex];
				List<int> adjacent = adjacency[vertex];
				if (adjacent.Count == 2) continue;
				for (int i = 0; i < adjacent.Count; i++)
					if (!visited[adjacent[i]]) output.Add(TracePath(key, vertex, adjacent[i], edges, adjacency, visited));
			}

			for (int edgeIndex = 0; edgeIndex < edges.Count; edgeIndex++)
				if (!visited[edgeIndex])
					output.Add(TracePath(key, EdgeStart(edges[edgeIndex].Edge), edgeIndex, edges, adjacency, visited));
		}

		private static TracedPath TracePath(
			BoundaryInterfaceKey key,
			Vector2Int start,
			int firstEdge,
			IReadOnlyList<WallBoundaryEdge> edges,
			IReadOnlyDictionary<Vector2Int, List<int>> adjacency,
			bool[] visited)
		{
			List<Vector2Int> points = new List<Vector2Int> { start };
			List<GridEdge> sourceEdges = new List<GridEdge>();
			Vector2Int current = start;
			int currentEdge = firstEdge;
			bool closed = false;
			while (currentEdge >= 0 && !visited[currentEdge])
			{
				visited[currentEdge] = true;
				GridEdge edge = edges[currentEdge].Edge;
				sourceEdges.Add(edge);
				Vector2Int next = OtherEndpoint(edge, current);
				if (next == start && points.Count > 2)
				{
					closed = true;
					break;
				}
				points.Add(next);
				current = next;
				if (adjacency[current].Count != 2) break;
				currentEdge = FindNextUnvisited(adjacency[current], visited);
			}
			return new TracedPath(key, points, sourceEdges, closed);
		}

		private static WallPathSection CreatePathSection(
			TracedPath path,
			IReadOnlyList<WallBoundaryEdge> allBoundaries,
			GrayboxGeometryParameters settings,
			WallPathPlanningResult result)
		{
			List<Vector2Int> points = new List<Vector2Int>(path.Points);
			bool smoothed = false;
			if (settings.EnableWallSmoothing && settings.SmoothingProbability > 0f && points.Count >= 5)
			{
				List<SmoothingCandidate> candidates = FindCandidates(path, allBoundaries, settings, result);
				candidates.Sort(CompareCandidates);
				bool[] claimedEdges = new bool[path.SourceEdges.Count];
				List<SmoothingCandidate> accepted = new List<SmoothingCandidate>();
				for (int i = 0; i < candidates.Count; i++)
				{
					SmoothingCandidate candidate = candidates[i];
					if (HasClaimedEdge(claimedEdges, candidate.StartPointIndex, candidate.EndPointIndex))
					{
						result.OverlapRejectionCount++;
						continue;
					}
					ClaimEdges(claimedEdges, candidate.StartPointIndex, candidate.EndPointIndex);
					accepted.Add(candidate);
					result.AcceptedCount++;
					result.SmoothedSourceEdgeCount += candidate.EndPointIndex - candidate.StartPointIndex;
				}
				if (accepted.Count > 0)
				{
					accepted.Sort((a, b) => a.StartPointIndex.CompareTo(b.StartPointIndex));
					points = ApplyCandidates(points, accepted);
					smoothed = true;
				}
			}

			List<Vector2> compressed = CompressCollinear(points, path.IsClosed);
			return new WallPathSection(
				compressed,
				path.SourceEdges,
				path.Key.FirstSpace,
				path.Key.SecondSpace,
				path.Key.Owner,
				WallSectionKind.FullHeight,
				-1,
				path.IsClosed,
				smoothed);
		}

		private static List<SmoothingCandidate> FindCandidates(
			TracedPath path,
			IReadOnlyList<WallBoundaryEdge> allBoundaries,
			GrayboxGeometryParameters settings,
			WallPathPlanningResult result)
		{
			List<Leg> legs = BuildLegs(path.Points);
			List<SmoothingCandidate> candidates = new List<SmoothingCandidate>();
			int index = 0;
			while (index < legs.Count)
			{
				if (legs[index].Length > settings.MaximumStairLegCells)
				{
					index++;
					continue;
				}

				int start = index;
				int signX = 0;
				int signY = 0;
				while (index < legs.Count && legs[index].Length <= settings.MaximumStairLegCells)
				{
					Leg leg = legs[index];
					int proposedX = leg.Direction.x == 0 ? signX : Math.Sign(leg.Direction.x);
					int proposedY = leg.Direction.y == 0 ? signY : Math.Sign(leg.Direction.y);
					if ((signX != 0 && proposedX != signX) || (signY != 0 && proposedY != signY)) break;
					signX = proposedX;
					signY = proposedY;
					index++;
				}
				int end = index - 1;
				if (end - start + 1 < settings.MinimumStairLegCount)
				{
					if (index == start) index++;
					continue;
				}

				int minimumLegOffset = settings.MinimumStairLegCount - 1;
				for (int candidateStart = start; candidateStart <= end - minimumLegOffset; candidateStart++)
					for (int candidateEnd = end; candidateEnd >= candidateStart + minimumLegOffset; candidateEnd--)
						TryAddCandidate(path, legs, candidateStart, candidateEnd, allBoundaries, settings, result, candidates);
			}
			return candidates;
		}

		private static void TryAddCandidate(
			TracedPath path,
			IReadOnlyList<Leg> legs,
			int startLeg,
			int endLeg,
			IReadOnlyList<WallBoundaryEdge> allBoundaries,
			GrayboxGeometryParameters settings,
			WallPathPlanningResult result,
			ICollection<SmoothingCandidate> output)
		{
			int startPoint = legs[startLeg].StartPointIndex;
			int endPoint = legs[endLeg].EndPointIndex;
			if (!path.IsClosed && (startPoint < settings.DoorwayKeepoutCells ||
			                         endPoint > path.Points.Count - 1 - settings.DoorwayKeepoutCells)) return;

			Vector2 a = path.Points[startPoint];
			Vector2 b = path.Points[endPoint];
			Vector2 delta = b - a;
			if (Mathf.Approximately(delta.x, 0f) || Mathf.Approximately(delta.y, 0f) ||
			    delta.magnitude < settings.MinimumStairSpanCells) return;
			float angle = Mathf.Atan2(Mathf.Min(Mathf.Abs(delta.x), Mathf.Abs(delta.y)),
				Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y))) * Mathf.Rad2Deg;
			if (angle < settings.MinimumDiagonalAngle) return;

			result.CandidateCount++;
			float deviation = MaximumDeviation(path.Points, startPoint, endPoint, a, b);
			if (deviation > settings.MaximumSmoothingDeviationCells)
			{
				result.DeviationRejectionCount++;
				return;
			}
			if (!PassesSeededSelection(path, startPoint, endPoint, settings))
			{
				result.SelectionRejectionCount++;
				return;
			}
			if (!HasClearance(path, startPoint, endPoint, a, b, allBoundaries, settings.MinimumWallClearanceCells))
			{
				result.ClearanceRejectionCount++;
				return;
			}
			output.Add(new SmoothingCandidate(startPoint, endPoint, delta.magnitude, deviation));
		}

		private static List<Leg> BuildLegs(IReadOnlyList<Vector2Int> points)
		{
			List<Leg> legs = new List<Leg>();
			if (points.Count < 2) return legs;
			int start = 0;
			Vector2Int direction = points[1] - points[0];
			for (int i = 2; i < points.Count; i++)
			{
				Vector2Int nextDirection = points[i] - points[i - 1];
				if (nextDirection == direction) continue;
				legs.Add(new Leg(start, i - 1, direction, i - 1 - start));
				start = i - 1;
				direction = nextDirection;
			}
			legs.Add(new Leg(start, points.Count - 1, direction, points.Count - 1 - start));
			return legs;
		}

		private static float MaximumDeviation(
			IReadOnlyList<Vector2Int> points,
			int start,
			int end,
			Vector2 a,
			Vector2 b)
		{
			float maximum = 0f;
			for (int i = start + 1; i < end; i++)
				maximum = Mathf.Max(maximum, DistanceToSegment(points[i], a, b));
			return maximum;
		}

		private static bool HasClearance(
			TracedPath path,
			int startPoint,
			int endPoint,
			Vector2 a,
			Vector2 b,
			IReadOnlyList<WallBoundaryEdge> boundaries,
			float minimumClearance)
		{
			if (minimumClearance <= 0f) return true;
			HashSet<GridEdge> replaced = new HashSet<GridEdge>();
			for (int i = startPoint; i < endPoint && i < path.SourceEdges.Count; i++) replaced.Add(path.SourceEdges[i]);
			for (int i = 0; i < boundaries.Count; i++)
			{
				GridEdge edge = boundaries[i].Edge;
				if (replaced.Contains(edge)) continue;
				Vector2 c = EdgeStart(edge);
				Vector2 d = EdgeEnd(edge);
				if (Approximately(c, a) || Approximately(c, b) || Approximately(d, a) || Approximately(d, b)) continue;
				if (SegmentDistance(a, b, c, d) < minimumClearance - 0.0001f) return false;
			}
			return true;
		}

		private static bool PassesSeededSelection(
			TracedPath path,
			int startPoint,
			int endPoint,
			GrayboxGeometryParameters settings)
		{
			if (settings.SmoothingProbability >= 1f) return true;
			unchecked
			{
				uint hash = 2166136261u;
				hash = (hash ^ (uint)settings.SmoothingSeed) * 16777619u;
				for (int i = startPoint; i < endPoint && i < path.SourceEdges.Count; i++)
				{
					GridEdge edge = path.SourceEdges[i];
					hash = (hash ^ (uint)edge.LowerLeft.x) * 16777619u;
					hash = (hash ^ (uint)edge.LowerLeft.y) * 16777619u;
					hash = (hash ^ (uint)edge.Orientation) * 16777619u;
				}
				float value = (hash & 0x00ffffffu) / 16777215f;
				return value <= settings.SmoothingProbability;
			}
		}

		private static List<Vector2Int> ApplyCandidates(
			IReadOnlyList<Vector2Int> source,
			IReadOnlyList<SmoothingCandidate> candidates)
		{
			List<Vector2Int> result = new List<Vector2Int>();
			int candidateIndex = 0;
			int pointIndex = 0;
			while (pointIndex < source.Count)
			{
				if (candidateIndex < candidates.Count && candidates[candidateIndex].StartPointIndex == pointIndex)
				{
					AddUnique(result, source[pointIndex]);
					pointIndex = candidates[candidateIndex].EndPointIndex;
					AddUnique(result, source[pointIndex]);
					candidateIndex++;
					pointIndex++;
					continue;
				}
				AddUnique(result, source[pointIndex]);
				pointIndex++;
			}
			return result;
		}

		private static List<Vector2> CompressCollinear(IReadOnlyList<Vector2Int> source, bool closed)
		{
			List<Vector2> result = new List<Vector2>();
			if (!closed)
			{
				result.Add(source[0]);
				for (int i = 1; i < source.Count - 1; i++)
				{
					Vector2 previous = source[i] - source[i - 1];
					Vector2 next = source[i + 1] - source[i];
					if (Mathf.Abs(Cross(previous, next)) > 0.0001f) result.Add(source[i]);
				}
				result.Add(source[source.Count - 1]);
				return result;
			}

			for (int i = 0; i < source.Count; i++)
			{
				Vector2 previous = source[i] - source[(i - 1 + source.Count) % source.Count];
				Vector2 next = source[(i + 1) % source.Count] - source[i];
				if (Mathf.Abs(Cross(previous, next)) > 0.0001f) result.Add(source[i]);
			}
			if (result.Count < 2)
			{
				result.Clear();
				for (int i = 0; i < source.Count; i++) result.Add(source[i]);
			}
			return result;
		}

		private static void AppendLintelPaths(
			IReadOnlyList<WallBoundaryEdge> boundaries,
			IReadOnlyList<MergedWallSection> lintels,
			ICollection<WallPathSection> output)
		{
			Dictionary<GridEdge, WallBoundaryEdge> byEdge = new Dictionary<GridEdge, WallBoundaryEdge>();
			for (int i = 0; i < boundaries.Count; i++) byEdge[boundaries[i].Edge] = boundaries[i];
			for (int i = 0; i < lintels.Count; i++)
			{
				MergedWallSection lintel = lintels[i];
				WallBoundaryEdge boundary = byEdge[lintel.StartEdge];
				Vector2 start = EdgeStart(lintel.StartEdge);
				Vector2 direction = lintel.Orientation == BoundaryOrientation.Horizontal ? Vector2.right : Vector2.up;
				List<GridEdge> sourceEdges = new List<GridEdge>();
				for (int edgeIndex = 0; edgeIndex < lintel.LengthInEdges; edgeIndex++)
				{
					Vector2Int lowerLeft = lintel.StartEdge.LowerLeft +
						(lintel.Orientation == BoundaryOrientation.Horizontal
							? new Vector2Int(edgeIndex, 0)
							: new Vector2Int(0, edgeIndex));
					sourceEdges.Add(new GridEdge(lowerLeft, lintel.Orientation));
				}
				output.Add(new WallPathSection(
					new List<Vector2> { start, start + direction * lintel.LengthInEdges },
					sourceEdges,
					boundary.FirstSpace,
					boundary.SecondSpace,
					lintel.Owner,
					WallSectionKind.Lintel,
					lintel.DoorwayId,
					false,
					false));
			}
		}

		private static float SegmentDistance(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
		{
			if (SegmentsIntersect(a, b, c, d)) return 0f;
			return Mathf.Min(
				Mathf.Min(DistanceToSegment(a, c, d), DistanceToSegment(b, c, d)),
				Mathf.Min(DistanceToSegment(c, a, b), DistanceToSegment(d, a, b)));
		}

		private static bool SegmentsIntersect(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
		{
			float abC = Cross(b - a, c - a);
			float abD = Cross(b - a, d - a);
			float cdA = Cross(d - c, a - c);
			float cdB = Cross(d - c, b - c);
			if (((abC > 0f && abD < 0f) || (abC < 0f && abD > 0f)) &&
			    ((cdA > 0f && cdB < 0f) || (cdA < 0f && cdB > 0f))) return true;
			const float Epsilon = 0.0001f;
			if (Mathf.Abs(abC) <= Epsilon && IsOnSegment(c, a, b)) return true;
			if (Mathf.Abs(abD) <= Epsilon && IsOnSegment(d, a, b)) return true;
			if (Mathf.Abs(cdA) <= Epsilon && IsOnSegment(a, c, d)) return true;
			return Mathf.Abs(cdB) <= Epsilon && IsOnSegment(b, c, d);
		}

		private static bool IsOnSegment(Vector2 point, Vector2 a, Vector2 b)
		{
			const float Epsilon = 0.0001f;
			return point.x >= Mathf.Min(a.x, b.x) - Epsilon && point.x <= Mathf.Max(a.x, b.x) + Epsilon &&
			       point.y >= Mathf.Min(a.y, b.y) - Epsilon && point.y <= Mathf.Max(a.y, b.y) + Epsilon;
		}

		private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
		{
			Vector2 delta = b - a;
			float denominator = delta.sqrMagnitude;
			if (denominator <= Mathf.Epsilon) return Vector2.Distance(point, a);
			float t = Mathf.Clamp01(Vector2.Dot(point - a, delta) / denominator);
			return Vector2.Distance(point, a + delta * t);
		}

		private static bool HasClaimedEdge(bool[] claimed, int startPoint, int endPoint)
		{
			if (startPoint > 0 && claimed[startPoint - 1]) return true;
			for (int i = startPoint; i < endPoint && i < claimed.Length; i++) if (claimed[i]) return true;
			if (endPoint < claimed.Length && claimed[endPoint]) return true;
			return false;
		}

		private static void ClaimEdges(bool[] claimed, int startPoint, int endPoint)
		{
			for (int i = startPoint; i < endPoint && i < claimed.Length; i++) claimed[i] = true;
		}

		private static int CompareCandidates(SmoothingCandidate a, SmoothingCandidate b)
		{
			int span = b.Span.CompareTo(a.Span);
			if (span != 0) return span;
			int deviation = a.Deviation.CompareTo(b.Deviation);
			if (deviation != 0) return deviation;
			return a.StartPointIndex.CompareTo(b.StartPointIndex);
		}

		private static int ComparePaths(WallPathSection a, WallPathSection b)
		{
			int owner = CompareOwners(a.Owner, b.Owner);
			if (owner != 0) return owner;
			int kind = a.Kind.CompareTo(b.Kind);
			if (kind != 0) return kind;
			int first = CompareSpaces(a.FirstSpace, b.FirstSpace);
			if (first != 0) return first;
			int second = CompareSpaces(a.SecondSpace, b.SecondSpace);
			if (second != 0) return second;
			int x = a.Points[0].x.CompareTo(b.Points[0].x);
			return x != 0 ? x : a.Points[0].y.CompareTo(b.Points[0].y);
		}

		private static int CompareInterfaceKeys(BoundaryInterfaceKey a, BoundaryInterfaceKey b)
		{
			int owner = CompareOwners(a.Owner, b.Owner);
			if (owner != 0) return owner;
			int first = CompareSpaces(a.FirstSpace, b.FirstSpace);
			return first != 0 ? first : CompareSpaces(a.SecondSpace, b.SecondSpace);
		}

		private static int CompareOwners(WallMeshOwner a, WallMeshOwner b)
		{
			int kind = a.Kind.CompareTo(b.Kind);
			return kind != 0 ? kind : a.RoomId.CompareTo(b.RoomId);
		}

		private static int CompareSpaces(GrayboxBoundarySpace a, GrayboxBoundarySpace b)
		{
			int kind = a.Kind.CompareTo(b.Kind);
			return kind != 0 ? kind : a.Id.CompareTo(b.Id);
		}

		private static int CompareEdges(GridEdge a, GridEdge b)
		{
			int x = a.LowerLeft.x.CompareTo(b.LowerLeft.x);
			if (x != 0) return x;
			int y = a.LowerLeft.y.CompareTo(b.LowerLeft.y);
			return y != 0 ? y : a.Orientation.CompareTo(b.Orientation);
		}

		private static int ComparePoints(Vector2Int a, Vector2Int b)
		{
			int x = a.x.CompareTo(b.x);
			return x != 0 ? x : a.y.CompareTo(b.y);
		}

		private static void AddAdjacentEdge(IDictionary<Vector2Int, List<int>> adjacency, Vector2Int vertex, int edgeIndex)
		{
			List<int> edges;
			if (!adjacency.TryGetValue(vertex, out edges))
			{
				edges = new List<int>();
				adjacency.Add(vertex, edges);
			}
			edges.Add(edgeIndex);
		}

		private static int FindNextUnvisited(IReadOnlyList<int> adjacent, bool[] visited)
		{
			for (int i = 0; i < adjacent.Count; i++) if (!visited[adjacent[i]]) return adjacent[i];
			return -1;
		}

		private static Vector2Int EdgeStart(GridEdge edge) => edge.LowerLeft;
		private static Vector2Int EdgeEnd(GridEdge edge) => edge.LowerLeft +
			(edge.Orientation == BoundaryOrientation.Horizontal ? Vector2Int.right : Vector2Int.up);

		private static Vector2Int OtherEndpoint(GridEdge edge, Vector2Int endpoint)
		{
			Vector2Int start = EdgeStart(edge);
			Vector2Int end = EdgeEnd(edge);
			if (endpoint == start) return end;
			if (endpoint == end) return start;
			throw new InvalidOperationException($"Point {endpoint} is not an endpoint of {edge}.");
		}

		private static bool Approximately(Vector2 a, Vector2 b) => (a - b).sqrMagnitude <= 0.000001f;
		private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

		private static void AddUnique(ICollection<Vector2Int> points, Vector2Int point)
		{
			List<Vector2Int> list = points as List<Vector2Int>;
			if (list == null || list.Count == 0 || list[list.Count - 1] != point) points.Add(point);
		}

		private readonly struct BoundaryInterfaceKey : IEquatable<BoundaryInterfaceKey>
		{
			public GrayboxBoundarySpace FirstSpace { get; }
			public GrayboxBoundarySpace SecondSpace { get; }
			public WallMeshOwner Owner { get; }

			public BoundaryInterfaceKey(WallBoundaryEdge boundary)
			{
				if (CompareSpaces(boundary.FirstSpace, boundary.SecondSpace) <= 0)
				{
					FirstSpace = boundary.FirstSpace;
					SecondSpace = boundary.SecondSpace;
				}
				else
				{
					FirstSpace = boundary.SecondSpace;
					SecondSpace = boundary.FirstSpace;
				}
				Owner = boundary.Owner;
			}

			public bool Equals(BoundaryInterfaceKey other) =>
				FirstSpace.Equals(other.FirstSpace) && SecondSpace.Equals(other.SecondSpace) && Owner.Equals(other.Owner);
			public override bool Equals(object obj) => obj is BoundaryInterfaceKey && Equals((BoundaryInterfaceKey)obj);
			public override int GetHashCode() => ((FirstSpace.GetHashCode() * 397) ^ SecondSpace.GetHashCode()) * 397 ^ Owner.GetHashCode();
		}

		private sealed class TracedPath
		{
			public BoundaryInterfaceKey Key { get; }
			public List<Vector2Int> Points { get; }
			public List<GridEdge> SourceEdges { get; }
			public bool IsClosed { get; }

			public TracedPath(BoundaryInterfaceKey key, List<Vector2Int> points, List<GridEdge> sourceEdges, bool isClosed)
			{
				Key = key;
				Points = points;
				SourceEdges = sourceEdges;
				IsClosed = isClosed;
			}
		}

		private readonly struct Leg
		{
			public int StartPointIndex { get; }
			public int EndPointIndex { get; }
			public Vector2Int Direction { get; }
			public int Length { get; }

			public Leg(int startPointIndex, int endPointIndex, Vector2Int direction, int length)
			{
				StartPointIndex = startPointIndex;
				EndPointIndex = endPointIndex;
				Direction = direction;
				Length = length;
			}
		}

		private readonly struct SmoothingCandidate
		{
			public int StartPointIndex { get; }
			public int EndPointIndex { get; }
			public float Span { get; }
			public float Deviation { get; }

			public SmoothingCandidate(int startPointIndex, int endPointIndex, float span, float deviation)
			{
				StartPointIndex = startPointIndex;
				EndPointIndex = endPointIndex;
				Span = span;
				Deviation = deviation;
			}
		}
	}
}
