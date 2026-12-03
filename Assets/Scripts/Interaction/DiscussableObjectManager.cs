using System.Collections.Generic;
using Game.Tutorial;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Interaction
{
    /// <summary>
    /// 可讨论物体的全局状态：记录左右手当前 hover 的对象，
    /// 负责描边、悬浮 Prompt Label（带深色底板）以及 B / Y 按键播报。
    ///
    /// 作为**场景里独立常驻对象**存在（挂到 DevTools 或单独空物体上），
    /// ControllerRayInteractor 通过 Instance / FindFirstObjectByType 引用它。
    /// Label 使用 World Space Canvas 体系（与 HintToast 同款），
    /// 默认 Prefab 在 Resources/Discussable/PromptLabel。
    /// </summary>
    public sealed class DiscussableObjectManager : MonoBehaviour
    {
        private const string OutlineShaderName = "Game/TutorialOutline";
        private const string DefaultPrefabPath = "Discussable/PromptLabel";

        public static DiscussableObjectManager Instance { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;

            // Inspector 没手动拖 Prefab 时，自动从 Resources 加载默认的。
            if (labelPrefab == null)
            {
                labelPrefab = Resources.Load<GameObject>(DefaultPrefabPath);

                if (labelPrefab != null)
                {
                    Debug.Log(
                        "[DISCUSS] auto-loaded default label prefab: " +
                        DefaultPrefabPath, this);
                }
                else
                {
                    Debug.LogWarning(
                        "[DISCUSS] Resources/" + DefaultPrefabPath +
                        " not found — PromptLabel will not show. " +
                        "Build with Tools → Build Discussable PromptLabel Prefab.",
                        this);
                }
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            if (current != null)
                OutlineHighlight.Set(current.gameObject, false, null);

            if (outlineMaterial != null)
                Destroy(outlineMaterial);

            for (int i = 0; i < overlayMaterials.Count; i++)
            {
                if (overlayMaterials[i] != null)
                    Destroy(overlayMaterials[i]);
            }

            overlayMaterials.Clear();

            if (label != null)
                Destroy(label);
        }

        [Header("Label")]
        [Tooltip("手动拖一个带 World Space Canvas 的 Prefab 根节点过来。" +
                 "没拖时自动用 Resources/Discussable/PromptLabel。" +
                 "Prefab 内部结构：Canvas → Panel (Image 深色底板) → Text (TMP)。")]
        [SerializeField] private GameObject labelPrefab;

        [Tooltip("Label 悬浮在物体顶端之上的额外米数（位置参数）。")]
        [SerializeField, Range(-0.05f, 0.5f)] private float labelOffsetY = 0.08f;

        [Tooltip("Label 显示的文字；Prefab 里 Text 组件的默认值会被这个覆盖。")]
        [SerializeField] private string labelText = "B";

        private readonly DiscussableObject[] hovered =
            new DiscussableObject[2];

        private readonly Color[] hoverColors = new Color[2];

        private DiscussableObject current;
        private Renderer[] currentRenderers;
        private Material outlineMaterial;
        private TutorialDirector tutorialDirector;
        private bool tutorialLookupDone;

        /// <summary>
        /// 教程期间禁止一切 Discuss 高亮、标签和按键播报。
        /// 场景里没有 TutorialDirector（如 FinalProject）时视为已结束。
        /// </summary>
        public bool HighlightsAllowed
        {
            get
            {
                if (!tutorialLookupDone)
                {
                    tutorialDirector =
                        FindFirstObjectByType<TutorialDirector>();
                    tutorialLookupDone = true;
                }

                return tutorialDirector == null ||
                       tutorialDirector.Finished;
            }
        }

        // Label 用的“永远画在最上层”材质，退出时统一销毁，避免泄漏。
        private readonly List<Material> overlayMaterials =
            new List<Material>();

        // 运行时实例：整个 Label（Canvas 根节点） + 子组件引用
        private GameObject label;
        private TMP_Text labelTMP;
        private CanvasGroup labelGroup;

        public void SetHovered(
            int handIndex,
            DiscussableObject target,
            Color color)
        {
            if (handIndex < 0 || handIndex >= hovered.Length)
                return;

            if (!HighlightsAllowed)
                return;

            hovered[handIndex] = target;
            hoverColors[handIndex] = color;

            if (target != null)
                RefreshVisual();
        }

        public void ClearHovered(int handIndex)
        {
            if (handIndex < 0 || handIndex >= hovered.Length)
                return;

            hovered[handIndex] = null;
            RefreshVisual();
        }

        private void Update()
        {
            if (!HighlightsAllowed)
            {
                hovered[0] = null;
                hovered[1] = null;

                if (current != null)
                    SetCurrent(null);

                HideLabel();
                return;
            }

            RefreshVisual();
            HandleButtons();
        }

        private void HandleButtons()
        {
            if (hovered[0] != null &&
                hovered[0].CanInteract &&
                OVRInput.GetDown(
                    OVRInput.Button.Two,
                    OVRInput.Controller.RTouch))
            {
                hovered[0].PlayPrompt();
            }

            if (hovered[1] != null &&
                hovered[1].CanInteract &&
                OVRInput.GetDown(
                    OVRInput.Button.Four,
                    OVRInput.Controller.LTouch))
            {
                hovered[1].PlayPrompt();
            }
        }

        private void RefreshVisual()
        {
            DiscussableObject next = PickPrimary();

            if (next != current)
                SetCurrent(next);

            if (current == null)
            {
                HideLabel();
                return;
            }

            ShowLabel();
        }

        private DiscussableObject PickPrimary()
        {
            for (int i = 0; i < hovered.Length; i++)
            {
                if (hovered[i] != null && hovered[i].CanInteract)
                    return hovered[i];
            }

            return null;
        }

        private void SetCurrent(DiscussableObject next)
        {
            if (current != null)
                OutlineHighlight.Set(current.gameObject, false, null);

            current = next;

            if (current == null)
            {
                currentRenderers = null;
                return;
            }

            currentRenderers = current.GetComponentsInChildren<Renderer>(true);

            Material material = GetOutlineMaterial(ColorFor(current));

            if (material != null)
            {
                OutlineHighlight.Set(current.gameObject, true, material);
            }
        }

        private Color ColorFor(DiscussableObject target)
        {
            if (hovered[0] == target)
                return hoverColors[0];

            if (hovered[1] == target)
                return hoverColors[1];

            return Color.white;
        }

        private Material GetOutlineMaterial(Color color)
        {
            if (outlineMaterial == null)
            {
                Shader shader = Shader.Find(OutlineShaderName);

                if (shader == null)
                {
                    Debug.LogError(
                        "[DISCUSS] outline shader not found: " +
                        OutlineShaderName,
                        this);

                    return null;
                }

                outlineMaterial = new Material(shader);
            }

            outlineMaterial.SetColor("_Color", color);

            return outlineMaterial;
        }

        private void ShowLabel()
        {
            EnsureLabel();

            if (label == null)
                return;

            Bounds bounds = CalculateBounds();

            Camera camera = Camera.main;

            // 位置：物体顶端之上；朝向：始终面向相机。
            // 深度遮挡由材质层解决（ZTest Always），这里不再做射线推挤，
            // 避免标签在贴墙时来回跳动。
            Vector3 desired =
                bounds.center +
                Vector3.up * (bounds.extents.y + labelOffsetY);

            if (camera != null)
            {
                label.transform.rotation = Quaternion.LookRotation(
                    desired - camera.transform.position);
            }

            label.transform.position = desired;

            if (labelTMP != null)
            {
                labelTMP.text = labelText;
                labelTMP.color = ColorFor(current);
            }

            if (labelGroup != null)
                labelGroup.alpha = 1f;

            label.SetActive(true);
        }

        private Bounds CalculateBounds()
        {
            Vector3 origin = current.transform.position;
            Bounds bounds = new Bounds(origin, Vector3.one * 0.2f);

            if (currentRenderers == null)
                return bounds;

            bool has = false;

            for (int i = 0; i < currentRenderers.Length; i++)
            {
                Renderer renderer = currentRenderers[i];

                if (renderer == null)
                    continue;

                if (!(renderer is MeshRenderer) &&
                    !(renderer is SkinnedMeshRenderer))
                {
                    continue;
                }

                if (!has)
                {
                    bounds = renderer.bounds;
                    has = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            return bounds;
        }

        private void EnsureLabel()
        {
            if (label != null)
                return;

            if (labelPrefab == null)
                return;

            // 场景物体直接引用，Prefab 实例化。
            if (labelPrefab.scene.IsValid())
            {
                label = labelPrefab;
            }
            else
            {
                label = Instantiate(labelPrefab, transform);
            }

            label.layer = 0;

            // 缓存子组件引用，避免每帧 GetComponentInChildren。
            labelTMP = label.GetComponentInChildren<TMP_Text>(true);
            labelGroup = label.GetComponent<CanvasGroup>();

            if (labelGroup == null)
                labelGroup = label.AddComponent<CanvasGroup>();

            labelGroup.blocksRaycasts = false;
            labelGroup.interactable = false;

            // 与字幕同理：标签必须画在场景实体之上，否则贴墙时会被切掉。
            ApplyAlwaysOnTop(label);

            label.SetActive(false);
        }

        /// <summary>
        /// 把 Label 上所有 TMP 文字与 Image 底板换成 ZTest Always 材质，
        /// 使其像字幕一样始终覆盖在墙体和家具之上。
        ///
        /// 字幕走的是 OVROverlayCanvas + noDepthBufferTesting（头显合成层）；
        /// 对于这种跟随物体的小标签，直接用“关闭深度测试”的材质更轻，
        /// 而且 PC 的 Game 视图也能看到正确效果。
        /// </summary>
        private void ApplyAlwaysOnTop(GameObject root)
        {
            Shader tmpShader = ResolveTmpOverlayShader();

            if (tmpShader != null)
            {
                TMP_Text[] texts = root.GetComponentsInChildren<TMP_Text>(true);

                for (int i = 0; i < texts.Length; i++)
                {
                    TMP_Text text = texts[i];
                    Material source = text.fontSharedMaterial;

                    if (source == null)
                        continue;

                    var material = new Material(tmpShader);

                    material.CopyPropertiesFromMaterial(source);
                    material.shaderKeywords = source.shaderKeywords;
                    material.renderQueue = 4000;

                    text.fontMaterial = material;
                    overlayMaterials.Add(material);
                }
            }

            Shader uiShader = Resources.Load<Shader>(
                "Discussable/UIAlwaysOnTop");

            if (uiShader == null)
                uiShader = Shader.Find("Game/UIAlwaysOnTop");

            if (uiShader == null)
                return;

            Image[] images = root.GetComponentsInChildren<Image>(true);

            if (images.Length == 0)
                return;

            var uiMaterial = new Material(uiShader);
            uiMaterial.renderQueue = 4000;
            overlayMaterials.Add(uiMaterial);

            for (int i = 0; i < images.Length; i++)
                images[i].material = uiMaterial;
        }

        private static Shader ResolveTmpOverlayShader()
        {
            // Resources 里的占位材质保证该 shader 被打进包；
            // 找不到时再退回运行时查找。
            Material holder = Resources.Load<Material>("Discussable/TMPOverlay");

            if (holder != null && holder.shader != null)
                return holder.shader;

            return Shader.Find("TextMeshPro/Distance Field Overlay");
        }

        private void HideLabel()
        {
            if (label != null)
                label.SetActive(false);
        }
    }
}
