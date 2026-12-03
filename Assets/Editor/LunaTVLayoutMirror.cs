using Game.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Game.EditorTools
{
    /// <summary>
    /// 把一块电视屏的 UI 排版一键复制到场景内其它电视屏（客厅 ↔ 卧室镜像）。
    ///
    /// 用法：
    /// 1. 在 Scene 视图里拖好其中一块屏（选中它或它的任意子物体作为来源）；
    /// 2. 菜单 Tools → VR Project → LUNA → Mirror TV Layout (Selected → Others)。
    ///
    /// 只复制排版相关字段（RectTransform、文字字号/对齐/间距、Image 颜色），
    /// 不复制根节点的世界位置与朝向，因此卧室镜像屏不会被摆到客厅。
    /// </summary>
    public static class LunaTVLayoutMirror
    {
        private const string MenuPath =
            "Tools/VR Project/LUNA/Mirror TV Layout (Selected → Others)";

        [MenuItem(MenuPath)]
        public static void Mirror()
        {
            TVScreenUI[] screens = Object.FindObjectsByType<TVScreenUI>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);

            if (screens.Length < 2)
            {
                EditorUtility.DisplayDialog(
                    "LUNA TV Layout",
                    "Need at least two TVScreenUI canvases in the scene.",
                    "OK");

                return;
            }

            TVScreenUI source = ResolveSource(screens);

            if (source == null)
            {
                EditorUtility.DisplayDialog(
                    "LUNA TV Layout",
                    "Could not determine the source TV canvas.",
                    "OK");

                return;
            }

            int copied = 0;

            for (int i = 0; i < screens.Length; i++)
            {
                TVScreenUI target = screens[i];

                if (target == null || target == source)
                    continue;

                CopyNode(source.transform, target.transform, true);
                copied++;
            }

            EditorSceneManager.MarkSceneDirty(source.gameObject.scene);
            EditorSceneManager.SaveScene(source.gameObject.scene);

            Debug.Log(
                "[LUNA] copied layout from '" + source.name + "' to " +
                copied + " other TV canvas(es).",
                source);
        }

        private static TVScreenUI ResolveSource(TVScreenUI[] screens)
        {
            GameObject selected = Selection.activeGameObject;

            if (selected != null)
            {
                TVScreenUI selectedScreen =
                    selected.GetComponentInParent<TVScreenUI>();

                if (selectedScreen != null)
                    return selectedScreen;
            }

            return screens.Length > 0 ? screens[0] : null;
        }

        /// <param name="isRoot">
        /// 根节点只同步 RectTransform 排版与缩放，不同步位置与朝向——
        /// 卧室镜像屏有自己的世界变换。
        /// </param>
        private static void CopyNode(
            Transform source,
            Transform target,
            bool isRoot = false)
        {
            if (source == null || target == null)
                return;

            var sourceRect = source as RectTransform;
            var targetRect = target as RectTransform;

            if (sourceRect != null && targetRect != null)
            {
                Undo.RecordObject(
                    targetRect,
                    "Mirror TV Layout");

                targetRect.anchorMin = sourceRect.anchorMin;
                targetRect.anchorMax = sourceRect.anchorMax;
                targetRect.pivot = sourceRect.pivot;
                targetRect.sizeDelta = sourceRect.sizeDelta;
                targetRect.anchoredPosition = sourceRect.anchoredPosition;
                targetRect.localScale = sourceRect.localScale;

                if (!isRoot)
                    targetRect.localRotation = sourceRect.localRotation;

                EditorUtility.SetDirty(targetRect);
            }

            CopyText(source, target);
            CopyImage(source, target);

            for (int i = 0; i < source.childCount; i++)
            {
                Transform child = source.GetChild(i);
                Transform match = target.Find(child.name);

                if (match == null)
                {
                    Debug.LogWarning(
                        "[LUNA] layout mirror: '" + target.name +
                        "' has no child '" + child.name + "'.");

                    continue;
                }

                CopyNode(child, match);
            }
        }

        private static void CopyText(Transform source, Transform target)
        {
            var from = source.GetComponent<TMP_Text>();
            var to = target.GetComponent<TMP_Text>();

            if (from == null || to == null)
                return;

            Undo.RecordObject(to, "Mirror TV Layout");

            to.fontSize = from.fontSize;
            to.enableAutoSizing = from.enableAutoSizing;
            to.fontSizeMin = from.fontSizeMin;
            to.fontSizeMax = from.fontSizeMax;
            to.alignment = from.alignment;
            to.characterSpacing = from.characterSpacing;
            to.wordSpacing = from.wordSpacing;
            to.lineSpacing = from.lineSpacing;
            to.margin = from.margin;
            to.color = from.color;
            to.fontStyle = from.fontStyle;

            EditorUtility.SetDirty(to);
        }

        private static void CopyImage(Transform source, Transform target)
        {
            var from = source.GetComponent<Image>();
            var to = target.GetComponent<Image>();

            if (from == null || to == null)
                return;

            Undo.RecordObject(to, "Mirror TV Layout");

            to.color = from.color;

            EditorUtility.SetDirty(to);
        }
    }
}
