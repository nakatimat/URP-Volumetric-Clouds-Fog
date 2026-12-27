using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;

namespace Fog
{
    // The usual inspector plus an Enabled dropdown, turned on when the override is added so a new override works right away.
    [CustomEditor(typeof(VolumetricFogVolume))]
    public sealed class VolumetricFogVolumeEditor : VolumeComponentEditor
    {
        private static readonly string[] Options = { "Disabled", "Enabled" };

        public override void OnEnable()
        {
            base.OnEnable();
            var fog = (VolumetricFogVolume)target;
            // A volume only reads overridden values. Not overridden means the component was just added: turn it on.
            if (!fog.enabled.overrideState)
            {
                fog.enabled.Override(true);
                EditorUtility.SetDirty(fog);
            }
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            SerializedProperty value = serializedObject.FindProperty("enabled.m_Value");
            int chosen = EditorGUILayout.Popup(new GUIContent("Enabled"), value.boolValue ? 1 : 0, Options);
            value.boolValue = chosen == 1;
            serializedObject.ApplyModifiedProperties();
            base.OnInspectorGUI();
        }
    }
}
