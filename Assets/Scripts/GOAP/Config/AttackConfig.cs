using UnityEngine;

[CreateAssetMenu(menuName = "AI/Attack Config", fileName = "Attack Config", order = 1)]
public class AttackConfigSO : ScriptableObject
{
	public int SensorRadius = 40;
	public float FOVAngle = 90;
	public float LineOfSightSphereCastRadius = 0.01f;
	public LayerMask AttackableLayerMask;
	public LayerMask AllyLayerMask;

	public LayerMask EnvironmentalCoolingLayerMask;
	public Vector3 EyeLevel = new Vector3(0, 2.33f, 0);

	public LayerMask SiphonableLayerMask;
	[Tooltip("Lower is a better hiding spot")]
	public float HideSensitivity = 0;
	public float MinPlayerDistance = 5f;
	[Range(0, 5f)]
	public float MinObstacleHeight = 1.25f;
	public LayerMask ObstructionLayerMask;
	public float TimeBetweenAttacks = 1;
	public float TimeToAim = 3;
	public float HitStunToUnsetFireReadiness = 0.9f;
	public float SuppressiveShotTimeToAimIncrease = 1f;

	[Header("Tactical Pathing")]
	[Tooltip("Reject tactical destinations whose calculated NavMesh path passes within the target clearance radius.")]
	public bool RejectTacticalPathsThroughTarget = true;
	[Min(0f)]
	[Tooltip("Minimum XZ distance tactical NavMesh path segments must keep from the target when rejection is enabled.")]
	public float TacticalTargetPathClearanceRadius = 1.5f;

	[Header("Early Approach Spreading")]
	[Min(0f)]
	[Tooltip("Forward distance of the initial departure waypoint. Set this or the lateral distance to 0 to disable departure lanes.")]
	public float DepartureLaneForwardDistance = 4f;
	[Min(0f)]
	[Tooltip("Maximum sideways offset of the initial departure waypoint. Set this or the forward distance to 0 to disable departure lanes.")]
	public float DepartureLaneMaxLateralDistance = 7f;
	[Min(0f)]
	[Tooltip("Minimum target distance, as a multiple of weapon range, before departure lanes are used. 0 removes this multiplier constraint.")]
	public float DepartureLaneMinTargetDistanceMultiplier = 1.25f;
	[Min(0f)]
	[Tooltip("Minimum outer-flank radius as a multiple of weapon range. Set all three outer-flank radius values to 0 to disable outer staging.")]
	public float OuterFlankStagingDistanceMultiplier = 1.5f;
	[Range(0f, 0.9f)]
	[Tooltip("Outer-flank radius as a fraction of the enemy's current target distance. Set all three outer-flank radius values to 0 to disable outer staging.")]
	public float OuterFlankStagingCurrentDistanceFraction = 0.7f;
	[Min(0f)]
	[Tooltip("Minimum distance the outer flank remains beyond weapon range. Set all three outer-flank radius values to 0 to disable outer staging.")]
	public float OuterFlankStagingMinExtraDistance = 3f;
	[Min(0f)]
	[Tooltip("Extra distance required before an enemy starts an outer-flank move. This may be 0 without disabling outer staging.")]
	public float OuterFlankStagingActivationBuffer = 1f;

	[Header("Combat Shuffle")]
	[Min(0f)] public float DangerCountdownMinSeconds = 3f;
	[Min(0f)] public float DangerCountdownMaxSeconds = 6f;
	[Min(0f)] public float DangerCountdownRecoveryRate = 0.5f;
	[Min(0f)] public float CombatShuffleMinDistance = 1f;
	[Min(0f)] public float CombatShuffleMaxDistance = 2f;
	[Min(0.01f)] public float CombatShuffleNavMeshSampleRadius = 0.35f;
	[Min(0f)] public float CombatShuffleArrivalTolerance = 0.15f;

	public int AttackCost = 4;
	public float SiphonDelay = 1;
}
