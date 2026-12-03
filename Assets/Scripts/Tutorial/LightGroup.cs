using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Tutorial
{
    /// <summary>
    /// 房间灯组：把一个房间的灯集中开关（支持渐变），
    /// 供教程序列器/触碰开关调用。
    /// Awake 时记录每盏灯的初始强度；startOn=false 时启动即全灭（漆黑开局）。
    /// </summary>
    public sealed class LightGroup : MonoBehaviour
    {
        [Tooltip("本房间的灯。")]
        [SerializeField] private Light[] lights;

        [Tooltip("随灯光一起显隐的物体（如窗外的自发光天板）。")]
        [SerializeField] private GameObject[] extraGlowObjects;

        [Tooltip("渐变秒数，0 = 立即。")]
        [SerializeField, Min(0f)] private float fadeSeconds = 0.6f;

        [Tooltip("开局是否点亮；漆黑开局设 false。")]
        [SerializeField] private bool startOn = true;

        [Header("环境光（可选）")]
        [Tooltip("这组灯亮起时同步调整场景环境光；灭灯时降到 0。\n" +
                 "环境光是全局的，只应有一个灯组勾选，否则会互相覆盖。")]
        [SerializeField] private bool controlAmbient;

        [Tooltip("亮灯时的环境光强度；<= 0 表示沿用场景初始值。")]
        [SerializeField, Min(0f)] private float ambientIntensityOn;

        public bool IsOn { get; private set; }

        private float[] intensities;
        private float ambientOn;

        // 多个灯组都勾了 controlAmbient 时，后 Awake 的会读到已被
        // 前一个组压成 0 的环境光。这里缓存最先读到的原始值。
        private static float cachedAmbient = -1f;
        private static SphericalHarmonicsL2 cachedProbe;
        private static float cachedReflection = -1f;
        private static AmbientMode cachedAmbientMode;
        private static Color cachedAmbientLight;
        private static bool hasCachedProbe;

        private static Material cachedSkybox;
        private static Camera[] cachedCameras;
        private static Color[] cachedCameraBackgrounds;
        private static bool hasCachedSkybox;

        private void Awake()
        {
            intensities = new float[lights != null ? lights.Length : 0];

            for (int i = 0; i < intensities.Length; i++)
            {
                if (lights[i] == null)
                {
                    intensities[i] = 1f;
                    continue;
                }

                // 灯组允许重叠（例如总控组也包含本房间的灯）。
                // 若这盏灯已被别的灯组在 Awake 中关掉，读到的就是 0，
                // 直接记录会导致之后开灯几乎全黑，所以按满强度兜底。
                float recorded = lights[i].intensity;
                intensities[i] = recorded > 0.001f ? recorded : 1f;
            }

            if (controlAmbient)
            {
                if (cachedAmbient < 0f)
                    cachedAmbient = RenderSettings.ambientIntensity;

                ambientOn = ambientIntensityOn > 0.001f
                    ? ambientIntensityOn
                    : Mathf.Max(cachedAmbient, 0f);
            }

            ApplyInstant(startOn);

            // 确保自发光材质被压暗（Leartes 场景靠 emission 模拟烘焙光，
            // 只关灯和环境光画面依然亮）。恢复交给 TutorialDirector 的
            // SetEmissive 动作，避免开灯时把别的房间也一起点亮。
            EmissiveDimmer.EnsureExists();

            Debug.Log(
                $"[LUNA LIGHT] {name}: lights={intensities.Length}, " +
                $"startOn={startOn}, ambient={RenderSettings.ambientIntensity}, " +
                $"controlAmbient={controlAmbient}",
                this
            );
        }

        public void SetOn(bool on)
        {
            IsOn = on;

            if (extraGlowObjects != null)
            {
                for (int i = 0; i < extraGlowObjects.Length; i++)
                {
                    if (extraGlowObjects[i] != null)
                        extraGlowObjects[i].SetActive(on);
                }
            }

            StopAllCoroutines();

            if (fadeSeconds <= 0.001f || !isActiveAndEnabled)
            {
                ApplyInstant(on);
                return;
            }

            StartCoroutine(FadeRoutine(on));
        }

        private IEnumerator FadeRoutine(bool on)
        {
            float t = 0f;

            var from = new float[intensities.Length];
            var to = new float[intensities.Length];

            for (int i = 0; i < intensities.Length; i++)
            {
                float current = lights[i] != null ? lights[i].intensity : 0f;
                from[i] = current;
                to[i] = on ? intensities[i] : 0f;
            }

            if (controlAmbient)
            {
                float ambientFrom = RenderSettings.ambientIntensity;
                float ambientTo = on ? ambientOn : 0f;

                while (t < 1f)
                {
                    t = Mathf.Clamp01(t + Time.deltaTime / fadeSeconds);
                    float easedAmbient = Mathf.SmoothStep(0f, 1f, t);

                    for (int i = 0; i < intensities.Length; i++)
                    {
                        if (lights[i] != null)
                            lights[i].intensity =
                                Mathf.Lerp(from[i], to[i], easedAmbient);
                    }

                    RenderSettings.ambientIntensity = Mathf.Lerp(
                        ambientFrom,
                        ambientTo,
                        easedAmbient
                    );

                    yield return null;
                }

                ApplyAmbient(on);
                yield break;
            }

            while (t < 1f)
            {
                t = Mathf.Clamp01(t + Time.deltaTime / fadeSeconds);
                float eased = Mathf.SmoothStep(0f, 1f, t);

                for (int i = 0; i < intensities.Length; i++)
                {
                    if (lights[i] != null)
                        lights[i].intensity =
                            Mathf.Lerp(from[i], to[i], eased);
                }

                yield return null;
            }

            ApplyAmbient(on);
        }

        private void ApplyInstant(bool on)
        {
            for (int i = 0; i < intensities.Length; i++)
            {
                if (lights[i] != null)
                    lights[i].intensity = on ? intensities[i] : 0f;
            }

            ApplyAmbient(on);

            IsOn = on;
        }

        /// <summary>
        /// URP 的环境光来自烘焙的球谐（ambientProbe），
        /// 只改 ambientIntensity 不会让 SH 重算，画面仍然是亮的。
        /// 这里直接替换 probe 并让 GI 刷新。
        /// </summary>
        private void ApplyAmbient(bool on)
        {
            if (!controlAmbient)
                return;

            if (!hasCachedProbe)
            {
                cachedProbe = RenderSettings.ambientProbe;
                cachedReflection = RenderSettings.reflectionIntensity;
                cachedAmbientMode = RenderSettings.ambientMode;
                cachedAmbientLight = RenderSettings.ambientLight;
                hasCachedProbe = true;
            }

            if (on)
            {
                RenderSettings.ambientMode = cachedAmbientMode;
                RenderSettings.ambientLight = cachedAmbientLight;
                RenderSettings.ambientProbe = cachedProbe;
            }
            else
            {
                // Flat + 纯黑是最可靠的方式：URP 对该模式的
                // 处理不需要依赖重算球谐。
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = Color.black;
                RenderSettings.ambientProbe = new SphericalHarmonicsL2();
            }

            RenderSettings.ambientIntensity = on ? ambientOn : 0f;
            RenderSettings.reflectionIntensity = on ? cachedReflection : 0f;

            ApplySkybox(on);

            DynamicGI.UpdateEnvironment();

            IsOn = on;

            Debug.Log(
                $"[LUNA LIGHT] {name} ambient dim={!on}, " +
                $"mode={RenderSettings.ambientMode}, " +
                $"light={RenderSettings.ambientLight}, " +
                $"reflection={RenderSettings.reflectionIntensity}",
                this
            );
        }

        /// <summary>
        /// 关灯时连天空盒一起关，否则窗外始终是一片亮的天空。
        /// 相机 Clear Flags 是 Skybox，skybox 置空后会回落到背景色，
        /// 所以背景色也要一起压黑。
        /// </summary>
        private void ApplySkybox(bool on)
        {
            if (!hasCachedSkybox)
            {
                cachedSkybox = RenderSettings.skybox;

                cachedCameras = FindObjectsByType<Camera>(
                    FindObjectsInactive.Include,
                    FindObjectsSortMode.None
                );

                cachedCameraBackgrounds = new Color[cachedCameras.Length];

                for (int i = 0; i < cachedCameras.Length; i++)
                    cachedCameraBackgrounds[i] = cachedCameras[i].backgroundColor;

                hasCachedSkybox = true;
            }

            RenderSettings.skybox = on ? cachedSkybox : null;

            for (int i = 0; i < cachedCameras.Length; i++)
            {
                Camera camera = cachedCameras[i];

                if (camera == null)
                    continue;

                camera.backgroundColor = on
                    ? cachedCameraBackgrounds[i]
                    : Color.black;
            }
        }
    }
}
