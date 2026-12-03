using System.Collections.Generic;

namespace Game.Story
{
    /// <summary>
    /// 海龟汤剧本的运行时进度。
    /// 绝不能把进度写进 ScriptableObject 字段：
    /// 编辑器 Play 模式下 SO 改动会被持久化回资产。
    /// </summary>
    public static class StoryRuntime
    {
        private static readonly HashSet<string> triggeredNodes =
            new HashSet<string>();

        public static IReadOnlyCollection<string> TriggeredNodes => triggeredNodes;

        /// <summary>
        /// 当前这一轮问答里最后被标记的节点 id。
        /// 每轮请求开始时清空，供回答完成后追加精彩提问补充。
        /// </summary>
        public static string LastMarkedNodeId { get; private set; }

        /// <summary>开始新一轮问答，清掉上一轮的节点标记。</summary>
        public static void BeginTurn()
        {
            LastMarkedNodeId = null;
        }

        public static void MarkNodeTriggered(string nodeId)
        {
            if (string.IsNullOrWhiteSpace(nodeId))
                return;

            triggeredNodes.Add(nodeId);
            LastMarkedNodeId = nodeId;
        }

        public static bool IsNodeTriggered(string nodeId)
        {
            return !string.IsNullOrWhiteSpace(nodeId) &&
                   triggeredNodes.Contains(nodeId);
        }

        /// <summary>重置进度（编辑器重开局/测试用）。</summary>
        public static void Reset()
        {
            triggeredNodes.Clear();
            LastMarkedNodeId = null;
        }
    }
}
