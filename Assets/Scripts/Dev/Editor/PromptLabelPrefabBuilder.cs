#if UNITY_EDITOR
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Dev.EditorTools
{
    /// <summary>
    /// 一键生成 Discussable 的默认 PromptLabel Prefab。
    /// 与 HintToast 同款 World Space Canvas 体系：
    ///   Canvas (World Space) → Image 深色底板 → TextMeshProUGUI 白字
    /// Editor 顶层菜单：Tools → Build Discussable PromptLabel Prefab
    /// </summary>
    public static class PromptLabelPrefabBuilder
    {
        private const string Folder = "Assets/Resources/Discussable";
        private const string PrefabName = "PromptLabel.prefab";
        private const string PrefabPath = Folder + "/" + PrefabName;

        [MenuItem("Tools/Build Discussable PromptLabel Prefab")]
        public static void Build()
        {
            if (!Directory.Exists(Folder))
                Directory.CreateDirectory(Folder);

            if (File.Exists(PrefabPath))
                File.Delete(PrefabPath);

            // -------- Root: Canvas (World Space) --------
            var root = new GameObject("PromptLabel");
            root.layer = 0;

            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 50;

            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;

            var raycaster = root.AddComponent<GraphicRaycaster>();
            raycaster.enabled = false;

            var group = root.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            group.alpha = 1f;

            // Canvas sizeDelta = UI 像素画布大小；localScale 0.001 把
            // UI 像素换算成世界空间米数（600px × 0.001 = 0.6m）。
            // 固定尺寸，不用 ContentSizeFitter——World Space Canvas 缩放 0.001
            // 时它的 PreferredSize 计算会错位，导致文字被压窄折行。
            var canvasRt = (RectTransform)root.transform;
            canvasRt.sizeDelta = new Vector2(600f, 100f);
            canvasRt.localScale = Vector3.one * 0.001f;

            // -------- Panel: Image 深色底板 --------
            var panel = new GameObject("Panel", typeof(Image));
            panel.transform.SetParent(root.transform, false);

            var panelImage = panel.GetComponent<Image>();
            panelImage.color = new Color(0.05f, 0.06f, 0.08f, 0.82f);

            var panelRt = panel.GetComponent<RectTransform>();
            panelRt.anchorMin = Vector2.zero;
            panelRt.anchorMax = Vector2.one;
            panelRt.offsetMin = Vector2.zero;
            panelRt.offsetMax = Vector2.zero;

            // -------- Label: TextMeshProUGUI --------
            var textGo = new GameObject("Text", typeof(TextMeshProUGUI));
            textGo.transform.SetParent(panel.transform, false);

            var label = textGo.GetComponent<TextMeshProUGUI>();
            label.text = "B";
            label.fontSize = 48f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;
            label.raycastTarget = false;

            var textRt = label.GetComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(28f, 14f);
            textRt.offsetMax = new Vector2(-28f, -14f);

            // -------- 存盘 --------
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            UnityEngine.Object.DestroyImmediate(root);

            if (prefab != null)
            {
                Debug.Log("[DISCUSS] built prefab → " + PrefabPath);
                Selection.activeObject = prefab;
            }
            else
            {
                Debug.LogError("[DISCUSS] prefab build failed.");
            }
        }
    }
}
#endif
