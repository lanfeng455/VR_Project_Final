using System.Collections;
using System.Collections.Generic;
using System.Text;
using Game.LLM;
using Game.Story;
using Game.Voice;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.UI
{
    /// <summary>
    /// 回答界面控制器，挂在回答页根节点上。
    /// 页面显示时接管语音输入：玩家按 A 说话，转写文本交给 LLM 判定，
    /// 判定正确则标记该题已答对，答完整批后解锁下一批。
    /// 页面激活期间会临时关闭 VoiceChatController 的问答链路，
    /// 避免同一句话同时被当成向 NPC 提问。
    /// </summary>
    public sealed class AnswerQuizController : MonoBehaviour
    {
        [Header("内容")]
        [SerializeField] private AnswerQuiz quiz;

        [Tooltip("Resources 下的 LLM 配置路径，不含 .json。")]
        [SerializeField] private string configResourcePath = "LLM/llm-config";

        [Header("语音")]
        [SerializeField] private WhisperVoiceInput voice;
        [SerializeField] private VoiceChatController voiceChat;

        [Header("界面")]
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text batchLabel;
        [SerializeField] private TMP_Text questionsText;
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private Button prevButton;
        [SerializeField] private Button nextButton;

        [Header("全部答完")]
        [Tooltip("所有批次答完后，由 TTS 播放的庆祝台词。")]
        [SerializeField, TextArea(2, 4)]
        private string celebrationLine =
            "Every answer is in place. The whole story is complete. Well done.";

        [Header("颜色")]
        [SerializeField] private Color solvedColor =
            new Color(0.55f, 0.85f, 0.6f, 1f);
        [SerializeField] private Color activeColor = Color.white;
        [SerializeField] private Color pendingColor =
            new Color(0.62f, 0.62f, 0.62f, 1f);
        [SerializeField] private Color errorColor =
            new Color(0.9f, 0.45f, 0.4f, 1f);

        /// <summary>
        /// 全部批次答完时触发一次（用于询问是否进入复盘）。
        /// 已在页面打开时全部答完的不会重复触发。
        /// </summary>
        public event System.Action AllSolved;

        private ILLMProvider provider;

        // 回答页可能同时存在于多块电视屏（客厅 + 卧室镜像）。
        // 当前批次与状态提示是共享的，任何一块屏翻页/判定都广播给全部。
        private static readonly List<AnswerQuizController> live =
            new List<AnswerQuizController>();

        private static int sharedBatch;
        private static string sharedStatus = "Press A and say your answer.";
        private static bool sharedStatusError;
        private static bool judging;

        // 两块屏会同时开/关问答链路，用引用计数避免其中一个把聊天
        // 恢复成 false（后开的那块记下的本来就是已关闭状态）。
        private static int chatLocks;
        private static bool chatWasEnabled;

        private bool allSolvedRaised;

        private void Awake()
        {
            if (voice == null)
                voice = FindFirstObjectByType<WhisperVoiceInput>();

            if (voiceChat == null)
                voiceChat = FindFirstObjectByType<VoiceChatController>();

            CreateProvider();
        }

        private void OnEnable()
        {
            if (!live.Contains(this))
                live.Add(this);

            if (voice != null)
                voice.FinalTranscript += HandleTranscript;

            // 回答期间不要把这句转写再发给 NPC。
            if (voiceChat != null)
            {
                if (chatLocks == 0)
                {
                    chatWasEnabled = voiceChat.ChatEnabled;
                    voiceChat.SetChatEnabled(false);
                }

                chatLocks++;
            }

            sharedStatus = quiz != null &&
                           AnswerQuizRuntime.IsAllSolved(quiz)
                ? "All answers complete."
                : "Press A and say your answer.";
            sharedStatusError = false;
            judging = false;

            // 页面打开时就已全部答完的，不再重复弹复盘询问。
            allSolvedRaised = quiz != null &&
                              AnswerQuizRuntime.IsAllSolved(quiz);

            RefreshAll();
        }

        private void OnDisable()
        {
            live.Remove(this);

            if (voice != null)
                voice.FinalTranscript -= HandleTranscript;

            if (voiceChat != null && chatLocks > 0)
            {
                chatLocks--;

                if (chatLocks == 0)
                    voiceChat.SetChatEnabled(chatWasEnabled);
            }

            judging = false;
        }

        // ---------------- 对外接口 ----------------

        /// <summary>重新渲染当前批次与按钮状态。</summary>
        public void RefreshAll()
        {
            if (quiz == null)
            {
                if (titleText != null)
                    titleText.text = "ANSWERS";

                if (batchLabel != null)
                    batchLabel.text = string.Empty;

                if (questionsText != null)
                    questionsText.text = "No answer quiz assigned.";

                SetStatus("Assign an AnswerQuiz asset in the Inspector.", true);
                UpdateButtons();
                return;
            }

            int maxBatch = AnswerQuizRuntime.MaxUnlockedBatch(quiz);

            if (sharedBatch > maxBatch)
                sharedBatch = Mathf.Max(0, maxBatch);

            if (sharedBatch < 0)
                sharedBatch = 0;

            if (titleText != null)
                titleText.text = quiz.title;

            RenderBatch();
            UpdateButtons();
            ApplyStatusLocal();
        }

        public void NextBatch()
        {
            if (quiz == null)
                return;

            int maxBatch = AnswerQuizRuntime.MaxUnlockedBatch(quiz);

            if (sharedBatch + 1 > maxBatch)
                return;

            sharedBatch++;
            SetStatus("Press A and say your answer.", false);
            BroadcastRefresh();
        }

        public void PrevBatch()
        {
            if (sharedBatch <= 0)
                return;

            sharedBatch--;
            SetStatus("Press A and say your answer.", false);
            BroadcastRefresh();
        }

        /// <summary>提交一条答案文本（语音转写或调试输入均可）。</summary>
        public void SubmitAnswer(string playerText)
        {
            if (judging || quiz == null)
                return;

            if (string.IsNullOrWhiteSpace(playerText))
                return;

            AnswerQuiz.Batch batch = quiz.GetBatch(sharedBatch);

            if (batch == null || batch.questions == null)
                return;

            int index = FirstUnsolved(sharedBatch, batch);

            if (index < 0)
            {
                SetStatus("This batch is already complete.", false);
                return;
            }

            if (provider == null)
            {
                SetStatus("Answer checking is unavailable.", true);
                return;
            }

            StartCoroutine(
                JudgeRoutine(
                    sharedBatch,
                    index,
                    batch.questions[index],
                    playerText)
            );
        }

        /// <summary>所有电视屏重新渲染（批次/题目/按钮/状态）。</summary>
        private static void BroadcastRefresh()
        {
            for (int i = 0; i < live.Count; i++)
            {
                if (live[i] != null)
                    live[i].RefreshAll();
            }
        }

        // ---------------- 内部 ----------------

        private void HandleTranscript(string text)
        {
            SubmitAnswer(text);
        }

        private void CreateProvider()
        {
            if (!LLMConfig.TryLoad(
                    configResourcePath,
                    out LLMConfig.Data config,
                    out string error))
            {
                Debug.LogWarning(
                    "AnswerQuizController: " + error,
                    this
                );

                return;
            }

            provider = new DeepSeekProvider(config.apiKey, config.model);
        }

        private IEnumerator JudgeRoutine(
            int batch,
            int question,
            AnswerQuiz.Question data,
            string playerText)
        {
            judging = true;
            SetStatus("Judging…", false);

            var messages = new System.Collections.Generic.List<LLMMessage>
            {
                new LLMMessage(LLMRole.System, BuildJudgePrompt(data)),
                new LLMMessage(LLMRole.User, playerText)
            };

            LLMResult result = null;

            yield return provider.SendAsync(
                messages,
                response => result = response
            );

            judging = false;

            if (result == null || !result.Success)
            {
                SetStatus("Judge request failed. Try again.", true);
                yield break;
            }

            if (!TryParseJudgeResponse(
                    result.Content,
                    out bool correct,
                    out string feedback))
            {
                SetStatus("Judge response was not understood. Try again.", true);
                yield break;
            }

            if (string.IsNullOrWhiteSpace(feedback))
                feedback = correct ? "Correct." : "Not quite. Try again.";

            if (correct)
            {
                AnswerQuizRuntime.MarkSolved(batch, question);

                if (AnswerQuizRuntime.IsAllSolved(quiz))
                {
                    SetStatus("All answers complete.", false);

                    string celebration = string.IsNullOrWhiteSpace(celebrationLine)
                        ? "Every answer is in place. The whole story is complete. Well done."
                        : celebrationLine.Trim();

                    feedback = feedback.TrimEnd() + " " + celebration;

                    // 链路：全部答完 -> 询问是否进入复盘 -> 由提示板调用 PlayRecap。
                    if (!allSolvedRaised)
                    {
                        allSolvedRaised = true;
                        AllSolved?.Invoke();
                    }
                }
                else if (AnswerQuizRuntime.IsBatchSolved(quiz, batch))
                {
                    SetStatus("Batch complete. Next batch unlocked.", false);
                }
                else
                {
                    SetStatus("Correct.", false);
                }

                BroadcastRefresh();
            }
            else
            {
                SetStatus("Not quite. Try again.", true);
            }

            // 反馈台词走对话气泡，现有 TTS 会订阅 SpeechRequested 并朗读。
            DialogueBubble.Show(feedback);
        }

        private static string BuildJudgePrompt(AnswerQuiz.Question data)
        {
            var builder = new StringBuilder();

            builder.AppendLine(
                "You validate a player's answer in a mystery puzzle.");
            builder.AppendLine(
                "Judge only whether the player's answer is semantically the " +
                "same as the expected answer. Ignore grammar, word order, " +
                "politeness and extra words.");
            builder.AppendLine(
                "The player may read the whole sentence aloud. Focus on " +
                "whether the missing part matches the expected answer.");
            builder.AppendLine();

            builder.AppendLine(
                "Question shown to the player: " + data.unansweredText);

            builder.AppendLine(
                "Expected answer: " + data.expectedAnswer);

            if (!string.IsNullOrWhiteSpace(data.judgeHint))
                builder.AppendLine("Additional criteria: " + data.judgeHint);

            builder.AppendLine();
            builder.AppendLine(
                "Reply in exactly two lines. Do not add any other lines.");
            builder.AppendLine(
                "Line 1: YES if the answer matches, otherwise NO.");
            builder.AppendLine(
                "Line 2: one short, natural sentence of feedback in English. " +
                "If the answer is correct, confirm it. If it is wrong, " +
                "encourage another try without revealing the expected answer.");

            return builder.ToString();
        }

        private static bool TryParseJudgeResponse(
            string content,
            out bool correct,
            out string feedback)
        {
            correct = false;
            feedback = string.Empty;

            if (string.IsNullOrWhiteSpace(content))
                return false;

            string[] lines = content
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Split('\n');

            string verdictLine = null;
            var feedbackBuilder = new StringBuilder();

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i]
                    .Trim()
                    .Trim('-', '*', '`', ' ', '\t');

                if (string.IsNullOrEmpty(line))
                    continue;

                if (verdictLine == null)
                {
                    verdictLine = line;
                    continue;
                }

                if (feedbackBuilder.Length > 0)
                    feedbackBuilder.Append(' ');

                feedbackBuilder.Append(line);
            }

            if (verdictLine == null)
                return false;

            string upper = verdictLine.ToUpperInvariant();

            if (upper == "YES" ||
                upper.StartsWith("YES ") ||
                upper.StartsWith("YES.") ||
                upper.StartsWith("YES:") ||
                upper.StartsWith("YES,") ||
                upper.StartsWith("YES!"))
            {
                correct = true;
            }
            else if (upper == "NO" ||
                     upper.StartsWith("NO ") ||
                     upper.StartsWith("NO.") ||
                     upper.StartsWith("NO:") ||
                     upper.StartsWith("NO,") ||
                     upper.StartsWith("NO!"))
            {
                correct = false;
            }
            else
            {
                return false;
            }

            // 兼容 "YES. Great." / "NO - Try again." 这种单行回复。
            int separator = verdictLine.IndexOfAny(
                new[] { '.', ':', '-', '—' });

            if (separator >= 0)
            {
                string trailing = verdictLine
                    .Substring(separator + 1)
                    .Trim();

                if (!string.IsNullOrEmpty(trailing))
                {
                    if (feedbackBuilder.Length > 0)
                        feedbackBuilder.Insert(0, trailing + " ");
                    else
                        feedbackBuilder.Append(trailing);
                }
            }

            feedback = feedbackBuilder.ToString().Trim();
            return true;
        }

        private void RenderBatch()
        {
            AnswerQuiz.Batch batch = quiz.GetBatch(sharedBatch);

            if (batchLabel != null)
            {
                string title = string.IsNullOrWhiteSpace(batch?.title)
                    ? "Batch " + (sharedBatch + 1)
                    : batch.title;

                batchLabel.text =
                    title + "  (" + (sharedBatch + 1) + " / " +
                    quiz.BatchCount + ")";
            }

            if (questionsText == null)
                return;

            if (batch == null || batch.questions == null ||
                batch.questions.Count == 0)
            {
                questionsText.text = "No questions in this batch.";
                return;
            }

            var builder = new StringBuilder();
            int current = FirstUnsolved(sharedBatch, batch);

            for (int i = 0; i < batch.questions.Count; i++)
            {
                if (i > 0)
                    builder.Append('\n');

                AnswerQuiz.Question question = batch.questions[i];
                bool solved = AnswerQuizRuntime.IsSolved(sharedBatch, i);

                Color color = solved
                    ? solvedColor
                    : (i == current ? activeColor : pendingColor);

                string text = solved
                    ? question.solvedText
                    : question.unansweredText;

                builder.Append("<color=#")
                    .Append(ColorUtility.ToHtmlStringRGB(color))
                    .Append('>')
                    .Append(i + 1)
                    .Append(". ")
                    .Append(text)
                    .Append("</color>");
            }

            questionsText.text = builder.ToString();
        }

        private void UpdateButtons()
        {
            int maxBatch = quiz != null
                ? AnswerQuizRuntime.MaxUnlockedBatch(quiz)
                : -1;

            bool canBack = sharedBatch > 0;

            bool canNext = quiz != null &&
                           sharedBatch + 1 <= maxBatch &&
                           AnswerQuizRuntime.IsBatchSolved(quiz, sharedBatch);

            if (prevButton != null)
                prevButton.interactable = canBack;

            if (nextButton != null)
                nextButton.interactable = canNext;
        }

        private int FirstUnsolved(int batch, AnswerQuiz.Batch data)
        {
            if (data == null || data.questions == null)
                return -1;

            for (int i = 0; i < data.questions.Count; i++)
            {
                if (!AnswerQuizRuntime.IsSolved(batch, i))
                    return i;
            }

            return -1;
        }

        /// <summary>共享状态提示：更新所有电视屏上的同一行文字。</summary>
        private static void SetStatus(string message, bool error)
        {
            sharedStatus = message;
            sharedStatusError = error;

            for (int i = 0; i < live.Count; i++)
            {
                if (live[i] != null)
                    live[i].ApplyStatusLocal();
            }
        }

        private void ApplyStatusLocal()
        {
            if (statusText == null)
                return;

            statusText.text = sharedStatus;
            statusText.color = sharedStatusError ? errorColor : pendingColor;
        }
    }
}
