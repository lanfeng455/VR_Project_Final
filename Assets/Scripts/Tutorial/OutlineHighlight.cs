using System.Collections.Generic;
using UnityEngine;

namespace Game.Tutorial
{
    /// <summary>
    /// 透视描边高亮：给目标（及其子级）的每个 MeshRenderer
    /// 生成一个复用网格的发光壳（Game/TutorialOutline 材质，
    /// ZTest Always，可穿墙看到）。幂等，可随时开关。
    /// </summary>
    public static class OutlineHighlight
    {
        private const string ShaderName = "Game/TutorialOutline";
        private const string ShellSuffix = " (OutlineShell)";

        private static Material sharedMaterial;

        private static readonly Dictionary<Renderer, GameObject> shells =
            new Dictionary<Renderer, GameObject>();

        private static Material Material
        {
            get
            {
                if (sharedMaterial == null)
                {
                    Shader shader = Shader.Find(ShaderName);

                    if (shader == null)
                    {
                        Debug.LogError(
                            "[TUTORIAL] Outline shader not found: " +
                            ShaderName);
                        return null;
                    }

                    sharedMaterial = new Material(shader);
                }

                return sharedMaterial;
            }
        }

        /// <summary>
        /// 开/关一个物体（含子级）的描边。
        /// customMaterial 传 null 时用默认材质。
        /// </summary>
        public static void Set(
            GameObject target,
            bool on,
            Material customMaterial)
        {
            if (target == null)
                return;

            if (on)
                Enable(target, customMaterial);
            else
                Disable(target);
        }

        private static void Enable(GameObject target, Material material)
        {
            Material mat = material != null ? material : Material;

            if (mat == null)
                return;

            foreach (Renderer renderer in target.GetComponentsInChildren<
                         MeshRenderer>(true))
            {
                if (renderer.gameObject.name.EndsWith(ShellSuffix))
                    continue;

                if (shells.ContainsKey(renderer))
                    continue;

                if (renderer.GetComponent<MeshFilter>() == null ||
                    renderer.GetComponent<MeshFilter>().sharedMesh == null)
                    continue;

                var shell = new GameObject(
                    renderer.gameObject.name + ShellSuffix);
                shell.transform.SetParent(
                    renderer.transform, false);
                shell.transform.localPosition = Vector3.zero;
                shell.transform.localRotation = Quaternion.identity;
                shell.transform.localScale = Vector3.one * 1.015f;

                shell.AddComponent<MeshFilter>().sharedMesh =
                    renderer.GetComponent<MeshFilter>().sharedMesh;

                var shellRenderer = shell.AddComponent<MeshRenderer>();
                shellRenderer.sharedMaterial = mat;
                shellRenderer.shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
                shellRenderer.receiveShadows = false;

                shells[renderer] = shell;
            }
        }

        private static void Disable(GameObject target)
        {
            if (target == null)
                return;

            List<Renderer> toRemove = null;

            foreach (var pair in shells)
            {
                if (pair.Key == null ||
                    pair.Key.transform == null ||
                    IsDescendantOrSelf(pair.Key.transform, target.transform))
                {
                    if (toRemove == null)
                        toRemove = new List<Renderer>();

                    toRemove.Add(pair.Key);
                }
            }

            if (toRemove == null)
                return;

            for (int i = 0; i < toRemove.Count; i++)
            {
                GameObject shell = shells[toRemove[i]];
                shells.Remove(toRemove[i]);

                if (shell != null)
                    Object.Destroy(shell);
            }
        }

        private static bool IsDescendantOrSelf(
            Transform child,
            Transform ancestor)
        {
            Transform current = child;

            while (current != null)
            {
                if (current == ancestor)
                    return true;

                current = current.parent;
            }

            return false;
        }
    }
}
