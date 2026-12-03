using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Tutorial
{
    /// <summary>
    /// 世界空间提示弹窗（如"使用摇杆移动"）：
    /// 首次调用时自动创建跟随主相机前方 1.4m 的 Canvas，
    /// 面朝玩家，到时淡出。无需在场景里预摆任何东西。
    /// </summary>
    public sealed class HintToast : MonoBehaviour
    {
        [Tooltip("提示字体；留空则用 TMP 默认字体。")]
        [SerializeField] private TMP_FontAsset font;

        [Tooltip("距玩家眼睛的距离（米）。")]
        [SerializeField, Min(0.3f)] private float distance = 1.4f;

        public static HintToast Instance { get; private set; }

        private TMP_Text label;
        private Canvas canvas;
        private CanvasGroup group;
        private Coroutine routine;
        private Material panelOverlayMaterial;
        private Material textOverlayMaterial;

        public static void Show(string text, float seconds = 6f)
        {
            var toast = FindFirstObjectByType<HintToast>();

            if (toast == null)
            {
                var host = new GameObject("HintToast (auto)");
                toast = host.AddComponent<HintToast>();
            }

            toast.ShowInternal(text, seconds <= 0.1f ? 6f : seconds);
        }

        public static void Hide()
        {
            if (Instance != null)
                Instance.HideInternal();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            Build();
        }

        private void Build()
        {
            canvas = gameObject.GetComponent<Canvas>();

            if (canvas == null)
                canvas = gameObject.AddComponent<Canvas>();

            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 50;

            var scaler = gameObject.GetComponent<CanvasScaler>();

            if (scaler == null)
                scaler = gameObject.AddComponent<CanvasScaler>();

            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;

            var raycaster = gameObject.GetComponent<GraphicRaycaster>();

            if (raycaster != null)
                raycaster.enabled = false;

            // 480x160 的世界空间面板。
            // WorldSpace 下 1 UI 单位 = 1 米，必须缩到 0.001
            // 才是 0.48m x 0.16m，否则会糊满整个视野。
            var rt = canvas.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(480f, 160f);
            rt.localScale = Vector3.one * 0.001f;

            group = gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;

            var panel = new GameObject("Panel", typeof(Image));
            panel.transform.SetParent(transform, false);
            var panelImage = panel.GetComponent<Image>();
            panelImage.color = new Color(0.05f, 0.06f, 0.08f, 0.82f);

            var panelRt = panel.GetComponent<RectTransform>();
            panelRt.anchorMin = Vector2.zero;
            panelRt.anchorMax = Vector2.one;
            panelRt.offsetMin = Vector2.zero;
            panelRt.offsetMax = Vector2.zero;

            var textGo = new GameObject("Text", typeof(TextMeshProUGUI));
            textGo.transform.SetParent(panel.transform, false);

            label = textGo.GetComponent<TextMeshProUGUI>();
            label.font = ResolveFont();
            label.fontSize = 42f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;

            var textRt = label.GetComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(24f, 16f);
            textRt.offsetMax = new Vector2(-24f, -16f);

            group.alpha = 0f;

            ApplyAlwaysOnTop(panelImage);
        }

        /// <summary>
        /// 提示条必须永远压在场景几何体前面。
        /// World Space Canvas 默认走 UI 材质（ZTest LEqual），贴墙时会被挡住；
        /// 这里换成 ZTest Always 的 UI/TMP 材质，并抬高 renderQueue。
        /// </summary>
        private void ApplyAlwaysOnTop(Image panelImage)
        {
            Shader uiShader = Resources.Load<Shader>(
                "Discussable/UIAlwaysOnTop");

            if (uiShader == null)
                uiShader = Shader.Find("Game/UIAlwaysOnTop");

            if (uiShader != null && panelImage != null)
            {
                Material source = panelImage.material;

                panelOverlayMaterial = new Material(uiShader)
                {
                    // 比文字低 1，保证同一 Canvas 里文字压在底板之上。
                    renderQueue = 3999
                };

                if (source != null)
                    panelOverlayMaterial.CopyPropertiesFromMaterial(source);

                panelImage.material = panelOverlayMaterial;
            }

            Shader tmpShader = ResolveTmpOverlayShader();

            if (tmpShader == null || label == null)
                return;

            Material tmpSource = label.fontSharedMaterial;

            if (tmpSource == null)
                return;

            textOverlayMaterial = new Material(tmpShader)
            {
                renderQueue = 4000
            };

            textOverlayMaterial.CopyPropertiesFromMaterial(tmpSource);
            textOverlayMaterial.shaderKeywords = tmpSource.shaderKeywords;
            label.fontMaterial = textOverlayMaterial;
        }

        private static Shader ResolveTmpOverlayShader()
        {
            Material holder = Resources.Load<Material>(
                "Discussable/TMPOverlay");

            if (holder != null && holder.shader != null)
                return holder.shader;

            return Shader.Find("TextMeshPro/Distance Field Overlay");
        }

        private void OnDestroy()
        {
            if (panelOverlayMaterial != null)
                Destroy(panelOverlayMaterial);

            if (textOverlayMaterial != null)
                Destroy(textOverlayMaterial);
        }

        /// <summary>
        /// 解析字体：优先用 Inspector 指定的，其次借用场景里已有
        /// 中文 TMP 字体（TMP 默认字体通常没有中文字形）。
        /// </summary>
        private TMP_FontAsset ResolveFont()
        {
            if (font != null)
                return font;

            TMP_Text sample = FindFirstObjectByType<TMP_Text>(
                FindObjectsInactive.Include
            );

            if (sample != null && sample.font != null)
                return sample.font;

            return TMP_Settings.defaultFontAsset;
        }

        private void LateUpdate()
        {
            if (canvas == null || group == null || group.alpha <= 0f)
                return;

            Camera cam = Camera.main;

            if (cam == null)
                return;

            Transform camTransform = cam.transform;
            transform.position =
                camTransform.position + camTransform.forward * distance;
            transform.rotation = Quaternion.LookRotation(
                transform.position - camTransform.position);
        }

        private void ShowInternal(string text, float seconds)
        {
            if (label != null)
                label.text = text;

            if (routine != null)
                StopCoroutine(routine);

            routine = StartCoroutine(ShowRoutine(seconds));
        }

        private IEnumerator ShowRoutine(float seconds)
        {
            float t = 0f;

            while (t < 1f)
            {
                t += Time.deltaTime / 0.25f;
                group.alpha = Mathf.Clamp01(t);
                yield return null;
            }

            yield return new WaitForSeconds(seconds);

            t = 0f;

            while (t < 1f)
            {
                t += Time.deltaTime / 0.4f;
                group.alpha = 1f - Mathf.Clamp01(t);
                yield return null;
            }

            routine = null;
        }

        private void HideInternal()
        {
            if (routine != null)
            {
                StopCoroutine(routine);
                routine = null;
            }

            if (group != null)
                group.alpha = 0f;
        }
    }
}
