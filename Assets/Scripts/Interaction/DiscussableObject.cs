using Game.UI;
using UnityEngine;

namespace Game.Interaction
{
    /// <summary>
    /// 可讨论物体：手柄射线命中后显示描边与 B 提示，
    /// 按 B 播放预设的英文提示语，并显示中文字幕。
    /// 物体必须带 Collider，且只有在激活状态下才可交互。
    /// </summary>
    public sealed class DiscussableObject : MonoBehaviour
    {
        [Tooltip("英文提示语，交给 TTS 朗读。")]
        [TextArea(2, 5)]
        [SerializeField] private string promptSpeech;

        [Tooltip("中文提示字幕，只显示、不朗读。")]
        [TextArea(2, 5)]
        [SerializeField] private string promptSubtitle;

        public bool CanInteract =>
            isActiveAndEnabled &&
            gameObject.activeInHierarchy &&
            (!string.IsNullOrWhiteSpace(promptSpeech) ||
             !string.IsNullOrWhiteSpace(promptSubtitle));

        public void PlayPrompt()
        {
            if (!CanInteract)
                return;

            DialogueBubble bubble = DialogueBubble.Instance;

            if (bubble == null)
                return;

            bool hasSpeech = !string.IsNullOrWhiteSpace(promptSpeech);
            bool hasSubtitle = !string.IsNullOrWhiteSpace(promptSubtitle);

            if (hasSpeech && hasSubtitle)
            {
                // 提示不进 LUNA LOG。
                bubble.ShowBilingual(
                    promptSpeech,
                    promptSubtitle,
                    false
                );
            }
            else if (hasSpeech)
            {
                bubble.ShowText(promptSpeech);
            }
            else
            {
                // 只有中文时只显示，不送 TTS。
                bubble.ShowBilingual(
                    string.Empty,
                    promptSubtitle,
                    false);
            }
        }
    }
}
