#if UNITY_EDITOR
using Game3.ProceduralEnvironment;
using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(SingleLayerAttribute))]
public sealed class SingleLayerAttributeDrawer : PropertyDrawer
{
	public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
	{
		if (property.propertyType != SerializedPropertyType.Integer)
		{
			EditorGUI.PropertyField(position, property, label);
			return;
		}

		EditorGUI.BeginProperty(position, label, property);
		property.intValue = EditorGUI.LayerField(position, label, property.intValue);
		EditorGUI.EndProperty();
	}
}
#endif
