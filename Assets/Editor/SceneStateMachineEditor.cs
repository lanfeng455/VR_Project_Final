using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Game.Story;

namespace Game.EditorTools
{
    /// <summary>
    /// SceneStateMachine 的可视化 Inspector：
    /// 当前状态徽章、每状态 Preview、Revert To Initial、配置校验告警。
    /// </summary>
    [CustomEditor(typeof(SceneStateMachine))]
    public sealed class SceneStateMachineEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var machine = (SceneStateMachine)target;

            DrawDefaultInspector();

            EditorGUILayout.Space();

            // 校验告警
            var so = new SerializedObject(machine);
            SerializedProperty statesProp =
                so.FindProperty("states");
            var ids = new HashSet<string>();
            var overlap = new HashSet<Object>();

            for (int i = 0; i < statesProp.arraySize; i++)
            {
                SerializedProperty state =
                    statesProp.GetArrayElementAtIndex(i);
                string id = state.FindPropertyRelative("stateId")
                    .stringValue;

                if (string.IsNullOrWhiteSpace(id))
                    EditorGUILayout.HelpBox(
                        $"State #{i}: stateId is empty.",
                        MessageType.Error);
                else if (!ids.Add(id))
                    EditorGUILayout.HelpBox(
                        $"Duplicate stateId '{id}'.",
                        MessageType.Error);

                CollectOverlap(
                    state.FindPropertyRelative("activate"),
                    state.FindPropertyRelative("deactivate"),
                    overlap);
            }

            if (overlap.Count > 0)
            {
                var names = new List<string>();
                foreach (Object go in overlap)
                    names.Add(go.name);

                EditorGUILayout.HelpBox(
                    "These objects are in both activate and " +
                    "deactivate of one state: " +
                    string.Join(", ", names),
                    MessageType.Warning);
            }

            if (machine.States.Count == 0)
                EditorGUILayout.HelpBox(
                    "No states defined.",
                    MessageType.Warning);

            EditorGUILayout.Space();

            // 当前状态徽章 + Preview 按钮
            EditorGUILayout.LabelField(
                "Current (preview) state",
                machine.CurrentStateId ?? "(none)");

            for (int i = 0; i < machine.States.Count; i++)
            {
                var state = machine.States[i];

                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(
                        $"{i}: {state.stateId}",
                        machine.CurrentStateIndex == i
                            ? EditorStyles.boldLabel
                            : EditorStyles.label);

                    GUILayout.FlexibleSpace();

                    if (GUILayout.Button("Preview", GUILayout.Width(70)))
                    {
                        Undo.RegisterCompleteObjectUndo(
                            machine,
                            "Preview state " + state.stateId);

                        foreach (var go in state.activate)
                            if (go != null)
                                Undo.RegisterCompleteObjectUndo(
                                    go, "Preview state");

                        foreach (var go in state.deactivate)
                            if (go != null)
                                Undo.RegisterCompleteObjectUndo(
                                    go, "Preview state");

                        machine.PreviewState(i);
                        EditorUtility.SetDirty(machine);
                        Repaint();
                    }
                }
            }

            if (GUILayout.Button("Revert To Initial"))
            {
                machine.PreviewState(0);
                EditorUtility.SetDirty(machine);
                Repaint();
            }
        }

        private static void CollectOverlap(
            SerializedProperty activate,
            SerializedProperty deactivate,
            HashSet<Object> overlap)
        {
            var set = new HashSet<Object>();

            for (int i = 0; i < activate.arraySize; i++)
            {
                Object go = activate.GetArrayElementAtIndex(i)
                    .objectReferenceValue;

                if (go != null)
                    set.Add(go);
            }

            for (int i = 0; i < deactivate.arraySize; i++)
            {
                Object go = deactivate.GetArrayElementAtIndex(i)
                    .objectReferenceValue;

                if (go != null && set.Contains(go))
                    overlap.Add(go);
            }
        }
    }
}
