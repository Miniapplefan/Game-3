using System.Collections.Generic;
using UnityEngine;

public enum EncounterTriggerState
{
	Available,
	Active,
	Cleared
}

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public sealed class EndlessEncounterTrigger : MonoBehaviour
{
	[SerializeField] private int triggerId;
	[SerializeField] private EncounterTriggerState state;

	private EndlessWaveManager manager;
	private BoxCollider triggerCollider;
	private readonly HashSet<Collider> playerOverlaps = new HashSet<Collider>();

	public int TriggerId => triggerId;
	public EncounterTriggerState State => state;
	public bool HasPlayerInside
	{
		get
		{
			playerOverlaps.RemoveWhere(overlap => overlap == null
				|| !overlap.enabled
				|| !overlap.gameObject.activeInHierarchy);
			return playerOverlaps.Count > 0;
		}
	}

	public void Initialize(
		EndlessWaveManager owner,
		int id,
		Vector3 triggerSize,
		EncounterTriggerState initialState = EncounterTriggerState.Available)
	{
		manager = owner;
		triggerId = id;
		playerOverlaps.Clear();
		triggerCollider = GetComponent<BoxCollider>();
		triggerCollider.isTrigger = true;
		triggerCollider.size = triggerSize;
		triggerCollider.center = Vector3.up * (triggerSize.y * 0.5f);
		SetState(initialState);
	}

	public void SetState(EncounterTriggerState newState)
	{
		state = newState;
		if (triggerCollider == null)
		{
			triggerCollider = GetComponent<BoxCollider>();
		}

		if (triggerCollider != null)
		{
			triggerCollider.enabled = state != EncounterTriggerState.Cleared;
		}
	}

	private void OnTriggerEnter(Collider other)
	{
		if (!IsPlayerMainCapsule(other))
		{
			return;
		}

		playerOverlaps.Add(other);
		if (state == EncounterTriggerState.Available && manager != null)
		{
			manager.TryActivateEncounter(this);
		}
	}

	private void OnTriggerExit(Collider other)
	{
		if (IsPlayerMainCapsule(other))
		{
			playerOverlaps.Remove(other);
		}
	}

	private static bool IsPlayerMainCapsule(Collider other)
	{
		if (!(other is CapsuleCollider))
		{
			return false;
		}

		PlayerController player = other.GetComponentInParent<PlayerController>();
		return player != null && other.gameObject == player.gameObject;
	}

	private void OnDisable()
	{
		playerOverlaps.Clear();
	}
}
