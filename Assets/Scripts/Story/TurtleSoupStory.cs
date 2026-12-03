using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Game.Story
{
    /// <summary>
    /// 海龟汤剧本资产：汤面（谜题陈述）、汤底（真相）与节点表。
    /// 节点分两类：
    /// - keyNodes：关键节点，命中后推进游戏（由 LLM 调用 mark_story_node 判定）。
    /// - interestingQuestions：精彩提问，命中后只追加一两句补充，不推进状态。
    /// 关键节点一定也是精彩提问，所以两者都可以有 extraReply。
    /// 运行时进度放 StoryRuntime，本资产不保存任何会话状态。
    /// </summary>
    [CreateAssetMenu(
        fileName = "New Turtle Soup Story",
        menuName = "Game/Story/Turtle Soup Story"
    )]
    public sealed class TurtleSoupStory : ScriptableObject
    {
        [Serializable]
        public sealed class KeyNode
        {
            [Tooltip("snake_case 唯一 id。")]
            public string nodeId;

            [Tooltip("编辑器显示名，不进 prompt。")]
            public string displayName;

            [Tooltip("给 LLM 的触发条件（英文、中性措辞，不含答案原文）。")]
            [TextArea(2, 5)] public string triggerDescription;

            [Tooltip("封闭式是/否问句示例，帮助模型识别同义问法。" +
                     "必须都是能用 YES/NO 回答的句子。")]
            public string[] examples = new string[0];

            [Tooltip("命中后追加到回答后面的一两句补充。" +
                     "由游戏侧拼接，不经过 LLM。留空则只回答 token。")]
            [TextArea(2, 5)] public string extraReply;

            [Tooltip("命中后的旁白台词，由游戏侧播报，不经过 LLM。")]
            [TextArea(2, 5)] public string replyOnHit;

            [Tooltip("命中后要推进的状态机 id。留空 = 只标记不切场景。")]
            public string machineId;

            [Tooltip("目标状态 id。machineId 为空时忽略。")]
            public string targetStateId;
        }

        [Serializable]
        public sealed class InterestingQuestion
        {
            [Tooltip("snake_case 唯一 id。")]
            public string id;

            [Tooltip("编辑器显示名，不进 prompt。")]
            public string displayName;

            [Tooltip("给 LLM 的判断描述（英文、中性措辞）。")]
            [TextArea(2, 5)] public string description;

            [Tooltip("封闭式是/否问句示例，帮助模型识别同义问法。")]
            public string[] examples = new string[0];

            [Tooltip("命中后追加到回答后面的一两句补充。" +
                     "由游戏侧拼接，不经过 LLM。")]
            [TextArea(2, 5)] public string extraReply;
        }

        [Header("汤面 / 汤底")]
        [TextArea(6, 12)] public string surfaceText;
        [TextArea(6, 20)] public string hiddenTruth;

        [Tooltip("判定锚点：不可违背的关键是非，一条一句。" +
                 "用来防止模型把自杀/他杀之类判反。")]
        public List<string> canonFacts = new List<string>();

        [Header("关键节点（命中后推进游戏）")]
        public List<KeyNode> keyNodes = new List<KeyNode>();

        [Header("精彩提问（命中后只追加补充，不推进）")]
        public List<InterestingQuestion> interestingQuestions =
            new List<InterestingQuestion>();

        public KeyNode FindNode(string nodeId)
        {
            for (int i = 0; i < keyNodes.Count; i++)
            {
                if (keyNodes[i].nodeId == nodeId)
                    return keyNodes[i];
            }

            return null;
        }

        public InterestingQuestion FindInteresting(string nodeId)
        {
            for (int i = 0; i < interestingQuestions.Count; i++)
            {
                if (interestingQuestions[i].id == nodeId)
                    return interestingQuestions[i];
            }

            return null;
        }

        /// <summary>命中某个节点后要追加的补充文本；没有则返回 null。</summary>
        public string GetExtraReply(string nodeId)
        {
            if (string.IsNullOrWhiteSpace(nodeId))
                return null;

            KeyNode node = FindNode(nodeId);

            if (node != null && !string.IsNullOrWhiteSpace(node.extraReply))
                return node.extraReply;

            InterestingQuestion question = FindInteresting(nodeId);

            if (question != null && !string.IsNullOrWhiteSpace(question.extraReply))
                return question.extraReply;

            return null;
        }

        /// <summary>所有可被 mark_story_node 标记的节点 id。</summary>
        public List<string> AllNodeIds()
        {
            var ids = new List<string>();

            for (int i = 0; i < keyNodes.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(keyNodes[i].nodeId))
                    ids.Add(keyNodes[i].nodeId);
            }

            for (int i = 0; i < interestingQuestions.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(interestingQuestions[i].id))
                    ids.Add(interestingQuestions[i].id);
            }

            return ids;
        }

        /// <summary>
        /// 拼进 System Prompt 的剧本块：汤面、汤底、推理策略、节点清单、当前进度。
        /// 每次请求重建，因此进度块始终是最新状态。
        /// </summary>
        public string BuildStoryPromptBlock()
        {
            var builder = new StringBuilder();

            builder.AppendLine(
                "Player questions are in English. Story materials below are in " +
                "Chinese. Understand them, but always reply with the English token.");
            builder.AppendLine();

            builder.AppendLine(
                "[Story puzzle statement — what the player has been told so far]");
            builder.AppendLine(surfaceText);
            builder.AppendLine();

            builder.AppendLine(
                "[Hidden truth — the full answer. " +
                "Never reveal, summarize or hint at it.]");
            builder.AppendLine(hiddenTruth);
            builder.AppendLine();

            if (canonFacts != null && canonFacts.Count > 0)
            {
                builder.AppendLine(
                    "[Canon facts — hard yes/no anchors. " +
                    "These can never be contradicted.]");

                for (int i = 0; i < canonFacts.Count; i++)
                {
                    if (string.IsNullOrWhiteSpace(canonFacts[i]))
                        continue;

                    builder.Append("- ").AppendLine(canonFacts[i].Trim());
                }

                builder.AppendLine();
            }

            builder.AppendLine("[Reasoning policy]");
            builder.AppendLine(
                "- The canon facts above are absolute; never contradict them.");
            builder.AppendLine(
                "- If the question can be answered from the canon facts or the " +
                "hidden truth, answer YES or NO accordingly.");
            builder.AppendLine(
                "- If the question is about a living or physical detail the " +
                "truth does not spell out, common-sense inference is allowed.");
            builder.AppendLine(
                "- Never invent story facts that contradict the truth " +
                "(no accomplice, no second killer, no alternative cause of death).");
            builder.AppendLine(
                "- Use IRRELEVANT only when the question is unrelated to the " +
                "story, or cannot be inferred at all.");
            builder.AppendLine(
                "- When unsure, follow the hidden truth literally instead of " +
                "speculating.");
            builder.AppendLine();
            builder.AppendLine(
                "[Node marking rules — apply to every node in both sections below]");
            builder.AppendLine(
                "When the player's closed yes/no question clearly establishes " +
                "a node, call mark_story_node with its id, then answer normally " +
                "with the single token.");
            builder.AppendLine("- Only closed yes/no questions count.");
            builder.AppendLine(
                "- If the player changes their mind mid-sentence, judge only " +
                "the final question.");
            builder.AppendLine(
                "- Open-ended, vague or only partially related questions " +
                "must NOT be marked.");
            builder.AppendLine("- When unsure, do not mark.");
            builder.AppendLine();

            builder.AppendLine(
                "[Key story nodes — establishing one of these advances the game]");
            builder.AppendLine(
                "Each node below states its own condition. Match the player's " +
                "question against that condition exactly, nothing more.");

            for (int i = 0; i < keyNodes.Count; i++)
            {
                KeyNode node = keyNodes[i];

                builder.Append("- ").Append(node.nodeId).Append(": ")
                    .AppendLine(node.triggerDescription);

                AppendExamples(builder, node.examples);

                if (!string.IsNullOrWhiteSpace(node.machineId) &&
                    !string.IsNullOrWhiteSpace(node.targetStateId))
                {
                    builder.Append("  -> set_scene_state(machineId=\"")
                        .Append(node.machineId)
                        .Append("\", stateId=\"")
                        .Append(node.targetStateId)
                        .AppendLine("\")");
                }
            }

            if (interestingQuestions.Count > 0)
            {
                builder.AppendLine();
                builder.AppendLine(
                    "[Interesting questions — notable, but do NOT advance the game]");
                builder.AppendLine(
                    "Each entry states its own condition. When the player asks " +
                    "one of these, call mark_story_node with its id as well, " +
                    "then answer normally. " +
                    "The game will append a short extra reply on its own.");

                for (int i = 0; i < interestingQuestions.Count; i++)
                {
                    InterestingQuestion question = interestingQuestions[i];

                    if (string.IsNullOrWhiteSpace(question.id))
                        continue;

                    builder.Append("- ").Append(question.id).Append(": ")
                        .AppendLine(question.description);

                    AppendExamples(builder, question.examples);
                }
            }

            builder.AppendLine();
            builder.AppendLine("[Story progress]");

            bool any = false;

            for (int i = 0; i < keyNodes.Count; i++)
            {
                string id = keyNodes[i].nodeId;

                if (StoryRuntime.IsNodeTriggered(id))
                {
                    builder.Append("- triggered: ").AppendLine(id);
                    any = true;
                }
            }

            for (int i = 0; i < interestingQuestions.Count; i++)
            {
                string id = interestingQuestions[i].id;

                if (StoryRuntime.IsNodeTriggered(id))
                {
                    builder.Append("- triggered: ").AppendLine(id);
                    any = true;
                }
            }

            if (!any)
                builder.AppendLine("- no node triggered yet");

            return builder.ToString();
        }

        private static void AppendExamples(StringBuilder builder, string[] examples)
        {
            if (examples == null || examples.Length == 0)
                return;

            bool first = true;

            for (int i = 0; i < examples.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(examples[i]))
                    continue;

                builder.Append(first ? "  examples: " : " | ");
                builder.Append('"').Append(examples[i].Trim()).Append('"');
                first = false;
            }

            if (!first)
                builder.AppendLine();
        }
    }
}
