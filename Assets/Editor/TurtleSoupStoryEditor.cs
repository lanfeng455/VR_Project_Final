using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Game.Story;

namespace Game.EditorTools
{
    /// <summary>
    /// TurtleSoupStory 的节点表交叉校验：
    /// 每个 node 的 machineId / targetStateId 是否存在于
    /// 当前打开场景的 FSM，对不上标红。
    /// </summary>
    [CustomEditor(typeof(TurtleSoupStory))]
    public sealed class TurtleSoupStoryEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var story = (TurtleSoupStory)target;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField(
                "Validation (against open scenes)",
                EditorStyles.boldLabel);

            if (story.keyNodes.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "No key nodes defined.",
                    MessageType.Warning);
                return;
            }

            var machines = new Dictionary<string, SceneStateMachine>();

            foreach (var machine in Object.FindObjectsByType(
                         typeof(SceneStateMachine),
                         FindObjectsInactive.Include,
                         FindObjectsSortMode.None))
            {
                var fsm = (SceneStateMachine)machine;
                machines[fsm.MachineId] = fsm;
            }

            bool allOk = true;
            var nodeIds = new HashSet<string>();

            foreach (var node in story.keyNodes)
            {
                var problems = new List<string>();

                if (string.IsNullOrWhiteSpace(node.nodeId))
                    problems.Add("nodeId is empty");
                else if (!nodeIds.Add(node.nodeId))
                    problems.Add("duplicate nodeId");

                if (string.IsNullOrWhiteSpace(node.triggerDescription))
                    problems.Add("triggerDescription is empty");

                if (!string.IsNullOrWhiteSpace(node.machineId))
                {
                    if (!machines.TryGetValue(
                            node.machineId,
                            out SceneStateMachine machine))
                    {
                        problems.Add(
                            $"machineId '{node.machineId}' not found in " +
                            "open scenes");
                    }
                    else if (machine.IndexOfState(node.targetStateId) < 0)
                    {
                        problems.Add(
                            $"stateId '{node.targetStateId}' not found on " +
                            $"'{node.machineId}'");
                    }
                }

                if (problems.Count == 0)
                    continue;

                allOk = false;
                EditorGUILayout.HelpBox(
                    $"[{node.nodeId ?? "(no id)"}] " +
                    string.Join("; ", problems),
                    MessageType.Error);
            }

            if (allOk)
                EditorGUILayout.HelpBox(
                    "All nodes valid.",
                    MessageType.Info);
        }
    }
}
