using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(EndlessWaveManager))]
public sealed class EndlessWaveManagerEditor : Editor
{
	public override void OnInspectorGUI()
	{
		DrawDefaultInspector();

		EndlessWaveManager manager = (EndlessWaveManager)target;
		EditorGUILayout.Space();
		EditorGUILayout.LabelField("Encounter Trigger Controls", EditorStyles.boldLabel);

		using (new EditorGUI.DisabledScope(Application.isPlaying && !manager.UseDistributedEncounterMode))
		using (new EditorGUILayout.HorizontalScope())
		{
			if (GUILayout.Button("Generate"))
			{
				if (Application.isPlaying)
				{
					manager.RegenerateEncounterTriggers();
				}
				else
				{
					manager.GenerateEncounterTriggers();
				}
				SceneView.RepaintAll();
			}

			if (GUILayout.Button("Clear"))
			{
				manager.ClearEncounterTriggers();
				SceneView.RepaintAll();
			}

			if (GUILayout.Button("Regenerate"))
			{
				manager.RegenerateEncounterTriggers();
				SceneView.RepaintAll();
			}
		}

		if (!Application.isPlaying)
		{
			EditorGUILayout.HelpBox(
				"In Edit Mode, Generate and Regenerate create only a deterministic Scene-view preview. Runtime trigger objects are created automatically when Distributed Encounter Mode initializes.",
				MessageType.Info);
		}

		EditorGUILayout.Space();
		EditorGUILayout.LabelField("Encounter Diagnostics", EditorStyles.boldLabel);
		using (new EditorGUI.DisabledScope(true))
		{
			EditorGUILayout.IntField("Requested Triggers", manager.RequestedEncounterTriggerCount);
			EditorGUILayout.IntField("Generated Triggers", manager.GeneratedEncounterTriggerCount);
			EditorGUILayout.IntField("Cleared Triggers", manager.ClearedEncounterTriggerCount);
			EditorGUILayout.IntField("Active Trigger", manager.ActiveEncounterTriggerId);
			EditorGUILayout.IntField("Assigned Enemies", manager.ActiveEncounterAssignedEnemies);
			EditorGUILayout.IntField("Pending Spawns", manager.ActiveEncounterPendingSpawns);
			EditorGUILayout.IntField("Spawned Enemies", manager.ActiveEncounterSpawnedEnemies);
			EditorGUILayout.IntField("Living Enemies", manager.ActiveEncounterLivingEnemies);
			EditorGUILayout.IntField("Defeated Enemies", manager.ActiveEncounterDefeatedEnemies);
			EditorGUILayout.IntField("Skipped Spawns", manager.ActiveEncounterSkippedSpawns);
			EditorGUILayout.IntField("Candidate Failures", manager.ActiveEncounterCandidateFailures);
		}

		if (Application.isPlaying)
		{
			Repaint();
		}
	}
}
