using System;
using System.Collections.Generic;
using System.Text;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game3.ProceduralEnvironment
{
	[ExecuteAlways]
	[DisallowMultipleComponent]
	public sealed class ProceduralEnvironmentGeometryBuilder : MonoBehaviour
	{
		[SerializeField, Tooltip("Debug workflow supplying the completed doorway layout. Defaults to this GameObject.")]
		private ProceduralEnvironmentDebugView layoutSource;

		[SerializeField]
		private GrayboxGeometrySettings settings = new GrayboxGeometrySettings();

		[SerializeField, HideInInspector]
		private GameObject generatedRoot;

		[SerializeField, HideInInspector]
		private Material ownedFallbackMaterial;

		[NonSerialized] private GrayboxGeometryPlan currentPlan;
		[NonSerialized] private DoorwayLayout builtSourceLayout;
		[NonSerialized] private ProceduralEnvironmentDebugView subscribedSource;

		public ProceduralEnvironmentDebugView LayoutSource => layoutSource;
		public GrayboxGeometrySettings Settings => settings;
		public GrayboxGeometryPlan CurrentPlan => currentPlan;
		public GrayboxGeometryReport CurrentReport => currentPlan != null ? currentPlan.Report : null;
		public GameObject GeneratedRoot => generatedRoot;

		private void Reset()
		{
			layoutSource = GetComponent<ProceduralEnvironmentDebugView>();
		}

		private void OnEnable()
		{
			ResolveSource();
			BindSource();
			ApplyVisibility();
		}

		private void OnDisable()
		{
			UnbindSource();
		}

		private void OnDestroy()
		{
			UnbindSource();
			ClearGeneratedGeometryInternal(false);
		}

		private void OnValidate()
		{
			if (settings == null) settings = new GrayboxGeometrySettings();
			ResolveSource();
			if (isActiveAndEnabled) BindSource();
			ApplyVisibility();
		}

		[ContextMenu("Generate Complete Layout And Geometry")]
		public void GenerateCompleteLayoutAndGeometry()
		{
			ResolveSource();
			if (layoutSource == null)
			{
				Debug.LogError("Graybox geometry requires a ProceduralEnvironmentDebugView source.", this);
				return;
			}

			DoorwayLayout existingLayout = layoutSource.CurrentDoorwayLayout;
			if (existingLayout != null && existingLayout.Report != null && existingLayout.Report.IsComplete)
			{
				BuildGeometry(existingLayout);
				return;
			}

			GenerateNewLayoutAndGeometry();
		}

		[ContextMenu("Force Regenerate Complete Layout And Geometry")]
		public void ForceRegenerateCompleteLayoutAndGeometry()
		{
			ResolveSource();
			if (layoutSource == null)
			{
				Debug.LogError("Graybox geometry requires a ProceduralEnvironmentDebugView source.", this);
				return;
			}

			GenerateNewLayoutAndGeometry();
		}

		private void GenerateNewLayoutAndGeometry()
		{
			DoorwayLayout layout;
			if (layoutSource.TryGenerateCompleteEnvironment(out layout))
				BuildGeometry(layout);
		}

		[ContextMenu("Build Geometry From Current Layout")]
		public void BuildGeometryFromCurrentLayout()
		{
			ResolveSource();
			DoorwayLayout layout = layoutSource != null ? layoutSource.CurrentDoorwayLayout : null;
			if (layout == null)
			{
				Debug.LogError("No completed doorway layout is available. Generate the complete environment first.", this);
				return;
			}
			BuildGeometry(layout);
		}

		[ContextMenu("Rebuild Geometry")]
		public void RebuildGeometry()
		{
			DoorwayLayout layout = builtSourceLayout;
			if (layoutSource != null && layoutSource.CurrentDoorwayLayout != null)
				layout = layoutSource.CurrentDoorwayLayout;
			if (layout == null)
			{
				Debug.LogError("No retained doorway layout is available for geometry rebuilding.", this);
				return;
			}
			BuildGeometry(layout);
		}

		public bool BuildGeometry(DoorwayLayout layout)
		{
			if (layout == null)
			{
				Debug.LogError("Cannot build graybox geometry from a null doorway layout.", this);
				return false;
			}

			GameObject pendingRoot = null;
			Material pendingFallback = null;
			try
			{
				GrayboxGeometryPlan plan = GrayboxGeometryPlanner.Create(layout, settings);
				bool needsFallback = plan.Settings.FloorGrayboxMaterial == null ||
				                     plan.Settings.WallGrayboxMaterial == null ||
				                     (plan.Settings.GenerateCeiling && plan.Settings.CeilingGrayboxMaterial == null);
				if (needsFallback)
				{
					Shader shader = Shader.Find("Standard");
					if (shader == null) throw new InvalidOperationException("Unity's Standard shader is unavailable for the fallback graybox material.");
					pendingFallback = new Material(shader)
					{
						name = "Generated Graybox Material",
						color = new Color(0.62f, 0.64f, 0.67f, 1f)
					};
				}
				Material floorMaterial = plan.Settings.FloorGrayboxMaterial != null
					? plan.Settings.FloorGrayboxMaterial
					: pendingFallback;
				Material wallMaterial = plan.Settings.WallGrayboxMaterial != null
					? plan.Settings.WallGrayboxMaterial
					: pendingFallback;
				Material ceilingMaterial = plan.Settings.CeilingGrayboxMaterial != null
					? plan.Settings.CeilingGrayboxMaterial
					: pendingFallback;

				pendingRoot = BuildRoot(plan, floorMaterial, wallMaterial, ceilingMaterial, ResolveWorldOrigin());
				pendingRoot.SetActive(false);
				ClearGeneratedGeometryInternal(false);
				generatedRoot = pendingRoot;
				ownedFallbackMaterial = pendingFallback;
				currentPlan = plan;
				builtSourceLayout = layout;
				generatedRoot.name = "GeneratedFloor";
				generatedRoot.SetActive(true);
				ApplyVisibility();
				if (Application.isPlaying) RuntimeNavMeshUpdater.MarkDirty();
				LogReport(plan.Report);
				pendingRoot = null;
				pendingFallback = null;
				return true;
			}
			catch (Exception exception)
			{
				if (ReferenceEquals(generatedRoot, pendingRoot))
				{
					generatedRoot = null;
					ownedFallbackMaterial = null;
					currentPlan = null;
					builtSourceLayout = null;
				}
				DestroyGeneratedRoot(pendingRoot, pendingFallback);
				Debug.LogError($"Unable to build graybox geometry: {exception.Message}", this);
				return false;
			}
		}

		[ContextMenu("Clear Generated Geometry")]
		public void ClearGeneratedGeometry()
		{
			ClearGeneratedGeometryInternal(true);
		}

		[ContextMenu("Toggle Ceiling Visibility")]
		public void ToggleCeilingVisibility()
		{
			settings.CeilingVisible = !settings.CeilingVisible;
			ApplyVisibility();
		}

		[ContextMenu("Toggle Generated Geometry Visibility")]
		public void ToggleGeneratedGeometryVisibility()
		{
			settings.GeometryVisible = !settings.GeometryVisible;
			ApplyVisibility();
		}

		public void SetCeilingVisible(bool visible)
		{
			settings.CeilingVisible = visible;
			ApplyVisibility();
		}

		public void SetGeometryVisible(bool visible)
		{
			settings.GeometryVisible = visible;
			ApplyVisibility();
		}

		private GameObject BuildRoot(
			GrayboxGeometryPlan plan,
			Material floorMaterial,
			Material wallMaterial,
			Material ceilingMaterial,
			Vector3 worldOrigin)
		{
			GameObject root = new GameObject("GeneratedFloor_Pending");
			root.SetActive(false);
			root.transform.position = worldOrigin;
			root.transform.rotation = Quaternion.identity;
			root.transform.localScale = Vector3.one;
			root.layer = gameObject.layer;
			root.isStatic = true;

			try
			{
				float width = plan.Grid.Width * plan.Grid.CellSize;
				float depth = plan.Grid.Height * plan.Grid.CellSize;
				Mesh floorMesh = CreatePlaneMesh("Generated Floor Mesh", width, depth, plan.Settings.FloorElevation, true);
				GameObject floorObject = CreateMeshObject(
					"Floor",
					root.transform,
					floorMesh,
					floorMaterial,
					plan.Settings.GenerateColliders,
					plan.Settings.FloorPhysicsMaterial,
					plan.Settings.FloorLayer);
				floorObject.AddComponent<NavMeshSurface>();

				if (plan.Settings.GenerateCeiling)
				{
					Mesh ceilingMesh = CreatePlaneMesh("Generated Ceiling Mesh", width, depth, plan.Settings.CeilingElevation, false);
					CreateMeshObject(
						"Ceiling",
						root.transform,
						ceilingMesh,
						ceilingMaterial,
						plan.Settings.GenerateColliders,
						plan.Settings.CeilingPhysicsMaterial,
						plan.Settings.CeilingLayer);
				}

				GameObject wallsRoot = new GameObject("Walls");
				ConfigureChild(wallsRoot, root.transform, plan.Settings.WallLayer);
				for (int ownerIndex = 0; ownerIndex < plan.WallOwners.Count; ownerIndex++)
				{
					WallMeshOwner owner = plan.WallOwners[ownerIndex];
					Mesh wallMesh;
					if (plan.Settings.EnableWallSmoothing)
					{
						List<WallPathSection> paths = new List<WallPathSection>();
						for (int pathIndex = 0; pathIndex < plan.WallPaths.Count; pathIndex++)
							if (plan.WallPaths[pathIndex].Owner.Equals(owner)) paths.Add(plan.WallPaths[pathIndex]);
						if (paths.Count == 0) continue;
						wallMesh = CreateWallPathMesh(owner, paths, plan);
					}
					else
					{
						List<MergedWallSection> sections = new List<MergedWallSection>();
						for (int sectionIndex = 0; sectionIndex < plan.Sections.Count; sectionIndex++)
							if (plan.Sections[sectionIndex].Owner.Equals(owner)) sections.Add(plan.Sections[sectionIndex]);
						if (sections.Count == 0) continue;
						wallMesh = CreateWallMesh(owner, sections, plan);
					}
					string name = owner.Kind == WallMeshOwnerKind.Room
						? $"RoomWalls_{owner.RoomId:000}"
						: "ExteriorWalls";
					CreateMeshObject(
						name,
						wallsRoot.transform,
						wallMesh,
						wallMaterial,
						plan.Settings.GenerateColliders,
						plan.Settings.WallPhysicsMaterial,
						plan.Settings.WallLayer);
				}
				return root;
			}
			catch
			{
				DestroyGeneratedRoot(root, null);
				throw;
			}
		}

		private GameObject CreateMeshObject(
			string objectName,
			Transform parent,
			Mesh mesh,
			Material material,
			bool addCollider,
			PhysicMaterial physicsMaterial,
			int layer)
		{
			GameObject child = new GameObject(objectName);
			ConfigureChild(child, parent, layer);
			MeshFilter filter = child.AddComponent<MeshFilter>();
			filter.sharedMesh = mesh;
			MeshRenderer renderer = child.AddComponent<MeshRenderer>();
			renderer.sharedMaterial = material;
			if (addCollider)
			{
				MeshCollider collider = child.AddComponent<MeshCollider>();
				collider.sharedMesh = mesh;
				collider.sharedMaterial = physicsMaterial;
			}
			return child;
		}

		private static void ConfigureChild(GameObject child, Transform parent, int layer)
		{
			child.transform.SetParent(parent, false);
			child.transform.localPosition = Vector3.zero;
			child.transform.localRotation = Quaternion.identity;
			child.transform.localScale = Vector3.one;
			child.layer = layer;
			child.isStatic = true;
		}

		private static Mesh CreatePlaneMesh(string meshName, float width, float depth, float elevation, bool upward)
		{
			Mesh mesh = new Mesh { name = meshName };
			mesh.vertices = new[]
			{
				new Vector3(0f, elevation, 0f),
				new Vector3(width, elevation, 0f),
				new Vector3(width, elevation, depth),
				new Vector3(0f, elevation, depth)
			};
			mesh.triangles = upward
				? new[] { 0, 2, 1, 0, 3, 2 }
				: new[] { 0, 1, 2, 0, 2, 3 };
			mesh.uv = new[]
			{
				Vector2.zero,
				new Vector2(width, 0f),
				new Vector2(width, depth),
				new Vector2(0f, depth)
			};
			mesh.RecalculateNormals();
			mesh.RecalculateBounds();
			return mesh;
		}

		private static Mesh CreateWallMesh(
			WallMeshOwner owner,
			IReadOnlyList<MergedWallSection> sections,
			GrayboxGeometryPlan plan)
		{
			List<Vector3> vertices = new List<Vector3>(sections.Count * 24);
			List<int> triangles = new List<int>(sections.Count * 36);
			List<Vector2> uvs = new List<Vector2>(sections.Count * 24);
			for (int i = 0; i < sections.Count; i++)
			{
				MergedWallSection section = sections[i];
				float cellSize = plan.Grid.CellSize;
				float thickness = plan.Settings.WallThickness;
				float start = EdgePosition(section.StartEdge) * cellSize;
				float line = EdgeLine(section.StartEdge) * cellSize;
				float length = section.LengthInEdges * cellSize;
				float minimumY = section.IsLintel
					? plan.Settings.FloorElevation + plan.Settings.DoorwayHeight
					: plan.Settings.FloorElevation;
				float maximumY = plan.Settings.CeilingElevation;
				Vector3 minimum;
				Vector3 maximum;
				if (section.Orientation == BoundaryOrientation.Horizontal)
				{
					minimum = new Vector3(start, minimumY, line - thickness * 0.5f);
					maximum = new Vector3(start + length, maximumY, line + thickness * 0.5f);
				}
				else
				{
					minimum = new Vector3(line - thickness * 0.5f, minimumY, start);
					maximum = new Vector3(line + thickness * 0.5f, maximumY, start + length);
				}
				AppendBox(minimum, maximum, vertices, triangles, uvs);
			}

			Mesh mesh = new Mesh
			{
				name = owner.Kind == WallMeshOwnerKind.Room
					? $"Generated Room {owner.RoomId} Walls"
					: "Generated Exterior Walls"
			};
			if (vertices.Count > ushort.MaxValue) mesh.indexFormat = IndexFormat.UInt32;
			mesh.SetVertices(vertices);
			mesh.SetTriangles(triangles, 0);
			mesh.SetUVs(0, uvs);
			mesh.RecalculateNormals();
			mesh.RecalculateBounds();
			return mesh;
		}

		private static Mesh CreateWallPathMesh(
			WallMeshOwner owner,
			IReadOnlyList<WallPathSection> paths,
			GrayboxGeometryPlan plan)
		{
			List<Vector3> vertices = new List<Vector3>();
			List<int> triangles = new List<int>();
			List<Vector2> uvs = new List<Vector2>();
			for (int pathIndex = 0; pathIndex < paths.Count; pathIndex++)
				AppendWallPath(paths[pathIndex], plan, vertices, triangles, uvs);

			Mesh mesh = new Mesh
			{
				name = owner.Kind == WallMeshOwnerKind.Room
					? $"Generated Room {owner.RoomId} Smoothed Walls"
					: "Generated Smoothed Exterior Walls"
			};
			if (vertices.Count > ushort.MaxValue) mesh.indexFormat = IndexFormat.UInt32;
			mesh.SetVertices(vertices);
			mesh.SetTriangles(triangles, 0);
			mesh.SetUVs(0, uvs);
			mesh.RecalculateNormals();
			mesh.RecalculateBounds();
			return mesh;
		}

		private static void AppendWallPath(
			WallPathSection path,
			GrayboxGeometryPlan plan,
			ICollection<Vector3> vertices,
			ICollection<int> triangles,
			ICollection<Vector2> uvs)
		{
			int pointCount = path.Points.Count;
			if (pointCount < 2) return;
			float cellSize = plan.Grid.CellSize;
			float halfThickness = plan.Settings.WallThickness * 0.5f;
			float minimumY = path.IsLintel
				? plan.Settings.FloorElevation + plan.Settings.DoorwayHeight
				: plan.Settings.FloorElevation;
			float maximumY = plan.Settings.CeilingElevation;

			Vector2[] centers = new Vector2[pointCount];
			Vector2[] offsets = new Vector2[pointCount];
			float[] distances = new float[pointCount];
			for (int i = 0; i < pointCount; i++) centers[i] = path.Points[i] * cellSize;
			for (int i = 1; i < pointCount; i++) distances[i] = distances[i - 1] + Vector2.Distance(centers[i - 1], centers[i]);
			for (int i = 0; i < pointCount; i++)
				offsets[i] = CalculateJoinOffset(centers, i, path.IsClosed, halfThickness);

			int segmentCount = path.IsClosed ? pointCount : pointCount - 1;
			for (int segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++)
			{
				int nextIndex = (segmentIndex + 1) % pointCount;
				Vector2 leftA = centers[segmentIndex] + offsets[segmentIndex];
				Vector2 rightA = centers[segmentIndex] - offsets[segmentIndex];
				Vector2 leftB = centers[nextIndex] + offsets[nextIndex];
				Vector2 rightB = centers[nextIndex] - offsets[nextIndex];
				float u0 = distances[segmentIndex];
				float u1 = nextIndex == 0
					? distances[pointCount - 1] + Vector2.Distance(centers[pointCount - 1], centers[0])
					: distances[nextIndex];
				AppendWallSpan(leftA, rightA, leftB, rightB, minimumY, maximumY, u0, u1, vertices, triangles, uvs);
			}

			if (!path.IsClosed)
			{
				AppendWallCap(centers[0], offsets[0], minimumY, maximumY, false, vertices, triangles, uvs);
				AppendWallCap(centers[pointCount - 1], offsets[pointCount - 1], minimumY, maximumY, true, vertices, triangles, uvs);
			}
		}

		private static Vector2 CalculateJoinOffset(Vector2[] centers, int index, bool closed, float halfThickness)
		{
			int last = centers.Length - 1;
			if (!closed && index == 0) return LeftNormal(centers[1] - centers[0]) * halfThickness;
			if (!closed && index == last) return LeftNormal(centers[last] - centers[last - 1]) * halfThickness;

			int previousIndex = index == 0 ? last : index - 1;
			int nextIndex = index == last ? 0 : index + 1;
			Vector2 incomingNormal = LeftNormal(centers[index] - centers[previousIndex]);
			Vector2 outgoingNormal = LeftNormal(centers[nextIndex] - centers[index]);
			Vector2 sum = incomingNormal + outgoingNormal;
			if (sum.sqrMagnitude <= 0.000001f) return outgoingNormal * halfThickness;
			Vector2 miter = sum.normalized;
			float denominator = Vector2.Dot(miter, outgoingNormal);
			if (Mathf.Abs(denominator) <= 0.0001f) return outgoingNormal * halfThickness;
			float miterLength = halfThickness / denominator;
			float limit = halfThickness * 2.5f;
			return miter * Mathf.Clamp(miterLength, -limit, limit);
		}

		private static Vector2 LeftNormal(Vector2 direction)
		{
			Vector2 normalized = direction.normalized;
			return new Vector2(-normalized.y, normalized.x);
		}

		private static void AppendWallSpan(
			Vector2 leftA,
			Vector2 rightA,
			Vector2 leftB,
			Vector2 rightB,
			float minimumY,
			float maximumY,
			float u0,
			float u1,
			ICollection<Vector3> vertices,
			ICollection<int> triangles,
			ICollection<Vector2> uvs)
		{
			Vector3 leftBottomA = ToVector3(leftA, minimumY);
			Vector3 rightBottomA = ToVector3(rightA, minimumY);
			Vector3 leftBottomB = ToVector3(leftB, minimumY);
			Vector3 rightBottomB = ToVector3(rightB, minimumY);
			Vector3 leftTopA = ToVector3(leftA, maximumY);
			Vector3 rightTopA = ToVector3(rightA, maximumY);
			Vector3 leftTopB = ToVector3(leftB, maximumY);
			Vector3 rightTopB = ToVector3(rightB, maximumY);
			float height = maximumY - minimumY;

			AddFace(leftBottomA, leftBottomB, leftTopB, leftTopA, vertices, triangles, uvs, vertices.Count, u0, u1, height);
			AddFace(rightBottomB, rightBottomA, rightTopA, rightTopB, vertices, triangles, uvs, vertices.Count, u0, u1, height);
			AddFace(leftTopA, leftTopB, rightTopB, rightTopA, vertices, triangles, uvs, vertices.Count, u0, u1, planV: 1f);
			AddFace(rightBottomA, rightBottomB, leftBottomB, leftBottomA, vertices, triangles, uvs, vertices.Count, u0, u1, planV: 1f);
		}

		private static void AppendWallCap(
			Vector2 center,
			Vector2 offset,
			float minimumY,
			float maximumY,
			bool reverse,
			ICollection<Vector3> vertices,
			ICollection<int> triangles,
			ICollection<Vector2> uvs)
		{
			Vector3 leftBottom = ToVector3(center + offset, minimumY);
			Vector3 rightBottom = ToVector3(center - offset, minimumY);
			Vector3 leftTop = ToVector3(center + offset, maximumY);
			Vector3 rightTop = ToVector3(center - offset, maximumY);
			if (reverse)
				AddFace(leftBottom, rightBottom, rightTop, leftTop, vertices, triangles, uvs, vertices.Count);
			else
				AddFace(rightBottom, leftBottom, leftTop, rightTop, vertices, triangles, uvs, vertices.Count);
		}

		private static Vector3 ToVector3(Vector2 point, float y) => new Vector3(point.x, y, point.y);

		private static void AppendBox(
			Vector3 min,
			Vector3 max,
			ICollection<Vector3> vertices,
			ICollection<int> triangles,
			ICollection<Vector2> uvs)
		{
			int start = vertices.Count;
			Vector3 p000 = new Vector3(min.x, min.y, min.z);
			Vector3 p001 = new Vector3(min.x, min.y, max.z);
			Vector3 p010 = new Vector3(min.x, max.y, min.z);
			Vector3 p011 = new Vector3(min.x, max.y, max.z);
			Vector3 p100 = new Vector3(max.x, min.y, min.z);
			Vector3 p101 = new Vector3(max.x, min.y, max.z);
			Vector3 p110 = new Vector3(max.x, max.y, min.z);
			Vector3 p111 = new Vector3(max.x, max.y, max.z);

			AddFace(p001, p101, p111, p011, vertices, triangles, uvs, start + 0);
			AddFace(p100, p000, p010, p110, vertices, triangles, uvs, start + 4);
			AddFace(p000, p001, p011, p010, vertices, triangles, uvs, start + 8);
			AddFace(p101, p100, p110, p111, vertices, triangles, uvs, start + 12);
			AddFace(p010, p011, p111, p110, vertices, triangles, uvs, start + 16);
			AddFace(p000, p100, p101, p001, vertices, triangles, uvs, start + 20);
		}

		private static void AddFace(
			Vector3 a,
			Vector3 b,
			Vector3 c,
			Vector3 d,
			ICollection<Vector3> vertices,
			ICollection<int> triangles,
			ICollection<Vector2> uvs,
			int start)
		{
			vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
			triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
			triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
			uvs.Add(Vector2.zero); uvs.Add(Vector2.right); uvs.Add(Vector2.one); uvs.Add(Vector2.up);
		}

		private static void AddFace(
			Vector3 a,
			Vector3 b,
			Vector3 c,
			Vector3 d,
			ICollection<Vector3> vertices,
			ICollection<int> triangles,
			ICollection<Vector2> uvs,
			int start,
			float u0,
			float u1,
			float planV = 0f)
		{
			vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
			triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
			triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
			float v = planV > 0f ? planV : Vector3.Distance(a, d);
			uvs.Add(new Vector2(u0, 0f));
			uvs.Add(new Vector2(u1, 0f));
			uvs.Add(new Vector2(u1, v));
			uvs.Add(new Vector2(u0, v));
		}

		private void ApplyVisibility()
		{
			if (generatedRoot == null || settings == null) return;
			MeshRenderer[] renderers = generatedRoot.GetComponentsInChildren<MeshRenderer>(true);
			for (int i = 0; i < renderers.Length; i++)
			{
				bool visible = settings.GeometryVisible;
				if (renderers[i].gameObject.name == "Ceiling") visible &= settings.CeilingVisible;
				renderers[i].enabled = visible;
			}
		}

		private void ResolveSource()
		{
			if (layoutSource == null) layoutSource = GetComponent<ProceduralEnvironmentDebugView>();
		}

		private Vector3 ResolveWorldOrigin()
		{
			return layoutSource != null ? layoutSource.transform.position : transform.position;
		}

		private void BindSource()
		{
			if (ReferenceEquals(subscribedSource, layoutSource)) return;
			UnbindSource();
			subscribedSource = layoutSource;
			if (subscribedSource != null) subscribedSource.CurrentDoorwayLayoutChanged += HandleSourceLayoutChanged;
		}

		private void UnbindSource()
		{
			if (subscribedSource != null) subscribedSource.CurrentDoorwayLayoutChanged -= HandleSourceLayoutChanged;
			subscribedSource = null;
		}

		private void HandleSourceLayoutChanged(DoorwayLayout layout)
		{
			if (generatedRoot != null && !ReferenceEquals(layout, builtSourceLayout))
				ClearGeneratedGeometryInternal(false);
		}

		private void ClearGeneratedGeometryInternal(bool log)
		{
			bool hadGeometry = generatedRoot != null;
			DestroyGeneratedRoot(generatedRoot, ownedFallbackMaterial);
			generatedRoot = null;
			ownedFallbackMaterial = null;
			currentPlan = null;
			builtSourceLayout = null;
			if (hadGeometry && Application.isPlaying) RuntimeNavMeshUpdater.MarkDirty();
			if (log && hadGeometry) Debug.Log("Generated graybox geometry cleared.", this);
		}

		private static void DestroyGeneratedRoot(GameObject root, Material fallbackMaterial)
		{
			if (root != null)
			{
				HashSet<Mesh> meshes = new HashSet<Mesh>();
				MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
				for (int i = 0; i < filters.Length; i++)
				{
					if (filters[i].sharedMesh != null) meshes.Add(filters[i].sharedMesh);
					filters[i].sharedMesh = null;
				}
				MeshCollider[] colliders = root.GetComponentsInChildren<MeshCollider>(true);
				for (int i = 0; i < colliders.Length; i++) colliders[i].sharedMesh = null;
				foreach (Mesh mesh in meshes) DestroyOwnedObject(mesh);
				DestroyOwnedObject(root);
			}
			if (fallbackMaterial != null) DestroyOwnedObject(fallbackMaterial);
		}

		private static void DestroyOwnedObject(UnityEngine.Object target)
		{
			if (target == null) return;
			if (Application.isPlaying) UnityEngine.Object.Destroy(target);
			else UnityEngine.Object.DestroyImmediate(target);
		}

		private void LogReport(GrayboxGeometryReport report)
		{
			StringBuilder message = new StringBuilder();
			message.AppendLine("Graybox geometry generated");
			message.Append("Grid: ").Append(report.GridWidth).Append('x').Append(report.GridHeight)
				.Append(" | footprint: ").Append(report.PhysicalWidth.ToString("0.###")).Append('x')
				.Append(report.PhysicalDepth.ToString("0.###")).Append("m")
				.Append(" | rooms: ").Append(report.RoomCount)
				.Append(" | doorways: ").Append(report.AcceptedDoorwayCount).Append('/').Append(report.DoorwayCount)
				.AppendLine();
			message.Append("Wall edges: ").Append(report.WallBoundaryCount)
				.Append(" | opening edges: ").Append(report.OpeningEdgeCount)
				.Append(" | full sections: ").Append(report.FullHeightSectionCount)
				.Append(" | lintels: ").Append(report.LintelSectionCount)
				.Append(" | wall groups: ").Append(report.WallGroupCount)
				.AppendLine();
			message.Append("Meshes: ").Append(report.GeneratedMeshCount)
				.Append(" | vertices: ").Append(report.TotalVertices)
				.Append(" | triangles: ").Append(report.TotalTriangles)
				.Append(" | colliders: ").Append(report.ColliderCount)
				.Append(" | invalid doorways: ").Append(report.InvalidDoorways.Count)
				.AppendLine();
			message.Append("Wall paths: ").Append(report.WallPathCount)
				.Append(" | smoothing candidates: ").Append(report.SmoothingCandidateCount)
				.Append(" | accepted: ").Append(report.SmoothedSpanCount)
				.Append(" | replaced edges: ").Append(report.SmoothedSourceEdgeCount)
				.AppendLine();
			if (report.SmoothingCandidateCount > 0)
				message.Append("Smoothing rejections: deviation ").Append(report.SmoothingDeviationRejectionCount)
					.Append(" | clearance ").Append(report.SmoothingClearanceRejectionCount)
					.Append(" | selection ").Append(report.SmoothingSelectionRejectionCount)
					.Append(" | overlap ").Append(report.SmoothingOverlapRejectionCount)
					.AppendLine();
			for (int i = 0; i < report.Warnings.Count; i++)
				message.Append("Warning: ").Append(report.Warnings[i]).AppendLine();
			Debug.Log(message.ToString(), this);
		}

		private void OnDrawGizmosSelected()
		{
			if (settings == null || currentPlan == null || generatedRoot == null) return;
			if (!settings.ShowWallOwnershipGizmos && !settings.ShowWallSmoothingGizmos) return;
			float cellSize = currentPlan.Grid.CellSize;
			if (settings.ShowWallOwnershipGizmos)
			{
				for (int i = 0; i < currentPlan.Sections.Count; i++)
				{
					MergedWallSection section = currentPlan.Sections[i];
					float start = EdgePosition(section.StartEdge) * cellSize;
					float line = EdgeLine(section.StartEdge) * cellSize;
					float length = section.LengthInEdges * cellSize;
					float bottom = section.IsLintel
						? currentPlan.Settings.FloorElevation + currentPlan.Settings.DoorwayHeight
						: currentPlan.Settings.FloorElevation;
					float height = currentPlan.Settings.CeilingElevation - bottom;
					Vector3 localCenter;
					Vector3 size;
					if (section.Orientation == BoundaryOrientation.Horizontal)
					{
						localCenter = new Vector3(start + length * 0.5f, bottom + height * 0.5f, line);
						size = new Vector3(length, height, currentPlan.Settings.WallThickness);
					}
					else
					{
						localCenter = new Vector3(line, bottom + height * 0.5f, start + length * 0.5f);
						size = new Vector3(currentPlan.Settings.WallThickness, height, length);
					}
					Gizmos.color = GetOwnerColor(section.Owner);
					Gizmos.DrawWireCube(generatedRoot.transform.position + localCenter, size);
				}
			}

			if (settings.ShowWallSmoothingGizmos)
			{
				Vector3 origin = generatedRoot.transform.position;
				float y = currentPlan.Settings.FloorElevation + 0.05f;
				Gizmos.color = new Color(0.45f, 0.45f, 0.45f, 0.75f);
				for (int i = 0; i < currentPlan.Boundaries.Count; i++)
				{
					WallBoundaryEdge boundary = currentPlan.Boundaries[i];
					if (boundary.IsDoorwayOpening) continue;
					Vector3 start = GridEdgeWorldPoint(boundary.Edge, false, cellSize, y) + origin;
					Vector3 end = GridEdgeWorldPoint(boundary.Edge, true, cellSize, y) + origin;
					Gizmos.DrawLine(start, end);
				}
				for (int pathIndex = 0; pathIndex < currentPlan.WallPaths.Count; pathIndex++)
				{
					WallPathSection path = currentPlan.WallPaths[pathIndex];
					if (!path.IsSmoothed || path.IsLintel) continue;
					Gizmos.color = new Color(0.05f, 1f, 0.85f, 1f);
					for (int pointIndex = 0; pointIndex < path.SegmentCount; pointIndex++)
					{
						int nextIndex = (pointIndex + 1) % path.Points.Count;
						Vector2 a = path.Points[pointIndex];
						Vector2 b = path.Points[nextIndex];
						if (Mathf.Approximately(a.x, b.x) || Mathf.Approximately(a.y, b.y)) continue;
						Gizmos.DrawLine(
							origin + new Vector3(a.x * cellSize, y, a.y * cellSize),
							origin + new Vector3(b.x * cellSize, y, b.y * cellSize));
					}
				}
			}
		}

		private static Vector3 GridEdgeWorldPoint(GridEdge edge, bool end, float cellSize, float y)
		{
			Vector2Int point = edge.LowerLeft;
			if (end) point += edge.Orientation == BoundaryOrientation.Horizontal ? Vector2Int.right : Vector2Int.up;
			return new Vector3(point.x * cellSize, y, point.y * cellSize);
		}

		private static Color GetOwnerColor(WallMeshOwner owner)
		{
			if (owner.Kind == WallMeshOwnerKind.Exterior) return new Color(0.95f, 0.95f, 0.95f, 0.8f);
			const float GoldenRatio = 0.61803398875f;
			return Color.HSVToRGB(Mathf.Repeat(0.07f + owner.RoomId * GoldenRatio, 1f), 0.8f, 1f);
		}

		private static int EdgeLine(GridEdge edge) => edge.Orientation == BoundaryOrientation.Horizontal ? edge.LowerLeft.y : edge.LowerLeft.x;
		private static int EdgePosition(GridEdge edge) => edge.Orientation == BoundaryOrientation.Horizontal ? edge.LowerLeft.x : edge.LowerLeft.y;
	}
}
