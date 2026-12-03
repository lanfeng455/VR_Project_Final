using System.Text;
using UnityEditor;
using UnityEngine;
using Game.LLM;
using Game.NPC;
using Game.Story;
using Game.Tools;

namespace Game.EditorTools
{
    /// <summary>
    /// 无 Key 开发菜单：
    /// - 以真实 LLMToolCall 走 npc.Tools.Execute 模拟 set_scene_state；
    /// - 打印当前 System Prompt（检查汤面/汤底/节点/进度块）。
    /// </summary>
    public static class StoryDevMenu
    {
        private const string Root = "Tools/VR Project/LUNA/Story Dev/";

        private static NPCChatController FindNpc()
        {
            NPCChatController npc = Object.FindFirstObjectByType<NPCChatController>();

            if (npc == null)
                EditorUtility.DisplayDialog(
                    "Story Dev",
                    "No NPCChatController in the open scene.",
                    "OK");

            return npc;
        }

        [MenuItem(Root + "Simulate set_scene_state (valid)")]
        private static void SimulateValid()
        {
            var npc = FindNpc();
            if (npc == null) return;

            var call = new LLMToolCall(
                "dev-1",
                "set_scene_state",
                "{\"machineId\":\"bedroom\",\"stateId\":\"furnished\"}");

            Run(npc, call);
        }

        [MenuItem(Root + "Simulate set_scene_state (bad stateId)")]
        private static void SimulateBadState()
        {
            var npc = FindNpc();
            if (npc == null) return;

            var call = new LLMToolCall(
                "dev-2",
                "set_scene_state",
                "{\"machineId\":\"bedroom\",\"stateId\":\"nonsense\"}");

            Run(npc, call);
        }

        [MenuItem(Root + "Simulate set_scene_state (backward)")]
        private static void SimulateBackward()
        {
            var npc = FindNpc();
            if (npc == null) return;

            var call = new LLMToolCall(
                "dev-3",
                "set_scene_state",
                "{\"machineId\":\"bedroom\",\"stateId\":\"bare\"}");

            Run(npc, call);
        }

        [MenuItem(Root + "Simulate set_scene_state (repeat current)")]
        private static void SimulateRepeat()
        {
            var npc = FindNpc();
            if (npc == null) return;

            var call = new LLMToolCall(
                "dev-4",
                "set_scene_state",
                "{\"machineId\":\"bedroom\",\"stateId\":\"furnished\"}");

            Run(npc, call);
        }

        private static void Run(NPCChatController npc, LLMToolCall call)
        {
            ToolExecutionResult result = npc.Tools.Execute(call);
            Debug.Log(
                "[Story Dev] set_scene_state -> " +
                $"success={result.Success} changedScene={result.ChangedScene} " +
                $"message=\"{result.Message}\"");
        }

        [MenuItem(Root + "Print System Prompt")]
        private static void PrintSystemPrompt()
        {
            var npc = FindNpc();
            if (npc == null) return;

            NPCPersonality personality = npc.Personality;

            if (personality == null)
            {
                EditorUtility.DisplayDialog(
                    "Story Dev",
                    "NPC has no personality assigned.",
                    "OK");

                return;
            }

            Debug.Log(
                "[Story Dev] System Prompt:\n" +
                personality.BuildSystemPrompt());
        }

        [MenuItem(Root + "Print Tool Specs")]
        private static void PrintToolSpecs()
        {
            var npc = FindNpc();
            if (npc == null) return;

            var builder = new StringBuilder();

            foreach (LLMToolSpec spec in npc.Tools.BuildSpecs())
            {
                builder.Append(spec.Name).AppendLine()
                    .Append(spec.Description).AppendLine()
                    .Append(spec.ParametersJson).AppendLine().AppendLine();
            }

            Debug.Log("[Story Dev] Tool specs:\n" + builder);
        }

        [MenuItem(Root + "Reset Story Progress")]
        private static void ResetProgress()
        {
            StoryRuntime.Reset();
            Debug.Log("[Story Dev] story progress reset.");
        }
    }
}
