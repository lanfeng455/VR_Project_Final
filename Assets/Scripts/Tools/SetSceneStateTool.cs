using System.Collections.Generic;
using System.Text;
using Game.Story;

namespace Game.Tools
{
    /// <summary>
    /// 把某台场景状态机推进到指定状态。
    /// Schema 的 enum 白名单由 SceneStateMachine 注册表生成；
    /// machineId × stateId 组合错配由运行时交叉校验兜底，
    /// 失败消息列出该 machine 的合法 states 供模型自纠。
    /// </summary>
    public sealed class SetSceneStateTool : ILLMTool
    {
        public string Name => "set_scene_state";

        public string Description =>
            "Advance a room to a story state when the player's question " +
            "clearly hits a key node listed in the system prompt. " +
            "This changes the scene and counts as a key question.";

        public bool ChangesScene => true;

        public string ParametersJson => BuildSchema();

        public bool IsAvailable(out string reason)
        {
            if (SceneStateMachine.Registry.Count == 0)
            {
                reason =
                    "No scene state machine is present in the scene.";
                return false;
            }

            reason = null;
            return true;
        }

        public ToolExecutionResult Execute(string argumentsJson)
        {
            if (!ToolArguments.TryGetString(
                    argumentsJson,
                    "machineId",
                    out string machineId))
            {
                return ToolExecutionResult.Fail(
                    "Missing required argument 'machineId'.");
            }

            if (!ToolArguments.TryGetString(
                    argumentsJson,
                    "stateId",
                    out string stateId))
            {
                return ToolExecutionResult.Fail(
                    "Missing required argument 'stateId'.");
            }

            return SceneStateMachine.TrySetState(machineId, stateId, out string message)
                ? ToolExecutionResult.Ok(message)
                : ToolExecutionResult.Fail(message);
        }

        private static string BuildSchema()
        {
            var builder = new StringBuilder();
            builder.Append(
                "{\"type\":\"object\",\"properties\":{" +
                "\"machineId\":{\"type\":\"string\",\"enum\":[");

            var seenStates = new HashSet<string>();
            bool firstMachine = true;

            foreach (KeyValuePair<string, SceneStateMachine> pair in
                     SceneStateMachine.Registry)
            {
                if (!firstMachine)
                    builder.Append(',');

                builder.Append('"').Append(pair.Key).Append('"');
                firstMachine = false;
            }

            builder.Append(
                "]}," +
                "\"stateId\":{\"type\":\"string\",\"enum\":[");

            bool firstState = true;

            foreach (KeyValuePair<string, SceneStateMachine> pair in
                     SceneStateMachine.Registry)
            {
                var states = pair.Value.States;

                for (int i = 0; i < states.Count; i++)
                {
                    string id = states[i].stateId;

                    if (string.IsNullOrWhiteSpace(id) ||
                        !seenStates.Add(id))
                    {
                        continue;
                    }

                    if (!firstState)
                        builder.Append(',');

                    builder.Append('"').Append(id).Append('"');
                    firstState = false;
                }
            }

            builder.Append(
                "]}}," +
                "\"required\":[\"machineId\",\"stateId\"]}");
            return builder.ToString();
        }
    }
}
