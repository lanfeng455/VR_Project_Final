using UnityEngine;
using Game.UI;

namespace Game.Story
{
    /// <summary>
    /// 剧本旁白：订阅所有状态机的 StateChanged，
    /// 命中 TurtleSoupStory 中指向该转移的节点时记录进度
    /// 并用 DialogueBubble 播报节点台词（不经 LLM，保护单 token 契约）。
    /// </summary>
    public sealed class StoryNarrator : MonoBehaviour
    {
        [SerializeField] private TurtleSoupStory story;

        [Tooltip("旁白气泡停留秒数。")]
        [SerializeField, Range(1f, 20f)] private float bubbleSeconds = 6f;

        private void OnEnable()
        {
            SceneStateMachine.AnyStateChanged += HandleStateChanged;
        }

        private void OnDisable()
        {
            SceneStateMachine.AnyStateChanged -= HandleStateChanged;
        }

        private void HandleStateChanged(string machineId, string stateId)
        {
            if (story == null)
                return;

            for (int i = 0; i < story.keyNodes.Count; i++)
            {
                TurtleSoupStory.KeyNode node = story.keyNodes[i];

                if (node.machineId != machineId ||
                    node.targetStateId != stateId ||
                    StoryRuntime.IsNodeTriggered(node.nodeId))
                {
                    continue;
                }

                StoryRuntime.MarkNodeTriggered(node.nodeId);

                if (!string.IsNullOrWhiteSpace(node.replyOnHit))
                    ShowBubble(node.replyOnHit);

                // 一次转移只触发一个节点。
                return;
            }
        }

        private void ShowBubble(string text)
        {
            DialogueBubble.Show(text);
            CancelInvoke(nameof(HideBubble));
            Invoke(nameof(HideBubble), bubbleSeconds);
        }

        private void HideBubble()
        {
            DialogueBubble.HideCurrent();
        }
    }
}
