using System;
using UnityEditor;
using UnityEngine;
using Game.Story;

namespace Game.EditorTools
{
    /// <summary>
    /// 场景状态监控窗口：列出当前场景全部状态机，
    /// 每台横排状态按钮，点击即预览/运行时切换——
    /// 无 LLM Key 的手动状态演练台。
    /// Window > Story > Scene State Monitor
    /// </summary>
    public sealed class StoryStateWindow : EditorWindow
    {
        [MenuItem("Window/Story/Scene State Monitor")]
        private static void Open()
        {
            GetWindow<StoryStateWindow>("Scene State Monitor");
        }

        private void OnEnable()
        {
            // Play 模式下注册表变化要刷新。
            EditorApplication.playModeStateChanged += _ => Repaint();
        }

        private void OnDisable()
        {
            EditorApplication.playModeStateChanged -= _ => Repaint();
        }

        private void OnGUI()
        {
            EditorGUILayout.HelpBox(
                "Click a state to switch. Edit mode previews directly; " +
                "play mode goes through the real SetState path " +
                "(forward-only unless allowBackward).",
                MessageType.Info);

            var machines = UnityEngine.Object.FindObjectsByType(
                typeof(SceneStateMachine),
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);

            if (machines == null || machines.Length == 0)
            {
                EditorGUILayout.LabelField(
                    "No SceneStateMachine in the open scenes.");
                return;
            }

            foreach (UnityEngine.Object obj in machines)
            {
                var machine = (SceneStateMachine)obj;

                EditorGUILayout.Space();
                EditorGUILayout.LabelField(
                    machine.MachineId + "  (" + machine.name + ")",
                    EditorStyles.boldLabel);

                using (new EditorGUILayout.HorizontalScope())
                {
                    for (int i = 0; i < machine.States.Count; i++)
                    {
                        var state = machine.States[i];
                        bool current = machine.CurrentStateIndex == i;

                        GUI.enabled = !current;

                        if (GUILayout.Button(
                                state.stateId,
                                current
                                    ? EditorStyles.toolbarButton
                                    : GUI.skin.button))
                        {
                            Switch(machine, i);
                        }

                        GUI.enabled = true;
                    }
                }

                EditorGUILayout.LabelField(
                    "Current: " + (machine.CurrentStateId ?? "(none)"));
            }
        }

        private static void Switch(
            SceneStateMachine machine,
            int index)
        {
            if (Application.isPlaying)
            {
                SceneStateMachine.TrySetState(
                    machine.MachineId,
                    machine.States[index].stateId,
                    out string message);

                Debug.Log("[Story FSM] " + message, machine);
            }
            else
            {
                machine.PreviewState(index);
                EditorUtility.SetDirty(machine);
            }
        }
    }
}
