using System.Collections.Generic;
using Game.LLM;
using Game.NPC;
using Game.Story;
using UnityEngine;
#if !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

namespace Game.Dev
{
    /// <summary>
    /// 海龟汤快速测试面板：纯文字提问，不依赖头显与麦克风。
    /// 直接调用 NPCChatController.SendMessageAsync，与语音输入共用
    /// 同一条 LLM / 工具链路，因此 mark_story_node、set_scene_state、
    /// reveal_clue、LOG 与 TTS 都会照常发生。
    ///
    /// 输入方式：
    /// - Project Settings 启用 Legacy Input（Both）时：可直接用输入框和按钮；
    /// - 只启用 Input System 时（当前项目）：IMGUI 收不到输入，
    ///   因此改用 Keyboard.current 手写键盘输入。
    ///   Enter 发送、Tab 切换预设、F5 重置、Esc 关闭、PageUp/PageDown 滚动。
    /// </summary>
    public sealed class StoryDebugPanel : MonoBehaviour
    {
        [Tooltip("由 DevTestMode 自动控制时保持 false。")]
        [SerializeField] private bool openOnStart;

        [Tooltip("手动开关热键（仅 Legacy Input 可用）；留 None 则只能由 DevTestMode 控制。")]
        [SerializeField] private KeyCode toggleKey = KeyCode.None;

        [Tooltip("留空则自动查找场景里的 NPCChatController。")]
        [SerializeField] private NPCChatController npc;

        [SerializeField] private float panelWidth = 480f;

        private bool open;
        private string input = string.Empty;
        private string lastQuestion = string.Empty;
        private string lastReply = string.Empty;
        private string lastMarked;
        private bool waiting;
        private Vector2 scroll;

        private readonly List<string> changes = new List<string>();
        private readonly Dictionary<string, string> lastStates =
            new Dictionary<string, string>();

#if !ENABLE_LEGACY_INPUT_MANAGER
        private Keyboard textKeyboard;
        private int presetIndex;
        private float backspaceRepeat;

        private readonly List<string> presetLabels = new List<string>();
        private readonly List<string> presetTexts = new List<string>();
#endif

        private void Awake()
        {
            if (npc == null)
                npc = FindFirstObjectByType<NPCChatController>();

            open = openOnStart;
        }

        private void OnEnable()
        {
            SceneStateMachine.AnyStateChanged += HandleStateChanged;
        }

        private void OnDisable()
        {
            SceneStateMachine.AnyStateChanged -= HandleStateChanged;

#if !ENABLE_LEGACY_INPUT_MANAGER
            if (textKeyboard != null)
                textKeyboard.onTextInput -= HandleTextInput;

            textKeyboard = null;
#endif
        }

        private void Start()
        {
            RefreshStateSnapshot();
            CollectPresets();
        }

        private void Update()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (toggleKey != KeyCode.None && Input.GetKeyDown(toggleKey))
                open = !open;
#else
            if (!open)
                return;

            EnsureTextInput();
            HandleKeyboardInput();
#endif
        }

        /// <summary>DevTestMode 等外部管理器用来开关面板。</summary>
        public void SetOpen(bool value)
        {
            open = value;

#if !ENABLE_LEGACY_INPUT_MANAGER
            if (open)
            {
                EnsureTextInput();
                CollectPresets();
            }
#endif
        }

#if !ENABLE_LEGACY_INPUT_MANAGER
        private void EnsureTextInput()
        {
            if (textKeyboard != null)
                return;

            Keyboard keyboard = Keyboard.current;

            if (keyboard == null)
                return;

            textKeyboard = keyboard;
            textKeyboard.onTextInput += HandleTextInput;
        }

        private void HandleTextInput(char c)
        {
            if (!open)
                return;

            if (c == '\n' || c == '\r' || c == '\t')
                return;

            input += c;
        }

        private void HandleKeyboardInput()
        {
            Keyboard keyboard = Keyboard.current;

            if (keyboard == null)
                return;

            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                open = false;
                return;
            }

            if (keyboard.enterKey.wasPressedThisFrame ||
                keyboard.numpadEnterKey.wasPressedThisFrame)
            {
                string text = string.IsNullOrWhiteSpace(input)
                    ? CurrentPreset()
                    : input;

                Send(text);
                return;
            }

            if (keyboard.tabKey.wasPressedThisFrame)
            {
                if (presetTexts.Count > 0)
                {
                    presetIndex = (presetIndex + 1) % presetTexts.Count;
                }

                return;
            }

            if (keyboard.f5Key.wasPressedThisFrame)
            {
                StoryRuntime.Reset();
                return;
            }

            if (keyboard.pageUpKey.wasPressedThisFrame)
                scroll.y = Mathf.Max(0f, scroll.y - 300f);

            if (keyboard.pageDownKey.wasPressedThisFrame)
                scroll.y += 300f;

            if (keyboard.backspaceKey.wasPressedThisFrame)
            {
                DeleteLast();
                backspaceRepeat = 0.35f;
            }
            else if (keyboard.backspaceKey.isPressed)
            {
                backspaceRepeat -= Time.unscaledDeltaTime;

                if (backspaceRepeat <= 0f)
                {
                    DeleteLast();
                    backspaceRepeat = 0.06f;
                }
            }
            else
            {
                backspaceRepeat = 0f;
            }
        }

        private void DeleteLast()
        {
            if (string.IsNullOrEmpty(input))
                return;

            input = input.Substring(0, input.Length - 1);
        }

        private string CurrentPreset()
        {
            if (presetTexts.Count == 0)
                return string.Empty;

            presetIndex = Mathf.Clamp(presetIndex, 0, presetTexts.Count - 1);

            return presetTexts[presetIndex];
        }
#endif

        private void OnGUI()
        {
            if (!open)
                return;

            if (npc == null)
                npc = FindFirstObjectByType<NPCChatController>();

            float height = Mathf.Max(240f, Screen.height - 24f);

            GUILayout.BeginArea(
                new Rect(12f, 12f, panelWidth, height),
                GUI.skin.box);

            scroll = GUILayout.BeginScrollView(scroll);

            GUILayout.Label(
                "<b>Story Debug Panel</b>" +
                (toggleKey != KeyCode.None ? "  [" + toggleKey + "]" : ""));
            GUILayout.Label(waiting ? "status: waiting..." : "status: idle");

            if (npc == null)
            {
                GUILayout.Label("NPCChatController not found.");
                GUILayout.EndScrollView();
                GUILayout.EndArea();
                return;
            }

#if ENABLE_LEGACY_INPUT_MANAGER
            GUILayout.BeginHorizontal();
            input = GUILayout.TextField(
                input ?? string.Empty,
                GUILayout.MinWidth(200f));
            bool send = GUILayout.Button("Send", GUILayout.Width(60f));
            GUILayout.EndHorizontal();

            bool enter =
                Event.current.type == EventType.KeyDown &&
                (Event.current.keyCode == KeyCode.Return ||
                 Event.current.keyCode == KeyCode.KeypadEnter);

            if (send || enter)
            {
                if (enter)
                    Event.current.Use();

                Send(input);
            }
#else
            GUILayout.Label("Q: " + (input ?? string.Empty) + "_");
            GUILayout.Label(
                "Enter = send   Tab = preset   F5 = reset   " +
                "Esc = close   PgUp/PgDn = scroll");
#endif

            GUILayout.Space(6f);
            GUILayout.Label("Last question: " + lastQuestion);
            GUILayout.Label("Reply:");
            GUILayout.TextArea(
                lastReply ?? string.Empty,
                GUILayout.MinHeight(56f));

            GUILayout.Label(
                "Marked node: " +
                (string.IsNullOrEmpty(lastMarked)
                    ? "(none)"
                    : lastMarked));

            IReadOnlyCollection<string> triggered =
                StoryRuntime.TriggeredNodes;

            GUILayout.Label(
                "Triggered nodes: " +
                (triggered.Count == 0
                    ? "(none)"
                    : string.Join(", ", triggered)));

            GUILayout.Space(6f);
            GUILayout.Label("Scene states:");

            foreach (var pair in SceneStateMachine.Registry)
            {
                if (pair.Value == null)
                    continue;

                GUILayout.Label(
                    "  " + pair.Key + ": " +
                    (pair.Value.CurrentStateId ?? "(none)"));
            }

            if (changes.Count > 0)
            {
                GUILayout.Label("State changes:");

                for (int i = 0; i < changes.Count; i++)
                    GUILayout.Label("  " + changes[i]);
            }

            GUILayout.Space(6f);

#if ENABLE_LEGACY_INPUT_MANAGER
            if (GUILayout.Button("Reset StoryRuntime"))
                StoryRuntime.Reset();
#else
            GUILayout.Label("F5 = Reset StoryRuntime");
#endif

            GUILayout.Space(8f);
            DrawPresets();

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private void CollectPresets()
        {
#if !ENABLE_LEGACY_INPUT_MANAGER
            presetLabels.Clear();
            presetTexts.Clear();

            if (npc == null)
                return;

            TurtleSoupStory story =
                npc.Personality != null ? npc.Personality.Story : null;

            if (story == null)
                return;

            for (int i = 0; i < story.keyNodes.Count; i++)
            {
                TurtleSoupStory.KeyNode node = story.keyNodes[i];

                if (node == null || node.examples == null)
                    continue;

                for (int j = 0; j < node.examples.Length; j++)
                {
                    if (string.IsNullOrWhiteSpace(node.examples[j]))
                        continue;

                    presetLabels.Add(
                        "[" + node.nodeId + "] " + node.examples[j]);
                    presetTexts.Add(node.examples[j]);
                }
            }

            for (int i = 0; i < story.interestingQuestions.Count; i++)
            {
                TurtleSoupStory.InterestingQuestion question =
                    story.interestingQuestions[i];

                if (question == null || question.examples == null)
                    continue;

                for (int j = 0; j < question.examples.Length; j++)
                {
                    if (string.IsNullOrWhiteSpace(question.examples[j]))
                        continue;

                    presetLabels.Add(
                        "[" + question.id + "] " + question.examples[j]);
                    presetTexts.Add(question.examples[j]);
                }
            }

            if (presetTexts.Count > 0)
                presetIndex = Mathf.Clamp(presetIndex, 0, presetTexts.Count - 1);
#endif
        }

        private void DrawPresets()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            TurtleSoupStory story =
                npc.Personality != null ? npc.Personality.Story : null;

            if (story == null)
            {
                GUILayout.Label("No story asset on the NPC personality.");
                return;
            }

            GUILayout.Label("Preset questions:");

            for (int i = 0; i < story.keyNodes.Count; i++)
            {
                TurtleSoupStory.KeyNode node = story.keyNodes[i];

                if (node == null || node.examples == null)
                    continue;

                for (int j = 0; j < node.examples.Length; j++)
                {
                    string example = node.examples[j];

                    if (string.IsNullOrWhiteSpace(example))
                        continue;

                    if (GUILayout.Button(
                            "[" + node.nodeId + "] " + example))
                    {
                        Send(example);
                    }
                }
            }

            for (int i = 0; i < story.interestingQuestions.Count; i++)
            {
                TurtleSoupStory.InterestingQuestion question =
                    story.interestingQuestions[i];

                if (question == null || question.examples == null)
                    continue;

                for (int j = 0; j < question.examples.Length; j++)
                {
                    string example = question.examples[j];

                    if (string.IsNullOrWhiteSpace(example))
                        continue;

                    if (GUILayout.Button(
                            "[" + question.id + "] " + example))
                    {
                        Send(example);
                    }
                }
            }
#else
            GUILayout.Label("Preset questions (Tab cycles, Enter sends):");

            if (presetLabels.Count == 0)
            {
                GUILayout.Label("No story asset on the NPC personality.");
                return;
            }

            for (int i = 0; i < presetLabels.Count; i++)
            {
                GUILayout.Label(
                    (i == presetIndex ? "> " : "   ") + presetLabels[i]);
            }
#endif
        }

        private void Send(string text)
        {
            if (waiting || string.IsNullOrWhiteSpace(text))
                return;

            if (npc == null)
                npc = FindFirstObjectByType<NPCChatController>();

            if (npc == null)
            {
                lastReply = "NPCChatController not found.";
                return;
            }

            // 教程期间组件可能被禁用；直接调用与语音输入同一个入口。
            if (!npc.enabled)
                npc.enabled = true;

            waiting = true;
            lastQuestion = text.Trim();
            lastReply = "(waiting...)";
            lastMarked = null;

            StartCoroutine(npc.SendMessageAsync(lastQuestion, HandleReply));
        }

        private void HandleReply(LLMResult result)
        {
            waiting = false;

            if (result == null)
            {
                lastReply = "(no result)";
            }
            else if (result.Success)
            {
                lastReply = result.Content;
            }
            else
            {
                lastReply = "FAIL: " + result.Error;
            }

            lastMarked = StoryRuntime.LastMarkedNodeId;

            Debug.Log(
                "[STORY TEST] Q: " + lastQuestion + "\n" +
                "A: " + lastReply + "\n" +
                "node: " +
                (string.IsNullOrEmpty(lastMarked)
                    ? "(none)"
                    : lastMarked) + "\n" +
                "scene: " + DescribeStates());
        }

        private void HandleStateChanged(string machineId, string stateId)
        {
            lastStates.TryGetValue(machineId, out string previous);
            lastStates[machineId] = stateId;

            changes.Add(
                machineId + ": " +
                (string.IsNullOrEmpty(previous) ? "?" : previous) +
                " -> " + stateId);

            if (changes.Count > 8)
                changes.RemoveAt(0);
        }

        private void RefreshStateSnapshot()
        {
            lastStates.Clear();

            foreach (var pair in SceneStateMachine.Registry)
            {
                if (pair.Value == null)
                    continue;

                lastStates[pair.Key] =
                    pair.Value.CurrentStateId ?? string.Empty;
            }
        }

        private static string DescribeStates()
        {
            var builder = new System.Text.StringBuilder();

            foreach (var pair in SceneStateMachine.Registry)
            {
                if (pair.Value == null)
                    continue;

                if (builder.Length > 0)
                    builder.Append(", ");

                builder.Append(pair.Key)
                    .Append('=')
                    .Append(pair.Value.CurrentStateId);
            }

            return builder.ToString();
        }
    }
}
