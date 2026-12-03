using Game.Interaction;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.EditorTools
{
    /// <summary>
    /// 手动给主场景里能抓起、会掉落的道具补上落地音效。
    /// 纸张（DiaryPage）跳过，避免翻纸时也发出硬物落地声。
    ///
    /// 只通过菜单执行，不会在场景加载、脚本编译或编辑器启动时自动改场景。
    /// 已经有 ImpactSound 的物体会被跳过，可以放心反复执行。
    /// </summary>
    public static class ImpactSoundSetup
    {
        private const string ClipPath =
            "Assets/Audio/SE/dragon-studio-ding-402325.mp3";

        private const string MenuPath =
            "Tools/VR Project/Items/Add Impact Sounds To Scene Props";

        [MenuItem(MenuPath)]
        private static void ApplyToActiveScene()
        {
            Scene scene = SceneManager.GetActiveScene();

            if (!scene.IsValid() || !scene.isLoaded)
                return;

            Apply(scene);
        }

        private static void Apply(Scene scene)
        {
            AudioClip clip =
                AssetDatabase.LoadAssetAtPath<AudioClip>(ClipPath);

            if (clip == null)
            {
                Debug.LogWarning(
                    "[IMPACT] 找不到落地音效：" + ClipPath,
                    null
                );

                return;
            }

            Grabbable[] grabbables = Object.FindObjectsByType<Grabbable>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

            int added = 0;

            for (int i = 0; i < grabbables.Length; i++)
            {
                Grabbable grabbable = grabbables[i];

                if (grabbable == null ||
                    grabbable.gameObject.scene != scene)
                {
                    continue;
                }

                if (grabbable.GetComponent<Rigidbody>() == null)
                    continue;

                // 纸只做白板吸附，不播硬物落地声。
                if (grabbable.GetComponentInChildren<DiaryPage>(true) != null)
                    continue;

                if (grabbable.GetComponent<ImpactSound>() != null)
                    continue;

                ImpactSound sound = Undo.AddComponent<ImpactSound>(
                    grabbable.gameObject
                );

                Configure(sound, clip);
                added++;
            }

            Debug.Log(
                added > 0
                    ? "[IMPACT] 已给 " + scene.name + " 的 " + added +
                      " 个道具添加落地音效（保存场景后生效）。"
                    : "[IMPACT] " + scene.name +
                      " 里没有需要新增落地音效的道具。"
            );
        }

        private static void Configure(ImpactSound sound, AudioClip clip)
        {
            var serialized = new SerializedObject(sound);

            SerializedProperty clips =
                serialized.FindProperty("impactClips");

            clips.arraySize = 1;
            clips.GetArrayElementAtIndex(0).objectReferenceValue = clip;

            serialized.FindProperty("volume").floatValue = 0.4f;
            serialized.FindProperty("minImpactSpeed").floatValue = 0.55f;
            serialized.FindProperty("maxImpactSpeed").floatValue = 3f;
            serialized.FindProperty("cooldown").floatValue = 0.12f;
            serialized.FindProperty("ignoreWhileHeld").boolValue = true;
            serialized.FindProperty("pitchRange").vector2Value =
                new Vector2(0.92f, 1.08f);
            serialized.FindProperty("maxDistance").floatValue = 8f;

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
