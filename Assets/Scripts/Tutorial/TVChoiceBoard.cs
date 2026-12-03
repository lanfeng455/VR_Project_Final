using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Tutorial
{
    /// <summary>
    /// 电视选项框：在世界空间 Canvas（电视屏）里动态生成
    /// 标题 + 两个按钮，供手柄射线 / 手戳点选（走标准 UGUI onClick）。
    /// 挂在电视屏物体上并指定宿主 Canvas 即可。
    /// </summary>
    public sealed class TVChoiceBoard : MonoBehaviour
    {
        [Tooltip("电视的 World Space Canvas（含 GraphicRaycaster）。")]
        [SerializeField] private Canvas hostCanvas;

        [Tooltip("选项字体；留空用 TMP 默认字体。")]
        [SerializeField] private TMP_FontAsset font;

        [Tooltip("面板在 Canvas 内的尺寸与位置偏移。")]
        [SerializeField] private Vector2 size = new Vector2(700f, 360f);

        [Tooltip("按钮文案（默认 是/否，可被 Show 参数覆盖）。")]
        [SerializeField] private string optionA = "是";
        [SerializeField] private string optionB = "否";

        public bool HasChoice { get; private set; }
        public int ChosenIndex { get; private set; } = -1;
        public event Action<int> ChoiceMade;

        private GameObject panel;
        private TMP_Text title;

        private void Awake()
        {
            if (hostCanvas == null)
                hostCanvas = GetComponentInParent<Canvas>();
        }

        /// <summary>
        /// 显示问题与两个选项；点选后记录 ChosenIndex 并隐藏。
        /// optionA/B 传空则用 Inspector 默认值。
        /// </summary>
        public void Show(
            string question,
            string a = null,
            string b = null)
        {
            HasChoice = false;
            ChosenIndex = -1;

            if (hostCanvas == null)
            {
                Debug.LogError(
                    "[TUTORIAL] TVChoiceBoard: no host canvas.", this);
                return;
            }

            if (panel == null)
                Build();

            title.text = question;
            SetButtonText(0, string.IsNullOrEmpty(a) ? optionA : a);
            SetButtonText(1, string.IsNullOrEmpty(b) ? optionB : b);
            panel.SetActive(true);
        }

        public void Hide()
        {
            if (panel != null)
                panel.SetActive(false);
        }

        private void EnsureRaycaster()
        {
            if (hostCanvas == null)
                return;

            if (hostCanvas.GetComponent<GraphicRaycaster>() == null)
                hostCanvas.gameObject.AddComponent<GraphicRaycaster>();
        }

        private void Build()
        {
            EnsureRaycaster();

            panel = new GameObject("TutorialChoicePanel",
                typeof(Image));
            panel.transform.SetParent(hostCanvas.transform, false);

            var image = panel.GetComponent<Image>();
            image.color = new Color(0.04f, 0.05f, 0.07f, 0.92f);

            var rt = panel.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            rt.anchoredPosition = Vector2.zero;

            // 标题
            var titleGo = new GameObject("Title",
                typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(panel.transform, false);
            title = titleGo.GetComponent<TextMeshProUGUI>();
            title.font = ResolveFont();
            title.fontSize = 30f;
            title.enableAutoSizing = true;
            title.fontSizeMin = 16f;
            title.fontSizeMax = 32f;
            title.alignment = TextAlignmentOptions.Center;
            title.color = Color.white;

            var titleRt = title.GetComponent<RectTransform>();
            titleRt.anchorMin = new Vector2(0f, 0.55f);
            titleRt.anchorMax = new Vector2(1f, 1f);
            titleRt.offsetMin = new Vector2(30f, 10f);
            titleRt.offsetMax = new Vector2(-30f, -30f);

            // 两个按钮
            BuildButton(0, new Vector2(0.25f, 0.05f), new Vector2(0.46f, 0.45f));
            BuildButton(1, new Vector2(0.54f, 0.05f), new Vector2(0.75f, 0.45f));

            panel.SetActive(false);
        }

        private void BuildButton(
            int index,
            Vector2 anchorMin,
            Vector2 anchorMax)
        {
            var go = new GameObject("Option" + index,
                typeof(Image), typeof(Button));
            go.transform.SetParent(panel.transform, false);

            var image = go.GetComponent<Image>();
            image.color = new Color(0.16f, 0.32f, 0.28f, 0.95f);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var textGo = new GameObject("Label",
                typeof(TextMeshProUGUI));
            textGo.transform.SetParent(go.transform, false);

            var label = textGo.GetComponent<TextMeshProUGUI>();
            label.font = ResolveFont();
            label.fontSize = 26f;
            label.enableAutoSizing = true;
            label.fontSizeMin = 14f;
            label.fontSizeMax = 28f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;

            var labelRt = label.GetComponent<RectTransform>();
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = Vector2.zero;
            labelRt.offsetMax = Vector2.zero;

            var captured = index;
            go.GetComponent<Button>().onClick.AddListener(
                () => Choose(captured));
        }

        private void SetButtonText(int index, string text)
        {
            var button = panel.transform.Find("Option" + index);

            if (button != null)
            {
                var label = button.Find("Label")
                    ?.GetComponent<TMP_Text>();

                if (label != null)
                    label.text = text;
            }
        }

        private void Choose(int index)
        {
            HasChoice = true;
            ChosenIndex = index;
            Hide();
            Debug.Log("[TUTORIAL] choice made: " + index, this);
            ChoiceMade?.Invoke(index);
        }

        private TMP_FontAsset ResolveFont()
        {
            if (font != null)
                return font;

            if (TMP_Settings.defaultFontAsset != null)
                return TMP_Settings.defaultFontAsset;

            Debug.LogWarning(
                "[TUTORIAL] TVChoiceBoard: no TMP font assigned " +
                "and no default font; text may not render.", this);

            return null;
        }
    }
}
