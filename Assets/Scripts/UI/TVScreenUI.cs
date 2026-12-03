using System.Collections.Generic;
using System.Text;
using Game.Core;
using Game.Story;
using TMPro;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Game.UI
{
    /// <summary>
    /// 电视屏显示层控制器。
    /// 界面物体由编辑器菜单 Tools/VR Project/LUNA/Build TV UI In Scene
    /// 一次性生成并保存到场景中，运行时这里负责：
    /// 切换 首页 / LOG / 回答 三个界面的显隐、写入文字、驱动月亮波纹，
    /// 以及回答界面的解锁判定。
    /// </summary>
    public sealed class TVScreenUI : MonoBehaviour
    {
        /// <summary>电视屏当前显示哪一页。</summary>
        public enum TVPage
        {
            Home,
            Log,
            Answer
        }

        public static TVScreenUI Instance { get; private set; }

        // 场景里可能有多块电视屏（客厅 + 卧室镜像），
        // 页面状态必须共享，否则一块切页另一块不动。
        private static readonly List<TVScreenUI> instances =
            new List<TVScreenUI>();

        private static TVPage currentPage = TVPage.Home;

        [Header("界面根节点")]
        [Tooltip("界面 A：月亮 + LUNA + Need A Hint? + 六条提示。")]
        [SerializeField] private GameObject homeRoot;

        [Tooltip("界面 B：LUNA LOG 问答记录。")]
        [SerializeField] private GameObject logRoot;

        [Tooltip("界面 C：回答界面。到达最后 Stage 后才可打开。")]
        [SerializeField] private GameObject answerRoot;

        [Header("月亮")]
        [SerializeField] private LunaMoonGraphic homeMoon;
        [SerializeField] private LunaMoonGraphic logMoon;

        [Header("界面 B 文本")]
        [SerializeField] private TMP_Text logText;
        [SerializeField] private string emptyLogText = "No questions yet.";
        [SerializeField] private string questionLabel = "Question: ";
        [SerializeField] private string keyQuestionLabel = "Key Question: ";
        [SerializeField] private string answerLabel = "Answer: ";

        [Header("回答界面解锁")]
        [Tooltip("到达该状态机的目标状态后，回答界面解锁。")]
        [SerializeField] private string unlockMachineId = "apartment";
        [SerializeField] private string unlockStateId = "stage_4";

        [Tooltip("回答界面的导航按钮；未解锁时隐藏。")]
        [SerializeField] private GameObject answerNavButton;

        [Tooltip("回答界面控制器，切到该页时刷新内容。可留空。")]
        [SerializeField] private AnswerQuizController answerController;

        [Header("颜色")]
        [SerializeField] private Color textColor =
            new Color(0.95f, 0.95f, 0.95f, 1f);
        [SerializeField] private Color dimColor =
            new Color(0.86f, 0.86f, 0.86f, 1f);
        [SerializeField] private Color keyQuestionColor =
            new Color(0.78f, 0.35f, 0.32f, 1f);

        [Header("输入")]
        [Tooltip("编辑器/PC 上用 L 键在首页与 LOG 之间切换。")]
        [SerializeField] private bool enableLogKey = true;

        [Tooltip("自动跟随对话气泡的打字机状态驱动波纹。")]
        [SerializeField] private bool autoDriveSpeaking = true;

        private bool showingLog;
        private bool showingAnswer;
        private bool answerUnlocked;
        private bool bound;
        private bool unlockBound;

        public bool IsShowingLog => showingLog;
        public bool IsShowingAnswer => showingAnswer;
        public bool AnswerUnlocked => answerUnlocked;

        private void Awake()
        {
            if (Instance == null)
                Instance = this;

            if (!instances.Contains(this))
                instances.Add(this);

#if UNITY_EDITOR
            // 编辑器里 OVROverlayCanvas 的合成不会在 Game 视图生效，
            // 关掉它才能直接看到 World Space UI。
            OVROverlayCanvas overlay = GetComponent<OVROverlayCanvas>();

            if (overlay != null)
                overlay.enabled = false;

            gameObject.layer = 0;
#endif

            if (answerNavButton != null)
                answerNavButton.SetActive(false);

            // 只应用本地状态，不广播：其它实例可能还没 Awake。
            ApplyPage(currentPage);
        }

        private void Start()
        {
            Bind();
            BindUnlock();

            // 全部实例都已注册，补一次对齐。
            ApplyPage(currentPage);
        }

        private void OnDestroy()
        {
            instances.Remove(this);

            Unbind();
            UnbindUnlock();

            if (Instance == this)
                Instance = instances.Count > 0 ? instances[0] : null;
        }

        private void Update()
        {
            if (autoDriveSpeaking)
            {
                DialogueBubble bubble = DialogueBubble.Instance;
                SetSpeaking(bubble != null && bubble.IsTyping);
            }

#if ENABLE_INPUT_SYSTEM
            if (enableLogKey &&
                Keyboard.current != null &&
                Keyboard.current.lKey.wasPressedThisFrame)
            {
                if (showingLog || showingAnswer)
                    ShowHome();
                else
                    ShowLog();
            }
#endif
        }

        // ---------------- 对外接口 ----------------

        /// <summary>切到界面 A（月亮 + Need A Hint?），所有电视屏同步。</summary>
        public void ShowHome()
        {
            SetPage(TVPage.Home);
        }

        /// <summary>切到界面 B（LUNA LOG），所有电视屏同步。</summary>
        public void ShowLog()
        {
            SetPage(TVPage.Log);
        }

        /// <summary>切到界面 C（回答界面），所有电视屏同步。未解锁时不响应。</summary>
        public void ShowAnswer()
        {
            if (!answerUnlocked || answerRoot == null)
                return;

            SetPage(TVPage.Answer);
        }

        /// <summary>全局切页：广播到场景内所有电视屏。</summary>
        public static void SetPage(TVPage page)
        {
            if (page == TVPage.Answer && !AnyUnlocked())
                return;

            currentPage = page;

            for (int i = 0; i < instances.Count; i++)
            {
                TVScreenUI screen = instances[i];

                if (screen != null)
                    screen.ApplyPage(page);
            }
        }

        private void ApplyPage(TVPage page)
        {
            if (page == TVPage.Answer && !answerUnlocked)
                page = TVPage.Log;

            showingLog = page == TVPage.Log;
            showingAnswer = page == TVPage.Answer;

            SetActive(homeRoot, page == TVPage.Home);
            SetActive(logRoot, page == TVPage.Log);
            SetActive(answerRoot, page == TVPage.Answer);
            SetSpeaking(false);

            if (page == TVPage.Log)
                RefreshLog();
        }

        private static bool AnyUnlocked()
        {
            for (int i = 0; i < instances.Count; i++)
            {
                if (instances[i] != null && instances[i].answerUnlocked)
                    return true;
            }

            return false;
        }

        /// <summary>驱动月亮波纹：主持人说话时 true。</summary>
        public void SetSpeaking(bool value)
        {
            if (homeMoon != null)
                homeMoon.SetSpeaking(value);

            if (logMoon != null)
                logMoon.SetSpeaking(value);
        }

        /// <summary>
        /// 追加一条问答记录。isKey 决定 Question 行是否用强调色。
        /// 闲聊不应传到这里（见 GameManager 的 isChitchat 过滤）。
        /// </summary>
        public void AddEntry(string question, string answer, bool isKey)
        {
            GameManager manager = GameManager.Instance;

            if (manager == null)
                return;

            int id = manager.RecordQuestion(question, isKey, false);

            if (id > 0 && !string.IsNullOrWhiteSpace(answer))
                manager.RecordAnswer(id, answer);
        }

        public void RefreshLog()
        {
            if (logText == null)
                return;

            GameManager manager = GameManager.Instance;

            if (manager == null || manager.Questions.Count == 0)
            {
                logText.text = emptyLogText;
                return;
            }

            var builder = new StringBuilder();
            int shown = 0;

            for (int i = 0; i < manager.Questions.Count; i++)
            {
                TurtleSoupEntry entry = manager.Questions[i];

                // 闲聊不进 LOG，只保留真正的提问。
                if (entry.isChitchat)
                    continue;

                if (shown > 0)
                    builder.Append('\n');

                string label = entry.isKey
                    ? keyQuestionLabel
                    : questionLabel;

                string color = ColorUtility.ToHtmlStringRGB(
                    entry.isKey ? keyQuestionColor : textColor
                );

                string answer = string.IsNullOrWhiteSpace(entry.answer)
                    ? "…"
                    : entry.answer.Trim();

                builder.AppendFormat(
                    "<color=#{0}>{1}{2}</color>\n<color=#{3}>{4}{5}</color>",
                    color,
                    label,
                    entry.question,
                    ColorUtility.ToHtmlStringRGB(dimColor),
                    answerLabel,
                    answer
                );

                shown++;
            }

            logText.text = shown == 0 ? emptyLogText : builder.ToString();
        }

        // ---------------- 内部 ----------------

        private void Bind()
        {
            if (bound)
                return;

            GameManager manager = GameManager.Instance;

            if (manager == null)
            {
                Debug.LogWarning(
                    "TVScreenUI: no GameManager found in the scene.",
                    this
                );

                return;
            }

            manager.QuestionsChanged += RefreshLog;
            bound = true;

            RefreshLog();
        }

        private void Unbind()
        {
            if (!bound)
                return;

            GameManager manager = GameManager.Instance;

            if (manager != null)
                manager.QuestionsChanged -= RefreshLog;

            bound = false;
        }

        private void BindUnlock()
        {
            if (unlockBound)
                return;

            SceneStateMachine.AnyStateChanged += OnAnyStateChanged;
            unlockBound = true;

            // 场景可能一开局就已经在终态（测试场景），这里补一次判定。
            if (SceneStateMachine.Registry.TryGetValue(
                    unlockMachineId,
                    out SceneStateMachine machine) &&
                machine != null &&
                machine.CurrentStateId == unlockStateId)
            {
                SetUnlocked(true);
            }
        }

        private void UnbindUnlock()
        {
            if (!unlockBound)
                return;

            SceneStateMachine.AnyStateChanged -= OnAnyStateChanged;
            unlockBound = false;
        }

        private void OnAnyStateChanged(string machineId, string stateId)
        {
            if (machineId == unlockMachineId && stateId == unlockStateId)
                SetUnlocked(true);
        }

        private void SetUnlocked(bool value)
        {
            answerUnlocked = value;

            if (answerNavButton != null)
                answerNavButton.SetActive(value);
        }

        private static void SetActive(GameObject target, bool value)
        {
            if (target != null && target.activeSelf != value)
                target.SetActive(value);
        }
    }
}
