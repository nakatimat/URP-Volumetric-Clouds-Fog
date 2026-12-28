using Fog;
using UnityEditor;
using UnityEngine;

namespace FogEditor
{
    /// <summary>
    /// Bones are dropped on a box, several at once. With the object selected, a click on a ball of the Scene view picks that bone:
    /// it is pinged in the Hierarchy and the settings of its part are shown on top of the list.
    /// </summary>
    [CustomEditor(typeof(FogBodyDisturber))]
    public sealed class FogBodyDisturberEditor : Editor
    {
        private int _picked = -1;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            SerializedProperty parts = serializedObject.FindProperty("_parts");
            DrawDropBox(parts);
            if (_picked >= 0 && _picked < parts.arraySize)
            {
                EditorGUILayout.LabelField("Picked in the Scene", EditorStyles.boldLabel);
                EditorGUILayout.PropertyField(parts.GetArrayElementAtIndex(_picked), true);
                EditorGUILayout.Space();
            }
            DrawDefaultInspector();
            serializedObject.ApplyModifiedProperties();
        }

        private void DrawDropBox(SerializedProperty parts)
        {
            Rect box = GUILayoutUtility.GetRect(0f, 36f, GUILayout.ExpandWidth(true));
            GUI.Box(box, "Drag bones here", EditorStyles.helpBox);
            Event current = Event.current;
            bool isDrop = current.type == EventType.DragPerform;
            if ((current.type != EventType.DragUpdated && !isDrop) || !box.Contains(current.mousePosition)) { return; }

            DragAndDrop.visualMode = DragAndDropVisualMode.Link;
            if (isDrop)
            {
                DragAndDrop.AcceptDrag();
                foreach (Object dragged in DragAndDrop.objectReferences)
                {
                    if (dragged is GameObject bone) { AddBone(parts, bone.transform); }
                }
            }
            current.Use();
        }

        // A left and a right bone go in the same part: hand_r joins the part that already holds hand_l.
        private static void AddBone(SerializedProperty parts, Transform bone)
        {
            string name = NameWithoutSide(bone.name);
            SerializedProperty pair = null;
            for (int i = 0; i < parts.arraySize; i++)
            {
                SerializedProperty bones = parts.GetArrayElementAtIndex(i).FindPropertyRelative("bones");
                for (int j = 0; j < bones.arraySize; j++)
                {
                    var other = (Transform)bones.GetArrayElementAtIndex(j).objectReferenceValue;
                    if (other == bone) { return; }
                    if (other != null && NameWithoutSide(other.name) == name) { pair = bones; }
                }
            }
            Append(pair ?? NewPart(parts, name), bone);
        }

        private static SerializedProperty NewPart(SerializedProperty parts, string name)
        {
            parts.arraySize++;
            SerializedProperty part = parts.GetArrayElementAtIndex(parts.arraySize - 1);
            part.FindPropertyRelative("name").stringValue = ObjectNames.NicifyVariableName(name);
            part.FindPropertyRelative("radiusScale").floatValue = 1f;
            part.FindPropertyRelative("pushScale").floatValue = 1f;
            SerializedProperty bones = part.FindPropertyRelative("bones");
            bones.ClearArray();
            return bones;
        }

        private static void Append(SerializedProperty bones, Transform bone)
        {
            bones.arraySize++;
            bones.GetArrayElementAtIndex(bones.arraySize - 1).objectReferenceValue = bone;
        }

        private static string NameWithoutSide(string name)
        {
            bool hasSide = name.EndsWith("_l") || name.EndsWith("_r") || name.EndsWith("_L") || name.EndsWith("_R");
            return hasSide ? name.Substring(0, name.Length - 2) : name;
        }

        private void OnSceneGUI()
        {
            var body = (FogBodyDisturber)target;
            for (int i = 0; i < body.Parts.Count; i++)
            {
                foreach (Transform bone in body.Parts[i].bones)
                {
                    if (bone != null) { DrawBall(body.Parts[i], i, bone); }
                }
            }
        }

        private void DrawBall(FogBodyDisturber.Part part, int index, Transform bone)
        {
            float size = HandleUtility.GetHandleSize(bone.position) * 0.12f;
            Handles.color = index == _picked ? Color.yellow : Color.cyan;
            if (Handles.Button(bone.position, Quaternion.identity, size, size * 1.5f, Handles.SphereHandleCap))
            {
                _picked = index;
                EditorGUIUtility.PingObject(bone.gameObject);
                Repaint();
            }
            if (index == _picked) { Handles.Label(bone.position + Vector3.up * size * 2f, part.name + " (" + bone.name + ")"); }
        }
    }
}
