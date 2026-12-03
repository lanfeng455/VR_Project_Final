using System;
using UnityEngine;
using Game.Voice;

namespace Game.Tutorial
{
    /// <summary>
    /// 本地关键词检测：订阅 Whisper 转写结果，
    /// 文本同时含 allOf 的每一项、且（anyOf 为空或含任一项）时命中。
    /// 例："B 是作家/小说家吗" → allOf=["B"]，anyOf=["作家","小说家","writer","novelist"]。
    /// 用于新手教学的本地判定，不依赖 LLM。
    /// </summary>
    public sealed class KeywordGate : MonoBehaviour
    {
        [Tooltip("文本必须包含这里的每一项（不区分大小写）。")]
        [SerializeField] private string[] allOf;

        [Tooltip("文本至少包含这里的任一项；留空表示不限。")]
        [SerializeField] private string[] anyOf;

        [Tooltip("命中一次后是否继续监听（供多轮判定）。")]
        [SerializeField] private bool onceOnly = true;

        public bool Triggered { get; private set; }
        public string LastMatchText { get; private set; }
        public event Action<string> Matched;

        private WhisperVoiceInput voice;
        private bool subscribed;

        private void Awake()
        {
            Reset();
        }

        /// <summary>清除命中状态，允许本轮教程重新判定。</summary>
        public void Reset()
        {
            Triggered = false;
            LastMatchText = null;
        }

        private void Start()
        {
            voice = FindFirstObjectByType<WhisperVoiceInput>();

            if (voice == null)
            {
                Debug.LogWarning(
                    "[TUTORIAL] KeywordGate: 场景里没有 WhisperVoiceInput，" +
                    "无法监听语音转写。",
                    this
                );

                return;
            }

            voice.FinalTranscript += HandleTranscript;
            subscribed = true;
        }

        private void OnDestroy()
        {
            if (subscribed && voice != null)
                voice.FinalTranscript -= HandleTranscript;
        }

        /// <summary>外部直接送入文本判定（测试/文本输入通道共用）。</summary>
        public bool Feed(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return false;

            if (Triggered && onceOnly)
                return false;

            string hay = text.ToLowerInvariant();

            if (allOf != null)
            {
                for (int i = 0; i < allOf.Length; i++)
                {
                    if (string.IsNullOrWhiteSpace(allOf[i]))
                        continue;

                    if (!hay.Contains(allOf[i].ToLowerInvariant()))
                        return false;
                }
            }

            if (anyOf != null && anyOf.Length > 0)
            {
                bool any = false;

                for (int i = 0; i < anyOf.Length; i++)
                {
                    if (string.IsNullOrWhiteSpace(anyOf[i]))
                        continue;

                    if (hay.Contains(anyOf[i].ToLowerInvariant()))
                    {
                        any = true;
                        break;
                    }
                }

                if (!any)
                    return false;
            }

            Triggered = true;
            LastMatchText = text;
            Debug.Log("[TUTORIAL] keyword hit: " + text, this);
            Matched?.Invoke(text);
            return true;
        }

        private void HandleTranscript(string text)
        {
            Feed(text);
        }
    }
}
