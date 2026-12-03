using System.Collections.Generic;
using System.Text;
using Game.Story;
using UnityEngine;

namespace Game.Tools
{
    /// <summary>
    /// 由 LLM 标记"玩家这句封闭式问题已经确立了某个故事节点"。
    /// 只做语义判定，不做关键词匹配：
    /// 主语是不是 B、是不是在问别人、是不是中途改口，都交给模型判断。
    /// 标记后：关键节点可推进状态机；精彩提问只用于追加补充文本。
    /// </summary>
    public sealed class MarkStoryNodeTool : ILLMTool
    {
        private readonly TurtleSoupStory story;

        public MarkStoryNodeTool(TurtleSoupStory story)
        {
            this.story = story;
        }

        public string Name => "mark_story_node";

        public string Description =>
            "Record that the player's closed yes/no question has clearly " +
            "established one of the story nodes listed in the system prompt. " +
            "Only call when the subject is B / the victim / the deceased and " +
            "the node is clearly established. Never call for open-ended, " +
            "vague, off-topic, or mid-sentence corrected questions.";

        public bool ChangesScene => true;

        public string ParametersJson => BuildSchema();

        public bool IsAvailable(out string reason)
        {
            if (story == null)
            {
                reason = "No story asset is assigned.";
                return false;
            }

            if (story.AllNodeIds().Count == 0)
            {
                reason = "The story has no nodes.";
                return false;
            }

            reason = null;
            return true;
        }

        public ToolExecutionResult Execute(string argumentsJson)
        {
            if (!ToolArguments.TryGetString(
                    argumentsJson,
                    "nodeId",
                    out string nodeId))
            {
                return ToolExecutionResult.Fail(
                    "Missing required argument 'nodeId'.");
            }

            if (story == null || !story.AllNodeIds().Contains(nodeId))
            {
                return ToolExecutionResult.Fail(
                    "Unknown nodeId '" + nodeId + "'.");
            }

            StoryRuntime.MarkNodeTriggered(nodeId);

            Debug.Log("[STORY] node marked: " + nodeId);

            // 带状态机的关键节点，标记的同时推进场景。
            TurtleSoupStory.KeyNode node = story.FindNode(nodeId);

            if (node != null &&
                !string.IsNullOrWhiteSpace(node.machineId) &&
                !string.IsNullOrWhiteSpace(node.targetStateId))
            {
                if (!SceneStateMachine.TrySetState(
                        node.machineId,
                        node.targetStateId,
                        out string message))
                {
                    return ToolExecutionResult.Fail(message);
                }
            }

            return ToolExecutionResult.Ok(
                "Node '" + nodeId + "' recorded.");
        }

        private string BuildSchema()
        {
            var builder = new StringBuilder();
            builder.Append(
                "{\"type\":\"object\",\"properties\":{" +
                "\"nodeId\":{\"type\":\"string\",\"enum\":[");

            List<string> ids = story != null
                ? story.AllNodeIds()
                : new List<string>();

            for (int i = 0; i < ids.Count; i++)
            {
                if (i > 0)
                    builder.Append(',');

                builder.Append('"').Append(ids[i]).Append('"');
            }

            builder.Append("]}},\"required\":[\"nodeId\"]}");
            return builder.ToString();
        }
    }
}
