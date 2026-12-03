using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.EditorTools
{
    /// <summary>
    /// 可拾取道具的静态标记清理。
    ///
    /// 环境美术 prefab 的 GameObject 通常全部勾了 Static（含 Batching Static）。
    /// 这类对象一旦加了 Rigidbody，物理会动，但网格在打包时已被合并进静态批次，
    /// 视觉上表现为“焊死在地上”。把选中对象及其所有子物体改成非静态即可。
    /// </summary>
    public static class ItemPhysicsTools
    {
        private const string MenuPath =
            "Tools/VR Project/Items/Make Selected Non-Static (Recursive)";

        [MenuItem(MenuPath)]
        public static void MakeSelectionNonStatic()
        {
            GameObject[] selected = Selection.gameObjects;

            if (selected == null || selected.Length == 0)
            {
                EditorUtility.DisplayDialog(
                    "Item Physics",
                    "Select the item root(s) in the Hierarchy first.",
                    "OK");

                return;
            }

            int cleared = 0;

            for (int i = 0; i < selected.Length; i++)
            {
                GameObject root = selected[i];

                if (root == null || !root.scene.IsValid())
                    continue;

                Transform[] all =
                    root.GetComponentsInChildren<Transform>(true);

                for (int j = 0; j < all.Length; j++)
                {
                    GameObject go = all[j].gameObject;

                    if (!go.isStatic)
                        continue;

                    Undo.RecordObject(go, "Clear Static Flags");
                    GameObjectUtility.SetStaticEditorFlags(
                        go,
                        (StaticEditorFlags)0);

                    PrefabUtility.RecordPrefabInstancePropertyModifications(go);
                    cleared++;
                }

                EditorSceneManager.MarkSceneDirty(root.scene);
            }

            Debug.Log(
                "[ITEM] cleared static flags on " + cleared +
                " GameObject(s). Save the scene afterwards.");
        }
    }
}
