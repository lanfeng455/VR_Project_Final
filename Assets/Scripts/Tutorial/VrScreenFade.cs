using System.Collections;
using UnityEngine;

namespace Game.Tutorial
{
    /// <summary>
    /// VR 安全黑屏：一块贴在头显相机前的黑色面片，用透明度做淡入淡出。
    /// FadeOut = 变黑，FadeIn = 变亮。
    /// </summary>
    public sealed class VrScreenFade : MonoBehaviour
    {
        [SerializeField, Min(0.05f)] private float screenDistance = 0.12f;
        [SerializeField, Min(1f)] private float fovPadding = 1.05f;

        public bool IsBlack => alpha >= 0.999f;

        public static VrScreenFade Instance { get; private set; }

        private Camera playerCamera;
        private Camera targetCamera;
        private int targetLayer = 5;
        private GameObject quad;
        private Material material;
        private Coroutine routine;
        private float alpha;

        private void Awake()
        {
            Instance = this;
            EnsureResources();
            SetAlpha(0f);
        }

        /// <summary>
        /// 切换黑屏面片跟随的相机。
        /// CameraSwitch 模式会把玩家相机换成演出相机，面片必须跟过去，
        /// 并且用演出相机能看到的 layer。
        /// </summary>
        public void SetTargetCamera(Camera camera, int layer)
        {
            targetCamera = camera;
            targetLayer = layer;

            if (quad != null)
            {
                quad.layer = layer;

                if (targetCamera != null)
                {
                    quad.transform.SetParent(
                        targetCamera.transform,
                        false
                    );
                }
            }
        }

        /// <summary>淡出到全黑。</summary>
        public void FadeOut(float duration)
        {
            StartFade(1f, duration);
        }

        /// <summary>从黑屏淡入。</summary>
        public void FadeIn(float duration)
        {
            StartFade(0f, duration);
        }

        public void SetBlack(bool black)
        {
            StopFade();
            SetAlpha(black ? 1f : 0f);
        }

        private void StartFade(float targetAlpha, float duration)
        {
            EnsureResources();
            StopFade();

            if (duration <= 0f)
            {
                SetAlpha(targetAlpha);
                return;
            }

            routine = StartCoroutine(FadeRoutine(targetAlpha, duration));
        }

        private IEnumerator FadeRoutine(float targetAlpha, float duration)
        {
            float startAlpha = alpha;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                SetAlpha(Mathf.Lerp(startAlpha, targetAlpha, t));
                yield return null;
            }

            SetAlpha(targetAlpha);
            routine = null;
        }

        private void StopFade()
        {
            if (routine != null)
            {
                StopCoroutine(routine);
                routine = null;
            }
        }

        private void EnsureResources()
        {
            if (playerCamera == null || !playerCamera.isActiveAndEnabled)
                playerCamera = Camera.main;

            Camera target = targetCamera != null
                ? targetCamera
                : playerCamera;

            if (quad == null)
            {
                quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "VR Screen Fade";
                quad.layer = targetLayer;

                Collider collider = quad.GetComponent<Collider>();
                if (collider != null)
                    Destroy(collider);

                // 与过场面片一致：不旋转 Quad，依赖 Sprites/Default 的双面渲染。
                material = new Material(
                    Shader.Find("Sprites/Default") ??
                    Shader.Find("Unlit/Transparent")
                );
                material.mainTexture = Texture2D.whiteTexture;
                material.color = new Color(0f, 0f, 0f, 0f);
                material.renderQueue = 4100;

                var renderer = quad.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            if (target != null &&
                quad.transform.parent != target.transform)
            {
                quad.transform.SetParent(target.transform, false);
            }
        }

        private void SetAlpha(float value)
        {
            alpha = Mathf.Clamp01(value);

            if (material == null)
                EnsureResources();

            if (material != null)
                material.color = new Color(0f, 0f, 0f, alpha);

            if (quad != null)
                quad.SetActive(alpha > 0.001f);
        }

        private void LateUpdate()
        {
            Camera target = targetCamera != null
                ? targetCamera
                : playerCamera;

            if (quad == null || !quad.activeSelf || target == null)
                return;

            float fov = target.fieldOfView > 1f
                ? target.fieldOfView
                : 90f;

            float distance = Mathf.Max(
                screenDistance,
                target.nearClipPlane + 0.02f
            );

            float height =
                2f * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) *
                distance * fovPadding;
            float aspect = Mathf.Max(target.aspect, 16f / 9f);
            float width = height * aspect;

            quad.transform.localPosition =
                new Vector3(0f, 0f, distance);
            // 与过场面片一致：负 Z 缩放翻转绕序，不改变 X/Y 方向。
            quad.transform.localScale =
                new Vector3(width, height, -1f);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            if (quad != null)
                Destroy(quad);

            if (material != null)
                Destroy(material);
        }
    }
}
