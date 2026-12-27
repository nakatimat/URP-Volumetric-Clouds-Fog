using UnityEditor;
using UnityEngine;
using UnityEditor.Rendering;

namespace Clouds
{
    // The inspector of the Volumetric Clouds override: the usual one, but it sets Enabled when the override is added, so
    // a new override works right away.
    [CustomEditor(typeof(VolumetricCloudsVolume))]
    public sealed class VolumetricCloudsVolumeEditor : VolumeComponentEditor
    {
        public override void OnEnable()
        {
            base.OnEnable();
            var clouds = (VolumetricCloudsVolume)target;
            // A volume only reads overridden values. Not overridden means the component was just added: turn it on.
            if (!clouds.enabled.overrideState)
            {
                clouds.enabled.Override(true);
                EditorUtility.SetDirty(clouds);
            }
        }

        private static readonly string[] Options = { "Disabled", "Enabled" };

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            SerializedProperty value = serializedObject.FindProperty("enabled.m_Value");
            int chosen = EditorGUILayout.Popup(new GUIContent("Enabled", "Turns the clouds on or off. Disabled, nothing is drawn and nothing costs."), value.boolValue ? 1 : 0, Options);
            value.boolValue = chosen == 1;
            serializedObject.ApplyModifiedProperties();
            base.OnInspectorGUI();
        }
    }
}
