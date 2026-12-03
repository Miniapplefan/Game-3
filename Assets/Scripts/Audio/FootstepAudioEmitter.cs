using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(ProceduralAnimation))]
public sealed class FootstepAudioEmitter : MonoBehaviour
{
	private ProceduralAnimation proceduralAnimation;
	private BodyController ownerBodyController;

	private void Awake()
	{
		ResolveReferences();
	}

	private void OnEnable()
	{
		ResolveReferences();
		if (proceduralAnimation != null)
		{
			proceduralAnimation.FootPlanted -= OnFootPlanted;
			proceduralAnimation.FootPlanted += OnFootPlanted;
		}
	}

	private void OnDisable()
	{
		if (proceduralAnimation != null)
		{
			proceduralAnimation.FootPlanted -= OnFootPlanted;
		}
	}

	private void ResolveReferences()
	{
		if (proceduralAnimation == null)
		{
			proceduralAnimation = GetComponent<ProceduralAnimation>();
		}

		if (ownerBodyController == null)
		{
			ownerBodyController = GetComponentInParent<BodyController>();
		}
	}

	private void OnFootPlanted(Vector3 worldPosition)
	{
		if (ownerBodyController == null)
		{
			ownerBodyController = GetComponentInParent<BodyController>();
		}

		if (ownerBodyController == null)
		{
			return;
		}

		GameAudioCueId cueId = ownerBodyController.isAI
			? GameAudioCueId.EnemyFootstep
			: GameAudioCueId.PlayerFootstep;
		AudioService.PlayAt(cueId, worldPosition);
	}
}
