using System.Collections.Generic;
using UnityEngine;

namespace Game.Tutorial
{
    /// <summary>
    /// 压制场景材质的自发光。
    ///
    /// Leartes 这类室内资产大量使用 Emission 模拟烘焙光照，
    /// 因此关掉全部灯、把环境光清零后，墙和家具依然在自己发亮。
    /// 开局调用 SetDimmed(true) 才能得到真正的黑暗；
    /// 需要恢复原本观感时调用 SetDimmed(false)。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EmissiveDimmer : MonoBehaviour
    {
        [Tooltip("Awake 时是否立即压暗（漆黑开局）。")]
        [SerializeField] private bool dimOnStart = true;

        [Tooltip("额外排除的材质（如电视屏幕），不会被压暗。")]
        [SerializeField] private Material[] excluded;

        public bool IsDimmed { get; private set; }

        private readonly Dictionary<Material, Color> originals =
            new Dictionary<Material, Color>();

        private void Awake()
        {
            Collect();
            Apply(dimOnStart);
        }

        /// <summary>
        /// 取场景里的实例，没有就创建一个。
        /// 由 LightGroup 调用，避免依赖场景序列化。
        /// </summary>
        public static EmissiveDimmer EnsureExists()
        {
            EmissiveDimmer existing = FindFirstObjectByType<EmissiveDimmer>(
                FindObjectsInactive.Include
            );

            if (existing != null)
                return existing;

            var root = new GameObject("Emissive Dimmer (auto)");
            return root.AddComponent<EmissiveDimmer>();
        }

        /// <summary>
        /// 场景里没挂 EmissiveDimmer 时自动补一个。
        /// 这样不依赖场景序列化，只要脚本编译进来就一定生效。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            EnsureExists();
        }

        /// <summary>压暗 / 恢复全部自发光材质。</summary>
        public void SetDimmed(bool dim)
        {
            Apply(dim);
        }

        private void Apply(bool dim)
        {
            foreach (KeyValuePair<Material, Color> pair in originals)
            {
                if (pair.Key == null)
                    continue;

                pair.Key.SetColor(
                    "_EmissionColor",
                    dim ? Color.black : pair.Value
                );
            }

            IsDimmed = dim;
        }

        private void Collect()
        {
            Renderer[] renderers = FindObjectsByType<Renderer>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

            int count = 0;

            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] materials = renderers[i].sharedMaterials;

                for (int m = 0; m < materials.Length; m++)
                {
                    Material material = materials[m];

                    if (material == null ||
                        !material.HasProperty("_EmissionColor") ||
                        originals.ContainsKey(material) ||
                        IsExcluded(material))
                    {
                        continue;
                    }

                    originals[material] =
                        material.GetColor("_EmissionColor");

                    count++;
                }
            }

            Debug.Log(
                $"[LUNA DIMMER] collected {count} emissive materials",
                this
            );
        }

        private bool IsExcluded(Material material)
        {
            if (excluded == null)
                return false;

            for (int i = 0; i < excluded.Length; i++)
            {
                if (excluded[i] == material)
                    return true;
            }

            return false;
        }
    }
}
