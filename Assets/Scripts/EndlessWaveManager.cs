using System.Collections;
using System.Collections.Generic;
using CrashKonijn.Goap.Behaviours;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using Unity.Profiling;

[DisallowMultipleComponent]
public class EndlessWaveManager : MonoBehaviour
{
	private const float MinimumSpawnInterval = 0.01f;
	private const float GroupPositionRevalidationRadius = 0.1f;
	private const float GroupAreaDistanceScoreWeight = 0.35f;
	private const float GroupAreaAngularScoreWeight = 0.65f;
	private const float GroupAreaScoreJitter = 0.05f;
	private static readonly ProfilerMarker TargetedPoseRestoreMarker = new ProfilerMarker("EndlessWave.TargetedPoseRestore");
	private static readonly ProfilerMarker PhysicsRestoreMarker = new ProfilerMarker("EndlessWave.PhysicsRestore");
	private static readonly ProfilerMarker BodyResetMarker = new ProfilerMarker("EndlessWave.BodyAndComponentReset");
	private static readonly ProfilerMarker NavigationActivationMarker = new ProfilerMarker("EndlessWave.NavigationActivation");
	private static readonly ProfilerMarker BrainActivationMarker = new ProfilerMarker("EndlessWave.BrainActivation");

	[System.Serializable]
	private sealed class EnemySpawnEntry
	{
		[Tooltip("Enemy prefab to spawn. It must contain a BodyController in its hierarchy.")]
		public GameObject Prefab;

		[Min(0f), Tooltip("Relative chance for this enemy type to be selected. For example, weights of 3 and 1 produce probabilities of 75% and 25%.")]
		public float SpawnWeight = 1f;
	}

	[System.Serializable]
	private sealed class SpawnArea
	{
		[Tooltip("Transform used as the center and spawn rotation for this area.")]
		public Transform Center;

		[Min(0.1f), Tooltip("Horizontal radius in which potential spawn positions are sampled.")]
		public float Radius = 5f;

		[System.NonSerialized]
		public List<Vector3> ValidPositions = new List<Vector3>();
	}

	[Header("Enemy")]
	[SerializeField, Tooltip("Enemy types available to this manager. Spawn weights are relative and do not need to add up to 1 or 100.")]
	private List<EnemySpawnEntry> enemyTypes = new List<EnemySpawnEntry>();

	// Retained so existing scenes automatically migrate their previous single-prefab assignment.
	[SerializeField, HideInInspector]
	private GameObject enemyPrefab;

	[SerializeField, Tooltip("Empty scene objects used as enemy spawn positions and rotations.")]
	private List<Transform> spawnPoints = new List<Transform>();

	[Header("Group Mode")]
	[SerializeField, Tooltip("Spawn from sampled circular areas instead of individual child spawn points.")]
	private bool useGroupMode;

	[SerializeField, Tooltip("Circular areas from which Group Mode samples potential spawn positions.")]
	private List<SpawnArea> spawnAreas = new List<SpawnArea>();

	[SerializeField, Min(1), Tooltip("Valid potential spawn positions sampled in each area when the manager awakens.")]
	private int positionsPerSpawnArea = 4;

	[SerializeField, Min(0f), Tooltip("Minimum distance a sampled position must have from a NavMesh edge or carved obstacle.")]
	private float minimumNavMeshEdgeClearance = 1f;

	[SerializeField, Range(0.6f, 0.7f), Tooltip("Areas closer than this fraction of the farthest usable area's distance are ignored unless more candidates are needed.")]
	private float minimumGroupAreaDistanceRatio = 0.65f;

	[SerializeField, Min(0f), Tooltip("Minimum horizontal distance required between the player and an actual Group Mode spawn position.")]
	private float minimumPlayerSpawnDistance = 10f;

	[SerializeField, Min(1), Tooltip("Random candidate attempts made for each requested position in a spawn area.")]
	private int samplingAttemptsPerPosition = 25;

	[SerializeField, Min(MinimumSpawnInterval), Tooltip("Scaled-time delay between enemies in a Group Mode spawn sequence.")]
	private float sequentialSpawnDelay = 0.1f;

	[SerializeField, Tooltip("Player used to rank spawn areas by distance. When empty, the scene PlayerController is used.")]
	private Transform groupModePlayer;

	[Header("Difficulty Profiles")]
	[SerializeField] private EndlessWaveDifficultyProfile easyDifficultyProfile;
	[SerializeField] private EndlessWaveDifficultyProfile mediumDifficultyProfile;
	[SerializeField] private EndlessWaveDifficultyProfile hardDifficultyProfile;

	[Header("Mode")]
	[SerializeField, Tooltip("When enabled, stop all spawning after the configured number of full waves. When disabled, spawning continues endlessly.")]
	private bool limitWaveCount;

	[SerializeField, Min(1), Tooltip("Number of full waves to spawn, including the immediate opening wave.")]
	private int numberOfWaves = 5;

	[Header("Capacity")]
	[SerializeField, Min(1), Tooltip("Maximum number of living enemies owned by this manager.")]
	private int maxActiveEnemies = 10;

	[SerializeField, Min(1), Tooltip("Number of enemies spawned simultaneously when enough capacity is available.")]
	private int waveSize = 3;

	[Header("Wave Timing")]
	[SerializeField, Min(MinimumSpawnInterval)]
	private float minWaveInterval = 3f;

	[SerializeField, Min(MinimumSpawnInterval)]
	private float maxWaveInterval = 6f;

	[Header("Trickle Timing")]
	[SerializeField, Min(MinimumSpawnInterval)]
	private float minTrickleInterval = 0.5f;

	[SerializeField, Min(MinimumSpawnInterval)]
	private float maxTrickleInterval = 1.5f;

	[Header("Cleanup")]
	[SerializeField, Min(0f), Tooltip("Seconds a dead enemy remains as a ragdoll before being returned to the pool.")]
	private float corpseLifetime = 5f;

	[Header("Pooling")]
	[SerializeField, Min(0), Tooltip("Enemies created up front per enabled enemy prefab so later waves do not need to instantiate them.")]
	private int prewarmPoolSize = 10;

	[SerializeField, Tooltip("Create additional pooled enemies if every prewarmed enemy is in use.")]
	private bool allowPoolExpansion = true;

	[SerializeField, Min(0.1f), Tooltip("Maximum distance used to snap an enemy spawn point onto the NavMesh.")]
	private float navMeshSpawnSampleRadius = 2f;

	[Header("Lifecycle")]
	[SerializeField, Tooltip("Begin spawning automatically when this component becomes enabled.")]
	private bool autoStart = true;

	[Header("Run Results")]
	[SerializeField] private GameObject clearResultsCanvas;
	[SerializeField] private TMP_Text killsText;
	[SerializeField] private TMP_Text timeText;
	[SerializeField] private TMP_Text difficultyText;
	[SerializeField, Min(0f)] private float clearResultsDelay = 10f;

	private readonly List<TrackedEnemy> trackedEnemies = new List<TrackedEnemy>();
	private readonly List<Transform> validSpawnPoints = new List<Transform>();
	private readonly List<Transform> waveCandidates = new List<Transform>();
	private readonly List<SpawnArea> usableSpawnAreas = new List<SpawnArea>();
	private readonly List<SpawnArea> selectedSpawnAreas = new List<SpawnArea>();
	private readonly List<GroupSpawnRequest> groupSpawnRequests = new List<GroupSpawnRequest>();
	private readonly Dictionary<GameObject, Queue<PooledEnemy>> availableEnemiesByPrefab = new Dictionary<GameObject, Queue<PooledEnemy>>();
	private readonly List<PooledEnemy> pooledEnemies = new List<PooledEnemy>();
	private readonly HashSet<Transform> warnedOffMeshSpawnPoints = new HashSet<Transform>();
	private readonly HashSet<SpawnArea> warnedInvalidSpawnAreas = new HashSet<SpawnArea>();
	private readonly HashSet<SpawnArea> previousWaveSpawnAreas = new HashSet<SpawnArea>();
	private readonly Queue<PendingActivation> pendingActivations = new Queue<PendingActivation>();
	private Coroutine spawnCoroutine;
	private Coroutine clearResultsCoroutine;
	private Transform poolRoot;
	private bool hasSpawnedOpeningWave;
	private bool hasStartedRun;
	private bool hasCompletedRun;
	private float runStartTime;
	private float completedRunTime;
	private RoomDifficulty activeDifficulty = RoomDifficulty.Easy;
	private float maximumEnemyAgentRadius;
	private bool lastGroupSequenceWasBuilt;

	public int ActiveEnemyCount { get; private set; }
	public int TrackedCorpseCount { get; private set; }
	public int WavesSpawned { get; private set; }
	public int EnemiesDefeated { get; private set; }
	public float CompletedRunTime => completedRunTime;
	public int AvailablePoolCount
	{
		get
		{
			int count = 0;
			foreach (Queue<PooledEnemy> availableEnemies in availableEnemiesByPrefab.Values)
			{
				count += availableEnemies.Count;
			}

			return count;
		}
	}
	public int TotalPoolCount => pooledEnemies.Count;
	public bool IsSpawning => spawnCoroutine != null;
	public bool HasReachedWaveLimit => limitWaveCount && WavesSpawned >= numberOfWaves;

	private enum EnemyState
	{
		Alive,
		Corpse
	}

	private enum PendingActivationPhase
	{
		Navigation,
		Decision
	}

	private sealed class TrackedEnemy
	{
		public PooledEnemy Enemy;
		public EnemyState State;
		public float CleanupTime;
	}

	private sealed class PooledEnemy
	{
		public GameObject SourcePrefab;
		public GameObject Root;
		public BodyController Body;
		public TransformState[] PoseTransforms;
		public RigidbodyState[] Rigidbodies;
		public JointState[] Joints;
		public ActiveRagdollController ActiveRagdoll;
		public NavMeshAgent NavMeshAgent;
		public AgentBehaviour GoapAgent;
		public NPCBrain Brain;
		public List<IEnemyPoolResettable> Resetters;
		public bool ActiveRagdollInitiallyEnabled;
		public bool NavMeshAgentInitiallyEnabled;
		public bool NavMeshAgentInitiallyUpdatesPosition;
		public bool NavMeshAgentInitiallyUpdatesRotation;
		public bool GoapAgentInitiallyEnabled;
		public bool HasBeenSpawned;
		public bool IsAvailable;
		public bool IsPendingActivation;
		public int ActivationVersion;
	}

	private sealed class PendingActivation
	{
		public PooledEnemy Enemy;
		public PendingActivationPhase Phase;
		public int EarliestFrame;
		public int Version;
	}

	private struct GroupSpawnRequest
	{
		public SpawnArea Area;
		public Vector3 PreferredPosition;
	}

	private struct GroupAreaCandidate
	{
		public SpawnArea Area;
		public Vector2 Direction;
		public float Distance;
	}

	private struct TransformState
	{
		public Transform Transform;
		public Vector3 LocalPosition;
		public Quaternion LocalRotation;
		public Vector3 LocalScale;
	}

	private struct RigidbodyState
	{
		public Rigidbody Rigidbody;
		public float Drag;
		public float AngularDrag;
		public bool IsKinematic;
		public bool UseGravity;
		public RigidbodyConstraints Constraints;
		public CollisionDetectionMode CollisionDetectionMode;
		public RigidbodyInterpolation Interpolation;
	}

	private struct JointState
	{
		public ConfigurableJoint Joint;
		public JointDrive AngularXDrive;
		public JointDrive AngularYZDrive;
		public JointDrive SlerpDrive;
	}

	private void Awake()
	{
		EnsureEnemyTypesInitialized();
		ApplySelectedDifficulty();
		ResetRunResults();
		RebuildSpawnPointsFromChildren();
		CacheMaximumEnemyAgentRadius();
		if (useGroupMode)
		{
			ResolveGroupModePlayer();
			SampleSpawnAreas();
		}
		EnsurePoolRoot();
		PrewarmPool();
	}

	private void ApplySelectedDifficulty()
	{
		RoomDifficulty selectedDifficulty = RoomDifficultySelection.Get();
		activeDifficulty = selectedDifficulty;
		EndlessWaveDifficultyProfile selectedProfile = GetDifficultyProfile(selectedDifficulty);

		if (selectedProfile == null && selectedDifficulty != RoomDifficulty.Easy)
		{
			Debug.LogWarning(
				$"No profile is assigned for {selectedDifficulty}; falling back to Easy.",
				this);
			activeDifficulty = RoomDifficulty.Easy;
			selectedProfile = easyDifficultyProfile;
		}

		if (selectedProfile == null)
		{
			Debug.LogError(
				$"{nameof(EndlessWaveManager)} has no usable difficulty profile. Inspector values will be used.",
				this);
			NormalizeRuntimeValues();
			return;
		}

		ApplyDifficultyProfile(selectedProfile);
	}

	private EndlessWaveDifficultyProfile GetDifficultyProfile(RoomDifficulty difficulty)
	{
		switch (difficulty)
		{
			case RoomDifficulty.Medium:
				return mediumDifficultyProfile;
			case RoomDifficulty.Hard:
				return hardDifficultyProfile;
			default:
				return easyDifficultyProfile;
		}
	}

	public void ApplyDifficultyProfile(EndlessWaveDifficultyProfile profile)
	{
		if (profile == null)
		{
			Debug.LogError("Cannot apply a null endless-wave difficulty profile.", this);
			return;
		}

		limitWaveCount = profile.LimitWaveCount;
		numberOfWaves = profile.NumberOfWaves;
		maxActiveEnemies = profile.MaxActiveEnemies;
		waveSize = profile.WaveSize;
		minWaveInterval = profile.MinWaveInterval;
		maxWaveInterval = profile.MaxWaveInterval;
		minTrickleInterval = profile.MinTrickleInterval;
		maxTrickleInterval = profile.MaxTrickleInterval;
		NormalizeRuntimeValues();
	}

	private void RebuildSpawnPointsFromChildren()
	{
		if (spawnPoints == null)
		{
			spawnPoints = new List<Transform>();
		}
		else
		{
			spawnPoints.Clear();
		}

		for (int i = 0; i < transform.childCount; i++)
		{
			Transform child = transform.GetChild(i);
			if (child == poolRoot || child.name == "Enemy Pool" || IsSpawnAreaCenter(child))
			{
				continue;
			}

			spawnPoints.Add(child);
		}
	}

	private bool IsSpawnAreaCenter(Transform candidate)
	{
		if (candidate == null || spawnAreas == null)
		{
			return false;
		}

		for (int i = 0; i < spawnAreas.Count; i++)
		{
			SpawnArea area = spawnAreas[i];
			if (area != null && area.Center == candidate)
			{
				return true;
			}
		}

		return false;
	}

	private void CacheMaximumEnemyAgentRadius()
	{
		maximumEnemyAgentRadius = 0f;
		if (enemyTypes == null)
		{
			return;
		}

		HashSet<GameObject> inspectedPrefabs = new HashSet<GameObject>();
		for (int i = 0; i < enemyTypes.Count; i++)
		{
			EnemySpawnEntry enemyType = enemyTypes[i];
			if (!IsEnemyTypeEnabled(enemyType) || !inspectedPrefabs.Add(enemyType.Prefab))
			{
				continue;
			}

			NavMeshAgent agent = enemyType.Prefab.GetComponentInChildren<NavMeshAgent>(true);
			if (agent != null)
			{
				maximumEnemyAgentRadius = Mathf.Max(maximumEnemyAgentRadius, agent.radius);
			}
		}
	}

	private void ResolveGroupModePlayer()
	{
		if (groupModePlayer != null)
		{
			return;
		}

		PlayerController playerController = FindObjectOfType<PlayerController>();
		if (playerController != null)
		{
			groupModePlayer = playerController.transform;
		}
	}

	private void SampleSpawnAreas()
	{
		usableSpawnAreas.Clear();
		warnedInvalidSpawnAreas.Clear();
		if (spawnAreas == null)
		{
			return;
		}

		int attemptLimit = positionsPerSpawnArea * samplingAttemptsPerPosition;
		for (int areaIndex = 0; areaIndex < spawnAreas.Count; areaIndex++)
		{
			SpawnArea area = spawnAreas[areaIndex];
			if (area == null)
			{
				continue;
			}

			if (area.ValidPositions == null)
			{
				area.ValidPositions = new List<Vector3>();
			}
			else
			{
				area.ValidPositions.Clear();
			}

			if (area.Center == null || area.Radius <= 0f)
			{
				continue;
			}

			for (int attempt = 0; attempt < attemptLimit && area.ValidPositions.Count < positionsPerSpawnArea; attempt++)
			{
				Vector2 offset = Random.insideUnitCircle * area.Radius;
				Vector3 rawPosition = area.Center.position + new Vector3(offset.x, 0f, offset.y);
				if (TryValidateGroupPosition(area, rawPosition, navMeshSpawnSampleRadius, true, out Vector3 validPosition))
				{
					area.ValidPositions.Add(validPosition);
				}
			}

			if (area.ValidPositions.Count > 0)
			{
				usableSpawnAreas.Add(area);
			}

			if (area.ValidPositions.Count < positionsPerSpawnArea)
			{
				string areaName = area.Center != null ? area.Center.name : $"Element {areaIndex}";
				Debug.LogWarning(
					$"{nameof(EndlessWaveManager)} sampled {area.ValidPositions.Count} of {positionsPerSpawnArea} requested positions in spawn area '{areaName}'.",
					area.Center != null ? (UnityEngine.Object)area.Center : this);
			}
		}
	}

	private bool TryValidateGroupPosition(
		SpawnArea area,
		Vector3 position,
		float sampleRadius,
		bool enforceSeparation,
		out Vector3 validPosition)
	{
		validPosition = position;
		if (area == null || area.Center == null || area.Radius <= 0f)
		{
			return false;
		}

		if (!NavMesh.SamplePosition(position, out NavMeshHit hit, sampleRadius, NavMesh.AllAreas))
		{
			return false;
		}

		validPosition = hit.position;
		Vector3 horizontalOffset = validPosition - area.Center.position;
		horizontalOffset.y = 0f;
		if (horizontalOffset.sqrMagnitude > area.Radius * area.Radius)
		{
			return false;
		}

		float requiredClearance = Mathf.Max(minimumNavMeshEdgeClearance, maximumEnemyAgentRadius);
		if (requiredClearance > 0f)
		{
			if (!NavMesh.FindClosestEdge(validPosition, out NavMeshHit edgeHit, NavMesh.AllAreas)
				|| edgeHit.distance < requiredClearance)
			{
				return false;
			}
		}

		if (!enforceSeparation || area.ValidPositions == null || maximumEnemyAgentRadius <= 0f)
		{
			return true;
		}

		float minimumSeparation = maximumEnemyAgentRadius * 2f;
		float minimumSeparationSqr = minimumSeparation * minimumSeparation;
		for (int i = 0; i < area.ValidPositions.Count; i++)
		{
			Vector3 separation = validPosition - area.ValidPositions[i];
			separation.y = 0f;
			if (separation.sqrMagnitude < minimumSeparationSqr)
			{
				return false;
			}
		}

		return true;
	}

	private void OnEnable()
	{
		if (autoStart)
		{
			StartSpawning();
		}
	}

	private void Update()
	{
		AdvancePendingActivation();
		UpdateTrackedEnemies();
	}

	private void OnDisable()
	{
		StopSpawning();
		CompletePendingActivationsImmediately();
	}

	private void OnDestroy()
	{
		if (clearResultsCoroutine != null)
		{
			StopCoroutine(clearResultsCoroutine);
			clearResultsCoroutine = null;
		}

		for (int i = pooledEnemies.Count - 1; i >= 0; i--)
		{
			PooledEnemy enemy = pooledEnemies[i];
			if (enemy != null && enemy.Root != null)
			{
				Destroy(enemy.Root);
			}
		}

		trackedEnemies.Clear();
		usableSpawnAreas.Clear();
		selectedSpawnAreas.Clear();
		groupSpawnRequests.Clear();
		previousWaveSpawnAreas.Clear();
		pendingActivations.Clear();
		availableEnemiesByPrefab.Clear();
		pooledEnemies.Clear();
		ActiveEnemyCount = 0;
		TrackedCorpseCount = 0;
	}

	private void OnValidate()
	{
		EnsureEnemyTypesInitialized();
		numberOfWaves = Mathf.Max(1, numberOfWaves);
		maxActiveEnemies = Mathf.Max(1, maxActiveEnemies);
		waveSize = Mathf.Clamp(waveSize, 1, maxActiveEnemies);
		corpseLifetime = Mathf.Max(0f, corpseLifetime);
		prewarmPoolSize = Mathf.Max(0, prewarmPoolSize);
		navMeshSpawnSampleRadius = Mathf.Max(0.1f, navMeshSpawnSampleRadius);
		clearResultsDelay = Mathf.Max(0f, clearResultsDelay);
		positionsPerSpawnArea = Mathf.Max(1, positionsPerSpawnArea);
		minimumNavMeshEdgeClearance = Mathf.Max(0f, minimumNavMeshEdgeClearance);
		minimumGroupAreaDistanceRatio = Mathf.Clamp(minimumGroupAreaDistanceRatio, 0.6f, 0.7f);
		minimumPlayerSpawnDistance = Mathf.Max(0f, minimumPlayerSpawnDistance);
		samplingAttemptsPerPosition = Mathf.Max(1, samplingAttemptsPerPosition);
		sequentialSpawnDelay = Mathf.Max(MinimumSpawnInterval, sequentialSpawnDelay);

		if (spawnAreas == null)
		{
			spawnAreas = new List<SpawnArea>();
		}

		for (int i = 0; i < spawnAreas.Count; i++)
		{
			SpawnArea area = spawnAreas[i];
			if (area != null)
			{
				area.Radius = Mathf.Max(0.1f, area.Radius);
			}
		}

		NormalizeIntervalRange(ref minWaveInterval, ref maxWaveInterval);
		NormalizeIntervalRange(ref minTrickleInterval, ref maxTrickleInterval);

		int assignedSpawnPointCount = CountAssignedSpawnPoints();
		if (!useGroupMode && assignedSpawnPointCount > 0)
		{
			waveSize = Mathf.Min(waveSize, assignedSpawnPointCount);
		}
	}

	public void StartSpawning()
	{
		if (spawnCoroutine != null || !isActiveAndEnabled)
		{
			return;
		}

		if (!TryValidateConfiguration(out string validationError))
		{
			Debug.LogError($"{nameof(EndlessWaveManager)} cannot start: {validationError}", this);
			return;
		}

		if (!hasStartedRun)
		{
			hasStartedRun = true;
			runStartTime = Time.unscaledTime;
		}

		if (useGroupMode)
		{
			if (!HasReachedWaveLimit)
			{
				spawnCoroutine = StartCoroutine(GroupSpawnLoop());
			}
			return;
		}

		if (!hasSpawnedOpeningWave && !HasReachedWaveLimit)
		{
			hasSpawnedOpeningWave = true;
			SpawnWaveAndRecord(GetEffectiveWaveSize());
		}

		if (HasReachedWaveLimit)
		{
			return;
		}

		spawnCoroutine = StartCoroutine(SpawnLoop());
	}

	public void StopSpawning()
	{
		if (spawnCoroutine == null)
		{
			return;
		}

		StopCoroutine(spawnCoroutine);
		spawnCoroutine = null;
	}

	private IEnumerator SpawnLoop()
	{
		while (true)
		{
			if (HasReachedWaveLimit)
			{
				spawnCoroutine = null;
				yield break;
			}

			if (ActiveEnemyCount >= maxActiveEnemies)
			{
				yield return null;
				continue;
			}

			RefreshValidSpawnPoints();
			if (validSpawnPoints.Count == 0)
			{
				Debug.LogError($"{nameof(EndlessWaveManager)} stopped because it has no valid spawn points.", this);
				spawnCoroutine = null;
				yield break;
			}

			int capacity = maxActiveEnemies - ActiveEnemyCount;
			int effectiveWaveSize = GetEffectiveWaveSize();
			bool canSpawnWave = capacity >= effectiveWaveSize;
			float delay = canSpawnWave
				? Random.Range(minWaveInterval, maxWaveInterval)
				: Random.Range(minTrickleInterval, maxTrickleInterval);

			yield return new WaitForSeconds(delay);

			// Counts and scene references may have changed during the delay.
			RefreshValidSpawnPoints();
			if (validSpawnPoints.Count == 0)
			{
				Debug.LogError($"{nameof(EndlessWaveManager)} stopped because it has no valid spawn points.", this);
				spawnCoroutine = null;
				yield break;
			}

			capacity = maxActiveEnemies - ActiveEnemyCount;
			if (capacity <= 0)
			{
				continue;
			}

			effectiveWaveSize = GetEffectiveWaveSize();
			if (capacity >= effectiveWaveSize)
			{
				SpawnWaveAndRecord(effectiveWaveSize);
			}
			else
			{
				SpawnTrickle();
			}
		}
	}

	private IEnumerator GroupSpawnLoop()
	{
		if (!hasSpawnedOpeningWave && !HasReachedWaveLimit)
		{
			yield return SpawnGroupSequence(Mathf.Clamp(waveSize, 1, maxActiveEnemies), true);
			if (!lastGroupSequenceWasBuilt)
			{
				spawnCoroutine = null;
				yield break;
			}
			hasSpawnedOpeningWave = true;
			WavesSpawned++;
		}

		while (true)
		{
			if (HasReachedWaveLimit)
			{
				spawnCoroutine = null;
				yield break;
			}

			if (ActiveEnemyCount >= maxActiveEnemies)
			{
				yield return null;
				continue;
			}

			if (!RefreshUsableSpawnAreas())
			{
				Debug.LogError($"{nameof(EndlessWaveManager)} stopped because Group Mode has no usable spawn areas.", this);
				spawnCoroutine = null;
				yield break;
			}

			int capacity = maxActiveEnemies - ActiveEnemyCount;
			int effectiveWaveSize = Mathf.Clamp(waveSize, 1, maxActiveEnemies);
			bool canSpawnWave = capacity >= effectiveWaveSize;
			float delay = canSpawnWave
				? Random.Range(minWaveInterval, maxWaveInterval)
				: Random.Range(minTrickleInterval, maxTrickleInterval);

			yield return new WaitForSeconds(delay);

			if (!RefreshUsableSpawnAreas())
			{
				Debug.LogError($"{nameof(EndlessWaveManager)} stopped because Group Mode has no usable spawn areas.", this);
				spawnCoroutine = null;
				yield break;
			}

			capacity = maxActiveEnemies - ActiveEnemyCount;
			if (capacity <= 0)
			{
				continue;
			}

			effectiveWaveSize = Mathf.Clamp(waveSize, 1, maxActiveEnemies);
			if (capacity >= effectiveWaveSize)
			{
				yield return SpawnGroupSequence(effectiveWaveSize, true);
				if (!lastGroupSequenceWasBuilt)
				{
					spawnCoroutine = null;
					yield break;
				}
				WavesSpawned++;
			}
			else
			{
				yield return SpawnGroupSequence(1, false);
			}
		}
	}

	private IEnumerator SpawnGroupSequence(int count, bool isFullWave)
	{
		lastGroupSequenceWasBuilt = false;
		if (!BuildGroupSpawnRequests(count, isFullWave))
		{
			yield break;
		}
		lastGroupSequenceWasBuilt = true;

		bool delayBeforeNextAttempt = false;
		for (int i = 0; i < groupSpawnRequests.Count; i++)
		{
			if (ActiveEnemyCount >= maxActiveEnemies)
			{
				yield break;
			}

			if (delayBeforeNextAttempt && sequentialSpawnDelay > 0f)
			{
				yield return new WaitForSeconds(sequentialSpawnDelay);
				delayBeforeNextAttempt = false;
				if (ActiveEnemyCount >= maxActiveEnemies)
				{
					yield break;
				}
			}

			GroupSpawnRequest request = groupSpawnRequests[i];
			if (!TryResolveGroupSpawnPosition(request, out SpawnArea resolvedArea, out Vector3 spawnPosition))
			{
				WarnInvalidSpawnArea(request.Area);
				continue;
			}

			if (resolvedArea != null
				&& resolvedArea.Center != null
				&& SpawnEnemy(spawnPosition, resolvedArea.Center.rotation, resolvedArea.Center))
			{
				delayBeforeNextAttempt = true;
			}
		}

		if (isFullWave)
		{
			previousWaveSpawnAreas.Clear();
			for (int i = 0; i < selectedSpawnAreas.Count; i++)
			{
				previousWaveSpawnAreas.Add(selectedSpawnAreas[i]);
			}
		}
	}

	private void SpawnWaveAndRecord(int count)
	{
		SpawnWave(count);
		WavesSpawned++;
	}

	private void SpawnWave(int count)
	{
		waveCandidates.Clear();
		waveCandidates.AddRange(validSpawnPoints);

		int spawnedCount = 0;
		while (spawnedCount < count && waveCandidates.Count > 0 && ActiveEnemyCount < maxActiveEnemies)
		{
			int candidateIndex = Random.Range(0, waveCandidates.Count);
			Transform spawnPoint = waveCandidates[candidateIndex];

			int lastIndex = waveCandidates.Count - 1;
			waveCandidates[candidateIndex] = waveCandidates[lastIndex];
			waveCandidates.RemoveAt(lastIndex);

			if (SpawnEnemy(spawnPoint))
			{
				spawnedCount++;
			}
		}
	}

	private void SpawnTrickle()
	{
		if (validSpawnPoints.Count == 0 || ActiveEnemyCount >= maxActiveEnemies)
		{
			return;
		}

		Transform spawnPoint = validSpawnPoints[Random.Range(0, validSpawnPoints.Count)];
		SpawnEnemy(spawnPoint);
	}

	private bool RefreshUsableSpawnAreas()
	{
		usableSpawnAreas.Clear();
		if (spawnAreas == null)
		{
			return false;
		}

		for (int i = 0; i < spawnAreas.Count; i++)
		{
			SpawnArea area = spawnAreas[i];
			if (area != null
				&& area.Center != null
				&& area.ValidPositions != null
				&& area.ValidPositions.Count > 0)
			{
				usableSpawnAreas.Add(area);
			}
		}

		return usableSpawnAreas.Count > 0;
	}

	private bool BuildGroupSpawnRequests(int count, bool isFullWave)
	{
		groupSpawnRequests.Clear();
		selectedSpawnAreas.Clear();
		if (count <= 0 || !RefreshUsableSpawnAreas())
		{
			return false;
		}

		ResolveGroupModePlayer();
		if (groupModePlayer == null)
		{
			Debug.LogError($"{nameof(EndlessWaveManager)} cannot build a Group Mode spawn because no player was found.", this);
			return false;
		}

		Vector3 playerPosition = groupModePlayer.position;
		SelectSurroundingSpawnAreas(playerPosition, isFullWave);
		if (selectedSpawnAreas.Count == 0)
		{
			return false;
		}

		int[] assignments = new int[selectedSpawnAreas.Count];
		int remaining = count;
		if (count >= selectedSpawnAreas.Count)
		{
			for (int i = 0; i < assignments.Length; i++)
			{
				assignments[i] = 1;
				remaining--;
			}
		}
		else
		{
			List<int> areaIndices = new List<int>(selectedSpawnAreas.Count);
			for (int i = 0; i < selectedSpawnAreas.Count; i++)
			{
				areaIndices.Add(i);
			}

			Shuffle(areaIndices);
			for (int i = 0; i < remaining; i++)
			{
				assignments[areaIndices[i]] = 1;
			}
			remaining = 0;
		}

		while (remaining > 0)
		{
			assignments[Random.Range(0, assignments.Length)]++;
			remaining--;
		}

		for (int areaIndex = 0; areaIndex < selectedSpawnAreas.Count; areaIndex++)
		{
			SpawnArea area = selectedSpawnAreas[areaIndex];
			int assignmentCount = assignments[areaIndex];
			if (assignmentCount <= 0 || area.ValidPositions.Count == 0)
			{
				continue;
			}

			List<Vector3> positionCycle = new List<Vector3>(area.ValidPositions);
			for (int spawnIndex = 0; spawnIndex < assignmentCount; spawnIndex++)
			{
				if (spawnIndex % positionCycle.Count == 0)
				{
					Shuffle(positionCycle);
				}

				groupSpawnRequests.Add(new GroupSpawnRequest
				{
					Area = area,
					PreferredPosition = positionCycle[spawnIndex % positionCycle.Count]
				});
			}
		}

		Shuffle(groupSpawnRequests);
		return groupSpawnRequests.Count > 0;
	}

	private void SelectSurroundingSpawnAreas(Vector3 playerPosition, bool excludePreviousWaveAreas)
	{
		selectedSpawnAreas.Clear();
		List<GroupAreaCandidate> allCandidates = new List<GroupAreaCandidate>(usableSpawnAreas.Count);
		float farthestDistance = 0f;
		for (int i = 0; i < usableSpawnAreas.Count; i++)
		{
			SpawnArea area = usableSpawnAreas[i];
			if (excludePreviousWaveAreas && previousWaveSpawnAreas.Contains(area))
			{
				continue;
			}

			Vector3 offset = area.Center.position - playerPosition;
			Vector2 direction = new Vector2(offset.x, offset.z);
			float distance = direction.magnitude;
			farthestDistance = Mathf.Max(farthestDistance, distance);
			allCandidates.Add(new GroupAreaCandidate
			{
				Area = area,
				Direction = direction,
				Distance = distance
			});
		}

		int targetCount = Mathf.Min((usableSpawnAreas.Count + 1) / 2, allCandidates.Count);
		if (targetCount <= 0)
		{
			return;
		}

		float minimumPreferredDistance = farthestDistance * minimumGroupAreaDistanceRatio;
		List<GroupAreaCandidate> candidatePool = new List<GroupAreaCandidate>(allCandidates.Count);
		for (int i = 0; i < allCandidates.Count; i++)
		{
			if (allCandidates[i].Distance >= minimumPreferredDistance)
			{
				candidatePool.Add(allCandidates[i]);
			}
		}

		if (candidatePool.Count < targetCount)
		{
			allCandidates.Sort((left, right) => right.Distance.CompareTo(left.Distance));
			for (int i = 0; i < allCandidates.Count && candidatePool.Count < targetCount; i++)
			{
				GroupAreaCandidate candidate = allCandidates[i];
				if (candidate.Distance < minimumPreferredDistance)
				{
					candidatePool.Add(candidate);
				}
			}
		}

		List<GroupAreaCandidate> selectedCandidates = new List<GroupAreaCandidate>(targetCount);
		int farthestIndex = 0;
		for (int i = 1; i < candidatePool.Count; i++)
		{
			if (candidatePool[i].Distance > candidatePool[farthestIndex].Distance)
			{
				farthestIndex = i;
			}
		}

		selectedCandidates.Add(candidatePool[farthestIndex]);
		candidatePool.RemoveAt(farthestIndex);

		while (selectedCandidates.Count < targetCount && candidatePool.Count > 0)
		{
			int bestIndex = 0;
			float bestScore = float.NegativeInfinity;
			for (int candidateIndex = 0; candidateIndex < candidatePool.Count; candidateIndex++)
			{
				GroupAreaCandidate candidate = candidatePool[candidateIndex];
				float normalizedDistance = farthestDistance > Mathf.Epsilon
					? candidate.Distance / farthestDistance
					: 0f;
				float minimumAngularSeparation = 180f;
				for (int selectedIndex = 0; selectedIndex < selectedCandidates.Count; selectedIndex++)
				{
					float separation = Vector2.Angle(candidate.Direction, selectedCandidates[selectedIndex].Direction);
					minimumAngularSeparation = Mathf.Min(minimumAngularSeparation, separation);
				}

				float normalizedAngularSeparation = minimumAngularSeparation / 180f;
				float score = normalizedDistance * GroupAreaDistanceScoreWeight
					+ normalizedAngularSeparation * GroupAreaAngularScoreWeight
					+ Random.Range(0f, GroupAreaScoreJitter);
				if (score > bestScore)
				{
					bestScore = score;
					bestIndex = candidateIndex;
				}
			}

			selectedCandidates.Add(candidatePool[bestIndex]);
			candidatePool.RemoveAt(bestIndex);
		}

		for (int i = 0; i < selectedCandidates.Count; i++)
		{
			selectedSpawnAreas.Add(selectedCandidates[i].Area);
		}
	}

	private bool TryResolveGroupSpawnPosition(
		GroupSpawnRequest request,
		out SpawnArea resolvedArea,
		out Vector3 spawnPosition)
	{
		resolvedArea = request.Area;
		spawnPosition = request.PreferredPosition;
		ResolveGroupModePlayer();
		if (groupModePlayer == null)
		{
			return false;
		}

		if (TryResolveSafePositionInArea(request.Area, request.PreferredPosition, out spawnPosition))
		{
			return true;
		}

		int fallbackStartIndex = selectedSpawnAreas.Count > 0
			? Random.Range(0, selectedSpawnAreas.Count)
			: 0;
		for (int offset = 0; offset < selectedSpawnAreas.Count; offset++)
		{
			int areaIndex = (fallbackStartIndex + offset) % selectedSpawnAreas.Count;
			SpawnArea fallbackArea = selectedSpawnAreas[areaIndex];
			if (fallbackArea == request.Area
				|| fallbackArea == null
				|| fallbackArea.ValidPositions == null
				|| fallbackArea.ValidPositions.Count == 0)
			{
				continue;
			}

			Vector3 fallbackPreferredPosition = fallbackArea.ValidPositions[
				Random.Range(0, fallbackArea.ValidPositions.Count)];
			if (TryResolveSafePositionInArea(
				fallbackArea,
				fallbackPreferredPosition,
				out spawnPosition))
			{
				resolvedArea = fallbackArea;
				return true;
			}
		}

		resolvedArea = null;
		return false;
	}

	private bool TryResolveSafePositionInArea(
		SpawnArea area,
		Vector3 preferredPosition,
		out Vector3 spawnPosition)
	{
		spawnPosition = preferredPosition;
		if (area == null || area.Center == null || area.ValidPositions == null || area.ValidPositions.Count == 0)
		{
			return false;
		}

		if (TryValidateGroupPosition(
				area,
				preferredPosition,
				GroupPositionRevalidationRadius,
				false,
				out spawnPosition)
			&& IsFarEnoughFromPlayer(spawnPosition))
		{
			warnedInvalidSpawnAreas.Remove(area);
			return true;
		}

		int startIndex = Random.Range(0, area.ValidPositions.Count);
		for (int offset = 0; offset < area.ValidPositions.Count; offset++)
		{
			int index = (startIndex + offset) % area.ValidPositions.Count;
			if (TryValidateGroupPosition(
				area,
				area.ValidPositions[index],
				GroupPositionRevalidationRadius,
				false,
				out spawnPosition)
				&& IsFarEnoughFromPlayer(spawnPosition))
			{
				warnedInvalidSpawnAreas.Remove(area);
				return true;
			}
		}

		return false;
	}

	private bool IsFarEnoughFromPlayer(Vector3 position)
	{
		if (minimumPlayerSpawnDistance <= 0f)
		{
			return true;
		}

		if (groupModePlayer == null)
		{
			return false;
		}

		Vector3 offset = position - groupModePlayer.position;
		offset.y = 0f;
		return offset.sqrMagnitude >= minimumPlayerSpawnDistance * minimumPlayerSpawnDistance;
	}

	private void WarnInvalidSpawnArea(SpawnArea area)
	{
		if (area == null || !warnedInvalidSpawnAreas.Add(area))
		{
			return;
		}

		string areaName = area.Center != null ? area.Center.name : "Missing Center";
		Debug.LogWarning(
			$"{nameof(EndlessWaveManager)} skipped a Group Mode spawn assigned to area '{areaName}' because no selected area had a NavMesh-valid cached position at least {minimumPlayerSpawnDistance:0.##} units from the player.",
			area.Center != null ? (UnityEngine.Object)area.Center : this);
	}

	private static void Shuffle<T>(IList<T> values)
	{
		for (int i = values.Count - 1; i > 0; i--)
		{
			int swapIndex = Random.Range(0, i + 1);
			T value = values[i];
			values[i] = values[swapIndex];
			values[swapIndex] = value;
		}
	}

	private bool SpawnEnemy(Transform spawnPoint)
	{
		if (spawnPoint == null)
		{
			return false;
		}

		return SpawnEnemy(spawnPoint.position, spawnPoint.rotation, spawnPoint);
	}

	private bool SpawnEnemy(Vector3 spawnPosition, Quaternion spawnRotation, Transform warningContext)
	{
		if (ActiveEnemyCount >= maxActiveEnemies)
		{
			return false;
		}

		EnemySpawnEntry selectedEnemyType = SelectEnemyType();
		if (selectedEnemyType == null || selectedEnemyType.Prefab == null)
		{
			return false;
		}

		PooledEnemy enemy = TakeFromPool(selectedEnemyType.Prefab);
		if (enemy == null)
		{
			return false;
		}

		PrepareEnemyForSpawn(enemy, spawnPosition, spawnRotation, warningContext);

		trackedEnemies.Add(new TrackedEnemy
		{
			Enemy = enemy,
			State = EnemyState.Alive
		});

		ActiveEnemyCount++;
		return true;
	}

	private void UpdateTrackedEnemies()
	{
		for (int i = trackedEnemies.Count - 1; i >= 0; i--)
		{
			TrackedEnemy enemy = trackedEnemies[i];
			PooledEnemy pooledEnemy = enemy.Enemy;

			if (pooledEnemy == null || pooledEnemy.Root == null)
			{
				RemoveTrackedEnemyAt(i, enemy.State);
				continue;
			}

			if (enemy.State == EnemyState.Alive)
			{
				if (pooledEnemy.Body == null)
				{
					ReturnToPool(pooledEnemy);
					RemoveTrackedEnemyAt(i, EnemyState.Alive);
					continue;
				}

				if (pooledEnemy.Body.isDead)
				{
					CancelPendingActivation(pooledEnemy);
					enemy.State = EnemyState.Corpse;
					enemy.CleanupTime = Time.time + corpseLifetime;
					ActiveEnemyCount = Mathf.Max(0, ActiveEnemyCount - 1);
					TrackedCorpseCount++;
					EnemiesDefeated++;
				}
			}

			if (enemy.State == EnemyState.Corpse && Time.time >= enemy.CleanupTime)
			{
				ReturnToPool(pooledEnemy);
				RemoveTrackedEnemyAt(i, EnemyState.Corpse);
			}
		}

		TryCompleteRun();
	}

	private void ResetRunResults()
	{
		hasStartedRun = false;
		hasCompletedRun = false;
		runStartTime = 0f;
		completedRunTime = 0f;
		EnemiesDefeated = 0;

		if (clearResultsCanvas != null)
		{
			clearResultsCanvas.SetActive(false);
		}
	}

	private void TryCompleteRun()
	{
		if (!hasStartedRun
			|| hasCompletedRun
			|| !HasReachedWaveLimit
			|| ActiveEnemyCount > 0)
		{
			return;
		}

		hasCompletedRun = true;
		completedRunTime = Mathf.Max(0f, Time.unscaledTime - runStartTime);
		clearResultsCoroutine = StartCoroutine(ShowClearResultsAfterDelay());
	}

	private IEnumerator ShowClearResultsAfterDelay()
	{
		if (clearResultsDelay > 0f)
		{
			yield return new WaitForSecondsRealtime(clearResultsDelay);
		}

		if (killsText != null)
		{
			killsText.text = $"Kills: {EnemiesDefeated}";
		}

		if (timeText != null)
		{
			int minutes = Mathf.FloorToInt(completedRunTime / 60f);
			float seconds = completedRunTime - minutes * 60f;
			timeText.text = $"Time: {minutes:00}:{seconds:00.00}";
		}

		if (difficultyText != null)
		{
			difficultyText.text = $"Difficulty: {activeDifficulty}";
		}

		if (clearResultsCanvas != null)
		{
			clearResultsCanvas.SetActive(true);
		}

		clearResultsCoroutine = null;
	}

	private void RemoveTrackedEnemyAt(int index, EnemyState state)
	{
		trackedEnemies.RemoveAt(index);
		if (state == EnemyState.Alive)
		{
			ActiveEnemyCount = Mathf.Max(0, ActiveEnemyCount - 1);
		}
		else
		{
			TrackedCorpseCount = Mathf.Max(0, TrackedCorpseCount - 1);
		}
	}

	private void EnsurePoolRoot()
	{
		if (poolRoot != null)
		{
			return;
		}

		GameObject rootObject = new GameObject("Enemy Pool");
		poolRoot = rootObject.transform;
		poolRoot.SetParent(transform, false);
	}

	private void PrewarmPool()
	{
		EnsureEnemyTypesInitialized();
		HashSet<GameObject> prewarmedPrefabs = new HashSet<GameObject>();
		for (int enemyTypeIndex = 0; enemyTypeIndex < enemyTypes.Count; enemyTypeIndex++)
		{
			EnemySpawnEntry enemyType = enemyTypes[enemyTypeIndex];
			if (!IsEnemyTypeEnabled(enemyType)
				|| enemyType.Prefab.GetComponentInChildren<BodyController>(true) == null
				|| !prewarmedPrefabs.Add(enemyType.Prefab))
			{
				continue;
			}

			for (int i = 0; i < prewarmPoolSize; i++)
			{
				if (CreatePooledEnemy(enemyType.Prefab) == null)
				{
					break;
				}
			}
		}
	}

	private PooledEnemy TakeFromPool(GameObject sourcePrefab)
	{
		Queue<PooledEnemy> availableEnemies = GetAvailableQueue(sourcePrefab);
		while (availableEnemies.Count > 0)
		{
			PooledEnemy enemy = availableEnemies.Dequeue();
			if (enemy != null && enemy.Root != null)
			{
				enemy.IsAvailable = false;
				return enemy;
			}
		}

		if (!allowPoolExpansion)
		{
			return null;
		}

		PooledEnemy expandedEnemy = CreatePooledEnemy(sourcePrefab);
		if (expandedEnemy == null)
		{
			return null;
		}

		// Newly created entries are queued by CreatePooledEnemy.
		return TakeFromPool(sourcePrefab);
	}

	private PooledEnemy CreatePooledEnemy(GameObject sourcePrefab)
	{
		if (sourcePrefab == null)
		{
			return null;
		}

		EnsurePoolRoot();
		GameObject enemyRoot = Instantiate(sourcePrefab, poolRoot);
		BodyController body = enemyRoot.GetComponentInChildren<BodyController>(true);
		if (body == null)
		{
			Debug.LogError($"Enemy prefab '{sourcePrefab.name}' has no {nameof(BodyController)} in its hierarchy.", sourcePrefab);
			Destroy(enemyRoot);
			return null;
		}

		ActiveRagdollController activeRagdoll = enemyRoot.GetComponentInChildren<ActiveRagdollController>(true);
		ProceduralAnimation proceduralAnimation = enemyRoot.GetComponentInChildren<ProceduralAnimation>(true);
		RigidbodyState[] rigidbodyStates = CaptureRigidbodies(enemyRoot);
		PooledEnemy enemy = new PooledEnemy
		{
			SourcePrefab = sourcePrefab,
			Root = enemyRoot,
			Body = body,
			PoseTransforms = CaptureTargetedPose(enemyRoot, rigidbodyStates, body, activeRagdoll, proceduralAnimation),
			Rigidbodies = rigidbodyStates,
			Joints = CaptureJoints(enemyRoot),
			ActiveRagdoll = activeRagdoll,
			NavMeshAgent = enemyRoot.GetComponentInChildren<NavMeshAgent>(true),
			GoapAgent = enemyRoot.GetComponentInChildren<AgentBehaviour>(true),
			Brain = enemyRoot.GetComponentInChildren<NPCBrain>(true),
			Resetters = FindPoolResettables(enemyRoot),
			IsAvailable = true
		};
		enemy.ActiveRagdollInitiallyEnabled = enemy.ActiveRagdoll != null && enemy.ActiveRagdoll.enabled;
		enemy.NavMeshAgentInitiallyEnabled = enemy.NavMeshAgent != null && enemy.NavMeshAgent.enabled;
		enemy.NavMeshAgentInitiallyUpdatesPosition = enemy.NavMeshAgent != null && enemy.NavMeshAgent.updatePosition;
		enemy.NavMeshAgentInitiallyUpdatesRotation = enemy.NavMeshAgent != null && enemy.NavMeshAgent.updateRotation;
		enemy.GoapAgentInitiallyEnabled = enemy.GoapAgent != null && enemy.GoapAgent.enabled;

		enemyRoot.SetActive(false);
		pooledEnemies.Add(enemy);
		GetAvailableQueue(sourcePrefab).Enqueue(enemy);
		return enemy;
	}

	private void PrepareEnemyForSpawn(
		PooledEnemy enemy,
		Vector3 requestedPosition,
		Quaternion requestedRotation,
		Transform warningContext)
	{
		enemy.Root.SetActive(false);
		enemy.Root.transform.SetParent(null, true);
		bool isReusedEnemy = enemy.HasBeenSpawned;
		Vector3 spawnPosition = ResolveNavMeshSpawnPosition(enemy, requestedPosition, warningContext);

		if (isReusedEnemy)
		{
			CancelPendingActivation(enemy);
			RestoreTargetedState(enemy);
			if (enemy.Brain != null)
			{
				enemy.Brain.enabled = false;
			}
			if (enemy.GoapAgent != null)
			{
				enemy.GoapAgent.enabled = false;
			}
			if (enemy.NavMeshAgent != null)
			{
				enemy.NavMeshAgent.enabled = false;
			}
			enemy.Body.PrepareForPoolActivation();
		}

		enemy.Root.transform.SetPositionAndRotation(spawnPosition, requestedRotation);
		enemy.Root.SetActive(true);

		if (isReusedEnemy)
		{
			ResetEnemyForPoolReusePhaseOne(enemy);
			QueuePendingActivation(enemy);
		}

		enemy.HasBeenSpawned = true;
	}

	private Vector3 ResolveNavMeshSpawnPosition(PooledEnemy enemy, Vector3 requestedPosition, Transform warningContext)
	{
		if (enemy.NavMeshAgent == null)
		{
			return requestedPosition;
		}

		if (NavMesh.SamplePosition(
			requestedPosition,
			out NavMeshHit hit,
			navMeshSpawnSampleRadius,
			enemy.NavMeshAgent.areaMask))
		{
			if (warningContext != null)
			{
				warnedOffMeshSpawnPoints.Remove(warningContext);
			}
			return hit.position;
		}

		if (warningContext == null || warnedOffMeshSpawnPoints.Add(warningContext))
		{
			string contextName = warningContext != null ? warningContext.name : enemy.Root.name;
			Debug.LogWarning(
				$"{nameof(EndlessWaveManager)} could not find a NavMesh position within {navMeshSpawnSampleRadius:0.##} units of spawn source '{contextName}'.",
				warningContext != null ? (UnityEngine.Object)warningContext : enemy.Root);
		}

		return requestedPosition;
	}

	private static void ResetEnemyForPoolReusePhaseOne(PooledEnemy enemy)
	{
		using (BodyResetMarker.Auto())
		{
			// Body models must exist before movement and decision components read them.
			enemy.Body.ResetForPoolReuse();

			for (int i = 0; i < enemy.Resetters.Count; i++)
			{
				IEnemyPoolResettable resetter = enemy.Resetters[i];
				if (resetter == null
					|| ReferenceEquals(resetter, enemy.Body)
					|| ReferenceEquals(resetter, enemy.Brain)
					|| IsNavigationResetter(resetter))
				{
					continue;
				}

				resetter.ResetForPoolReuse();
			}

			enemy.Body.RestoreOwnedVisualStateForPoolReuse();
		}
	}

	private static bool IsNavigationResetter(IEnemyPoolResettable resetter)
	{
		return resetter is AgentMoveBehavior || resetter is AgentLookBehavior;
	}

	private void QueuePendingActivation(PooledEnemy enemy)
	{
		enemy.IsPendingActivation = true;
		enemy.ActivationVersion++;
		pendingActivations.Enqueue(new PendingActivation
		{
			Enemy = enemy,
			Phase = PendingActivationPhase.Navigation,
			EarliestFrame = Time.frameCount + 1,
			Version = enemy.ActivationVersion
		});
	}

	private void AdvancePendingActivation()
	{
		while (pendingActivations.Count > 0)
		{
			PendingActivation pending = pendingActivations.Peek();
			if (pending.EarliestFrame > Time.frameCount)
			{
				return;
			}

			pendingActivations.Dequeue();
			if (!IsPendingActivationValid(pending))
			{
				continue;
			}

			if (pending.Phase == PendingActivationPhase.Navigation)
			{
				ActivateNavigation(pending.Enemy);
				if (IsPendingActivationValid(pending))
				{
					pending.Phase = PendingActivationPhase.Decision;
					pending.EarliestFrame = Time.frameCount + 1;
					pendingActivations.Enqueue(pending);
				}
				return;
			}

			ActivateBrain(pending.Enemy);
			pending.Enemy.IsPendingActivation = false;
			return;
		}
	}

	private static bool IsPendingActivationValid(PendingActivation pending)
	{
		PooledEnemy enemy = pending?.Enemy;
		return enemy != null
			&& enemy.Root != null
			&& enemy.Body != null
			&& !enemy.IsAvailable
			&& !enemy.Body.isDead
			&& enemy.IsPendingActivation
			&& enemy.ActivationVersion == pending.Version;
	}

	private static void ActivateNavigation(PooledEnemy enemy)
	{
		using (NavigationActivationMarker.Auto())
		{
			NavMeshAgent agent = enemy.NavMeshAgent;
			if (agent != null)
			{
				agent.enabled = false;
				agent.updatePosition = enemy.NavMeshAgentInitiallyUpdatesPosition;
				agent.updateRotation = enemy.NavMeshAgentInitiallyUpdatesRotation;
				agent.enabled = enemy.NavMeshAgentInitiallyEnabled;
				if (agent.enabled)
				{
					agent.Warp(agent.transform.position);
					if (agent.isOnNavMesh)
					{
						agent.isStopped = false;
						agent.ResetPath();
						agent.velocity = Vector3.zero;
					}
				}
			}

			for (int i = 0; i < enemy.Resetters.Count; i++)
			{
				IEnemyPoolResettable resetter = enemy.Resetters[i];
				if (resetter != null && IsNavigationResetter(resetter))
				{
					resetter.ResetForPoolReuse();
				}
			}

			if (agent != null && agent.enabled && !agent.isOnNavMesh)
			{
				Debug.LogWarning($"Pooled enemy '{enemy.Root.name}' was reset but could not bind to the NavMesh.", enemy.Root);
			}
		}
	}

	private static void ActivateBrain(PooledEnemy enemy)
	{
		using (BrainActivationMarker.Auto())
		{
			if (enemy.GoapAgent != null)
			{
				enemy.GoapAgent.enabled = enemy.GoapAgentInitiallyEnabled;
			}
			if (enemy.Brain != null)
			{
				enemy.Brain.ResetForPoolReuse();
			}
		}
	}

	private void CancelPendingActivation(PooledEnemy enemy)
	{
		if (enemy == null || !enemy.IsPendingActivation)
		{
			return;
		}

		enemy.IsPendingActivation = false;
		enemy.ActivationVersion++;
	}

	private void CompletePendingActivationsImmediately()
	{
		while (pendingActivations.Count > 0)
		{
			PendingActivation pending = pendingActivations.Dequeue();
			if (!IsPendingActivationValid(pending))
			{
				continue;
			}

			if (pending.Phase == PendingActivationPhase.Navigation)
			{
				ActivateNavigation(pending.Enemy);
			}
			if (!pending.Enemy.Body.isDead && !pending.Enemy.IsAvailable)
			{
				ActivateBrain(pending.Enemy);
			}
			pending.Enemy.IsPendingActivation = false;
		}
	}

	private static List<IEnemyPoolResettable> FindPoolResettables(GameObject root)
	{
		MonoBehaviour[] behaviours = root.GetComponentsInChildren<MonoBehaviour>(true);
		List<IEnemyPoolResettable> resetters = new List<IEnemyPoolResettable>();
		for (int i = 0; i < behaviours.Length; i++)
		{
			if (behaviours[i] is IEnemyPoolResettable resetter)
			{
				resetters.Add(resetter);
			}
		}

		return resetters;
	}

	private void ReturnToPool(PooledEnemy enemy)
	{
		if (enemy == null || enemy.Root == null || enemy.IsAvailable)
		{
			return;
		}

		CancelPendingActivation(enemy);
		enemy.Root.SetActive(false);
		enemy.Root.transform.SetParent(poolRoot, false);
		enemy.Resetters = FindPoolResettables(enemy.Root);
		enemy.IsAvailable = true;
		GetAvailableQueue(enemy.SourcePrefab).Enqueue(enemy);
	}

	private Queue<PooledEnemy> GetAvailableQueue(GameObject sourcePrefab)
	{
		if (!availableEnemiesByPrefab.TryGetValue(sourcePrefab, out Queue<PooledEnemy> availableEnemies))
		{
			availableEnemies = new Queue<PooledEnemy>();
			availableEnemiesByPrefab.Add(sourcePrefab, availableEnemies);
		}

		return availableEnemies;
	}

	private static TransformState[] CaptureTargetedPose(
		GameObject root,
		RigidbodyState[] rigidbodyStates,
		BodyController body,
		ActiveRagdollController activeRagdoll,
		ProceduralAnimation proceduralAnimation)
	{
		HashSet<Transform> transforms = new HashSet<Transform>();
		for (int i = 0; i < rigidbodyStates.Length; i++)
		{
			Rigidbody rigidbody = rigidbodyStates[i].Rigidbody;
			if (rigidbody != null)
			{
				transforms.Add(rigidbody.transform);
			}
		}

		body?.CollectPoolResetPoseTransforms(transforms);
		activeRagdoll?.CollectPoolResetPoseTransforms(transforms);
		proceduralAnimation?.CollectPoolResetPoseTransforms(transforms);
		transforms.Remove(root.transform);

		TransformState[] states = new TransformState[transforms.Count];
		int stateIndex = 0;
		foreach (Transform cachedTransform in transforms)
		{
			states[stateIndex] = new TransformState
			{
				Transform = cachedTransform,
				LocalPosition = cachedTransform.localPosition,
				LocalRotation = cachedTransform.localRotation,
				LocalScale = cachedTransform.localScale
			};
			stateIndex++;
		}

		return states;
	}

	private static RigidbodyState[] CaptureRigidbodies(GameObject root)
	{
		Rigidbody[] rigidbodies = root.GetComponentsInChildren<Rigidbody>(true);
		RigidbodyState[] states = new RigidbodyState[rigidbodies.Length];
		for (int i = 0; i < rigidbodies.Length; i++)
		{
			Rigidbody body = rigidbodies[i];
			states[i] = new RigidbodyState
			{
				Rigidbody = body,
				Drag = body.drag,
				AngularDrag = body.angularDrag,
				IsKinematic = body.isKinematic,
				UseGravity = body.useGravity,
				Constraints = body.constraints,
				CollisionDetectionMode = body.collisionDetectionMode,
				Interpolation = body.interpolation
			};
		}

		return states;
	}

	private static JointState[] CaptureJoints(GameObject root)
	{
		ConfigurableJoint[] joints = root.GetComponentsInChildren<ConfigurableJoint>(true);
		JointState[] states = new JointState[joints.Length];
		for (int i = 0; i < joints.Length; i++)
		{
			ConfigurableJoint joint = joints[i];
			states[i] = new JointState
			{
				Joint = joint,
				AngularXDrive = joint.angularXDrive,
				AngularYZDrive = joint.angularYZDrive,
				SlerpDrive = joint.slerpDrive
			};
		}

		return states;
	}

	private static void RestoreTargetedState(PooledEnemy enemy)
	{
		using (TargetedPoseRestoreMarker.Auto())
		{
			for (int i = 0; i < enemy.PoseTransforms.Length; i++)
			{
				TransformState state = enemy.PoseTransforms[i];
				if (state.Transform == null)
				{
					continue;
				}

				state.Transform.localPosition = state.LocalPosition;
				state.Transform.localRotation = state.LocalRotation;
				state.Transform.localScale = state.LocalScale;
			}
		}

		using (PhysicsRestoreMarker.Auto())
		{
			for (int i = 0; i < enemy.Joints.Length; i++)
			{
				JointState state = enemy.Joints[i];
				if (state.Joint == null)
				{
					continue;
				}

				state.Joint.angularXDrive = state.AngularXDrive;
				state.Joint.angularYZDrive = state.AngularYZDrive;
				state.Joint.slerpDrive = state.SlerpDrive;
			}

			for (int i = 0; i < enemy.Rigidbodies.Length; i++)
			{
				RigidbodyState state = enemy.Rigidbodies[i];
				Rigidbody body = state.Rigidbody;
				if (body == null)
				{
					continue;
				}

				body.drag = state.Drag;
				body.angularDrag = state.AngularDrag;
				body.isKinematic = state.IsKinematic;
				body.useGravity = state.UseGravity;
				body.constraints = state.Constraints;
				body.collisionDetectionMode = state.CollisionDetectionMode;
				body.interpolation = state.Interpolation;
				if (!body.isKinematic)
				{
					body.velocity = Vector3.zero;
					body.angularVelocity = Vector3.zero;
					body.Sleep();
				}
			}
		}

		if (enemy.ActiveRagdoll != null)
		{
			enemy.ActiveRagdoll.enabled = enemy.ActiveRagdollInitiallyEnabled;
		}
	}

	private bool TryValidateConfiguration(out string validationError)
	{
		NormalizeRuntimeValues();
		EnsureEnemyTypesInitialized();

		if (enemyTypes == null || enemyTypes.Count == 0)
		{
			validationError = "no enemy types are assigned.";
			return false;
		}

		bool hasEnabledEnemyType = false;
		for (int i = 0; i < enemyTypes.Count; i++)
		{
			EnemySpawnEntry enemyType = enemyTypes[i];
			if (!IsEnemyTypeEnabled(enemyType))
			{
				continue;
			}

			hasEnabledEnemyType = true;
			if (enemyType.Prefab.GetComponentInChildren<BodyController>(true) == null)
			{
				validationError = $"enemy prefab '{enemyType.Prefab.name}' must contain a {nameof(BodyController)} in its hierarchy.";
				return false;
			}
		}

		if (!hasEnabledEnemyType)
		{
			validationError = "at least one enemy type must have a prefab and a spawn weight greater than zero.";
			return false;
		}

		if (useGroupMode)
		{
			ResolveGroupModePlayer();
			if (groupModePlayer == null)
			{
				validationError = $"Group Mode requires a player Transform or an active {nameof(PlayerController)} in the scene.";
				return false;
			}

			if (spawnAreas == null || spawnAreas.Count == 0)
			{
				validationError = "Group Mode requires at least one spawn area.";
				return false;
			}

			if (!RefreshUsableSpawnAreas())
			{
				validationError = "Group Mode has no spawn areas with valid sampled NavMesh positions.";
				return false;
			}

			if ((!limitWaveCount || numberOfWaves > 1) && usableSpawnAreas.Count < 2)
			{
				validationError = "Group Mode requires at least two usable spawn areas when more than one full wave can spawn, so consecutive waves can use different areas.";
				return false;
			}

			validationError = null;
			return true;
		}

		RefreshValidSpawnPoints();
		if (validSpawnPoints.Count == 0)
		{
			validationError = "at least one non-null spawn point is required.";
			return false;
		}

		if (waveSize > validSpawnPoints.Count)
		{
			Debug.LogWarning($"Wave size was reduced from {waveSize} to {validSpawnPoints.Count} because each wave requires distinct spawn points.", this);
			waveSize = validSpawnPoints.Count;
		}

		validationError = null;
		return true;
	}

	private void EnsureEnemyTypesInitialized()
	{
		if (enemyTypes == null)
		{
			enemyTypes = new List<EnemySpawnEntry>();
		}

		if (enemyTypes.Count == 0 && enemyPrefab != null)
		{
			enemyTypes.Add(new EnemySpawnEntry
			{
				Prefab = enemyPrefab,
				SpawnWeight = 1f
			});
		}
	}

	private EnemySpawnEntry SelectEnemyType()
	{
		float totalWeight = 0f;
		for (int i = 0; i < enemyTypes.Count; i++)
		{
			EnemySpawnEntry enemyType = enemyTypes[i];
			if (IsEnemyTypeEnabled(enemyType))
			{
				totalWeight += enemyType.SpawnWeight;
			}
		}

		if (totalWeight <= 0f)
		{
			return null;
		}

		float selection = Random.value * totalWeight;
		EnemySpawnEntry lastEnabledEnemyType = null;
		for (int i = 0; i < enemyTypes.Count; i++)
		{
			EnemySpawnEntry enemyType = enemyTypes[i];
			if (!IsEnemyTypeEnabled(enemyType))
			{
				continue;
			}

			lastEnabledEnemyType = enemyType;
			selection -= enemyType.SpawnWeight;
			if (selection <= 0f)
			{
				return enemyType;
			}
		}

		return lastEnabledEnemyType;
	}

	private static bool IsEnemyTypeEnabled(EnemySpawnEntry enemyType)
	{
		return enemyType != null && enemyType.Prefab != null && enemyType.SpawnWeight > 0f;
	}

	private void NormalizeRuntimeValues()
	{
		numberOfWaves = Mathf.Max(1, numberOfWaves);
		maxActiveEnemies = Mathf.Max(1, maxActiveEnemies);
		waveSize = Mathf.Clamp(waveSize, 1, maxActiveEnemies);
		corpseLifetime = Mathf.Max(0f, corpseLifetime);
		prewarmPoolSize = Mathf.Max(0, prewarmPoolSize);
		navMeshSpawnSampleRadius = Mathf.Max(0.1f, navMeshSpawnSampleRadius);
		clearResultsDelay = Mathf.Max(0f, clearResultsDelay);
		positionsPerSpawnArea = Mathf.Max(1, positionsPerSpawnArea);
		minimumNavMeshEdgeClearance = Mathf.Max(0f, minimumNavMeshEdgeClearance);
		minimumGroupAreaDistanceRatio = Mathf.Clamp(minimumGroupAreaDistanceRatio, 0.6f, 0.7f);
		minimumPlayerSpawnDistance = Mathf.Max(0f, minimumPlayerSpawnDistance);
		samplingAttemptsPerPosition = Mathf.Max(1, samplingAttemptsPerPosition);
		sequentialSpawnDelay = Mathf.Max(MinimumSpawnInterval, sequentialSpawnDelay);
		NormalizeIntervalRange(ref minWaveInterval, ref maxWaveInterval);
		NormalizeIntervalRange(ref minTrickleInterval, ref maxTrickleInterval);
	}

	private static void NormalizeIntervalRange(ref float minimum, ref float maximum)
	{
		minimum = Mathf.Max(MinimumSpawnInterval, minimum);
		maximum = Mathf.Max(MinimumSpawnInterval, maximum);
		if (minimum > maximum)
		{
			float previousMinimum = minimum;
			minimum = maximum;
			maximum = previousMinimum;
		}
	}

	private int GetEffectiveWaveSize()
	{
		return Mathf.Clamp(waveSize, 1, Mathf.Min(maxActiveEnemies, validSpawnPoints.Count));
	}

	private void RefreshValidSpawnPoints()
	{
		validSpawnPoints.Clear();
		if (spawnPoints == null)
		{
			return;
		}

		for (int i = 0; i < spawnPoints.Count; i++)
		{
			Transform spawnPoint = spawnPoints[i];
			if (spawnPoint != null && !validSpawnPoints.Contains(spawnPoint))
			{
				validSpawnPoints.Add(spawnPoint);
			}
		}
	}

	private int CountAssignedSpawnPoints()
	{
		if (spawnPoints == null)
		{
			return 0;
		}

		int count = 0;
		for (int i = 0; i < spawnPoints.Count; i++)
		{
			Transform spawnPoint = spawnPoints[i];
			if (spawnPoint != null)
			{
				count++;
			}
		}

		return count;
	}

	private void OnDrawGizmosSelected()
	{
		if (spawnAreas == null)
		{
			return;
		}

		const int segmentCount = 32;
		for (int areaIndex = 0; areaIndex < spawnAreas.Count; areaIndex++)
		{
			SpawnArea area = spawnAreas[areaIndex];
			if (area == null || area.Center == null)
			{
				continue;
			}

			float radius = Mathf.Max(0.1f, area.Radius);
			Vector3 center = area.Center.position;
			Gizmos.color = new Color(1f, 0.75f, 0.1f, 0.9f);
			Vector3 previousPoint = center + Vector3.right * radius;
			for (int segment = 1; segment <= segmentCount; segment++)
			{
				float angle = segment * Mathf.PI * 2f / segmentCount;
				Vector3 nextPoint = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
				Gizmos.DrawLine(previousPoint, nextPoint);
				previousPoint = nextPoint;
			}

			if (!Application.isPlaying || area.ValidPositions == null)
			{
				continue;
			}

			Gizmos.color = new Color(0.2f, 1f, 0.35f, 0.95f);
			for (int positionIndex = 0; positionIndex < area.ValidPositions.Count; positionIndex++)
			{
				Gizmos.DrawSphere(area.ValidPositions[positionIndex], 0.15f);
			}
		}
	}
}
