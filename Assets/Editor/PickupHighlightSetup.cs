using Game.Interaction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.EditorTools
{
    /// <summary>
    /// 一次性给多个关键道具挂上 PickupHighlight。
    /// 在 Hierarchy 里多选道具（根节点或任意子节点都行），
    /// 菜单 Tools → VR Project → Items → Add Pickup Highlight to Selected。
    /// </summary>
    public static class PickupHighlightSetup
    {
        private const string MenuPath =
            "Tools/VR Project/Items/Add Pickup Highlight to Selected";

        [MenuItem(MenuPath)]
        public static void AddToSelection()
        {
            GameObject[] selected = Selection.gameObjects;

            if (selected == null || selected.Length == 0)
            {
                EditorUtility.DisplayDialog(
                    "Pickup Highlight",
                    "Select the item roots in the Hierarchy first.",
                    "OK");

                return;
            }

            int added = 0;
            int skipped = 0;

            for (int i = 0; i < selected.Length; i++)
            {
                GameObject go = selected[i];

                if (go == null || !go.scene.IsValid())
                {
                    skipped++;
                    continue;
                }

                Grabbable grabbable = ResolveGrabbable(go);

                if (grabbable == null)
                {
                    Debug.LogWarning(
                        "[ITEM] " + go.name +
                        " has no Grabbable, skipped.",
                        go);

                    skipped++;
                    continue;
                }

                if (grabbable.GetComponent<PickupHighlight>() != null)
                {
                    skipped++;
                    continue;
                }

                Undo.AddComponent<PickupHighlight>(grabbable.gameObject);
                EditorSceneManager.MarkSceneDirty(go.scene);
                added++;
            }

            Debug.Log(
                "[ITEM] PickupHighlight added to " + added +
                " item(s), skipped " + skipped + ".");

            Selection.objects = selected;
        }

        private static Grabbable ResolveGrabbable(GameObject go)
        {
            Grabbable grabbable = go.GetComponent<Grabbable>();

            if (grabbable == null)
                grabbable = go.GetComponentInParent<Grabbable>();

            if (grabbable == null)
                grabbable = go.GetComponentInChildren<Grabbable>(true);

            return grabbable;
        }
    }
}
