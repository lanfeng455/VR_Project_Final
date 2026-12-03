using System.Collections.Generic;
using Game.Player;
using Unity.Cinemachine;
using UnityEngine;

namespace Game.Tutorial
{
    /// <summary>
    /// VR 下播放 Cinemachine 过场镜头的等效方案：
    /// 用一台独立的普通相机（挂 CinemachineBrain）渲染指定虚拟相机，
    /// 输出到 RenderTexture，再贴到玩家头显前的全屏面片上。
    ///
    /// 这样不会像 CinematicRig 那样禁用玩家相机，头显画面与追踪保持正常；
    /// 代价是过场镜头是 2D 画面，不是双眼立体。
    /// </summary>
    public sealed class VrCinematicScreen : MonoBehaviour
    {
        [Header("输出")]
        [SerializeField, Min(320)] private int renderWidth = 1920;
        [SerializeField, Min(240)] private int renderHeight = 1080;

        [Header("面片")]
        [Tooltip("面片离头显相机的观看距离（米）。越远越不像贴在镜头上。")]
        [SerializeField, Min(0.2f)] private float viewingDistance = 1.2f;

        [Tooltip("略大于 1 时画面比 VC 视野略大，可遮住边缘露出的世界。1 = 精确匹配。")]
        [SerializeField, Min(0.8f)] private float fovPadding = 1.04f;

        [Tooltip("高度补偿：按 VC 垂直 FOV 算出高度后再乘这个系数。")]
        [SerializeField, Min(0.5f)] private float heightScale = 1f;

        [Tooltip("宽度补偿：按 RenderTexture 宽高比算出宽度后再乘这个系数。")]
        [SerializeField, Min(0.5f)] private float widthScale = 1f;

        public static VrCinematicScreen Instance { get; private set; }

        private Camera playerCamera;
        private Camera captureCamera;
        private CinemachineBrain brain;
        private RenderTexture target;
        private GameObject screenQuad;
        private Material screenMaterial;

        private CinemachineCamera activeCamera;
        private bool showing;
        private bool hardCutActive;
        private bool cameraSwitchActive;
        private bool playerCameraWasEnabled;
        private Transform rigRoot;
        private Vector3 savedRigPosition;
        private Quaternion savedRigRotation;
        private readonly Dictionary<CinemachineCamera, int> savedPriority =
            new Dictionary<CinemachineCamera, int>();
        private readonly Dictionary<CinemachineCamera, bool> savedActive =
            new Dictionary<CinemachineCamera, bool>();

        public bool IsShowing => showing;

        private void Awake()
        {
            Instance = this;
        }

        /// <summary>
        /// 显示指定虚拟相机。
        /// Screen：渲染到 RT 再贴到玩家眼前；HardCut：直接把 XR rig 移到 VC。
        /// </summary>
        public void Show(
            CinemachineCamera vcam,
            CinematicPresenterMode mode = CinematicPresenterMode.Screen)
        {
            EnsureResources();

            if (playerCamera == null || screenQuad == null)
                return;

            if (vcam == null)
            {
                // 已经有机位在播时，空引用视为“保持当前机位”，
                // 避免第二个镜头忘记赋值时整段黑掉。
                if (hardCutActive)
                    return;

                if (activeCamera != null && captureCamera.enabled)
                    return;

                Debug.LogWarning(
                    "[TUTORIAL] VrCinematicScreen: VC 未指定，" +
                    "先显示黑场占位，等你在 Inspector 里指定机位。",
                    this);

                showing = true;
                screenQuad.SetActive(true);
                captureCamera.enabled = false;
                screenMaterial.mainTexture = Texture2D.blackTexture;
                UpdateScreenTransform();
                return;
            }

            showing = true;

            if (mode == CinematicPresenterMode.HardCut)
                ShowHardCut(vcam);
            else if (mode == CinematicPresenterMode.CameraSwitch)
                ShowCameraSwitch(vcam);
            else
                ShowScreen(vcam);
        }

        private void ShowScreen(CinemachineCamera vcam)
        {
            // 从其它模式切回贴屏时，先把玩家相机和 rig 恢复。
            RestoreCameraSwitchIfNeeded();
            RestoreHardCutIfNeeded();

            captureCamera.targetTexture = target;
            captureCamera.stereoTargetEye = StereoTargetEyeMask.None;
            screenQuad.SetActive(true);
            screenMaterial.mainTexture = target;
            ActivateCamera(vcam);
            captureCamera.enabled = true;
            UpdateScreenTransform();
        }

        /// <summary>
        /// 相机替换模式：把演出相机直接输出到头显，玩家相机不渲染。
        /// 演出相机没有追踪驱动，所以头动不会改变视角，画面锁定在 VC。
        /// </summary>
        private void ShowCameraSwitch(CinemachineCamera vcam)
        {
            RestoreHardCutIfNeeded();

            if (screenQuad != null)
                screenQuad.SetActive(false);

            ActivateCamera(vcam);

            if (playerCamera != null && !cameraSwitchActive)
            {
                playerCameraWasEnabled = playerCamera.enabled;
                playerCamera.enabled = false;
            }

            cameraSwitchActive = true;

            captureCamera.targetTexture = null;
            captureCamera.stereoTargetEye = StereoTargetEyeMask.Both;
            captureCamera.enabled = true;

            // 黑屏面片必须跟到演出相机，并使用它能渲染的 layer。
            if (VrScreenFade.Instance != null)
                VrScreenFade.Instance.SetTargetCamera(captureCamera, 0);
        }

        private void RestoreCameraSwitchIfNeeded()
        {
            if (!cameraSwitchActive)
                return;

            if (playerCamera != null)
                playerCamera.enabled = playerCameraWasEnabled;

            if (VrScreenFade.Instance != null)
                VrScreenFade.Instance.SetTargetCamera(playerCamera, 5);

            if (captureCamera != null)
            {
                captureCamera.enabled = false;
                captureCamera.targetTexture = target;
                captureCamera.stereoTargetEye = StereoTargetEyeMask.None;
            }

            cameraSwitchActive = false;
        }

        private void ShowHardCut(CinemachineCamera vcam)
        {
            RestoreCameraSwitchIfNeeded();

            screenQuad.SetActive(false);

            if (captureCamera != null)
            {
                captureCamera.enabled = false;
                captureCamera.targetTexture = target;
                captureCamera.stereoTargetEye = StereoTargetEyeMask.None;
            }

            ActivateCamera(vcam);

            if (!hardCutActive)
                CaptureRigPose();

            hardCutActive = true;
            PlaceRigAtVcam(vcam);
        }

        private void ActivateCamera(CinemachineCamera vcam)
        {
            if (activeCamera != vcam)
            {
                RestoreCamera(activeCamera);
                activeCamera = vcam;
                RememberCamera(vcam);
            }

            if (!vcam.gameObject.activeSelf)
                vcam.gameObject.SetActive(true);

            vcam.Priority.Value = 1000;
        }

        private void CaptureRigPose()
        {
            if (playerCamera == null)
                return;

            Transform head = playerCamera.transform;
            OVRCameraRig ovr = head.GetComponentInParent<OVRCameraRig>();

            rigRoot = ovr != null ? ovr.transform : null;

            if (rigRoot == null)
            {
                JoystickLocomotion locomotion =
                    head.GetComponentInParent<JoystickLocomotion>();

                if (locomotion != null)
                    rigRoot = locomotion.transform;
            }

            if (rigRoot == null)
                rigRoot = head;

            savedRigPosition = rigRoot.position;
            savedRigRotation = rigRoot.rotation;
        }

        private void PlaceRigAtVcam(CinemachineCamera vcam)
        {
            if (rigRoot == null || playerCamera == null || vcam == null)
                return;

            float eyeY = playerCamera.transform.position.y;

            // 先转 rig，让头部朝向与 VC 一致；再水平对齐头部位置。
            rigRoot.rotation = vcam.transform.rotation;
            Physics.SyncTransforms();

            Vector3 delta = vcam.transform.position -
                            playerCamera.transform.position;

            // 只做水平移动。
            delta.y = 0f;
            rigRoot.position += delta;
            Physics.SyncTransforms();

            // 旋转可能让头部高度发生微小变化，补偿回原眼高。
            float heightDelta =
                eyeY - playerCamera.transform.position.y;

            if (Mathf.Abs(heightDelta) > 0.0001f)
            {
                rigRoot.position += Vector3.up * heightDelta;
                Physics.SyncTransforms();
            }
        }

        private void RestoreHardCutIfNeeded()
        {
            if (!hardCutActive)
                return;

            if (rigRoot != null)
            {
                rigRoot.position = savedRigPosition;
                rigRoot.rotation = savedRigRotation;
                Physics.SyncTransforms();
            }

            hardCutActive = false;
            rigRoot = null;
        }

        /// <summary>收起过场画面，恢复玩家正常视角。</summary>
        public void Hide()
        {
            showing = false;

            if (screenQuad != null)
                screenQuad.SetActive(false);

            if (captureCamera != null)
                captureCamera.enabled = false;

            RestoreCameraSwitchIfNeeded();
            RestoreHardCutIfNeeded();
            RestoreCamera(activeCamera);
            activeCamera = null;

            savedPriority.Clear();
            savedActive.Clear();
        }

        private void RememberCamera(CinemachineCamera vcam)
        {
            if (vcam == null || savedPriority.ContainsKey(vcam))
                return;

            savedPriority[vcam] = vcam.Priority.Value;
            savedActive[vcam] = vcam.gameObject.activeSelf;
        }

        private void RestoreCamera(CinemachineCamera vcam)
        {
            if (vcam == null)
                return;

            if (savedPriority.TryGetValue(vcam, out int priority))
                vcam.Priority.Value = priority;

            if (savedActive.TryGetValue(vcam, out bool active))
                vcam.gameObject.SetActive(active);

            savedPriority.Remove(vcam);
            savedActive.Remove(vcam);
        }

        private void EnsureResources()
        {
            if (playerCamera == null || !playerCamera.isActiveAndEnabled)
                playerCamera = Camera.main;

            if (target == null)
            {
                target = new RenderTexture(
                    renderWidth,
                    renderHeight,
                    24,
                    RenderTextureFormat.ARGB32
                );
                target.Create();
            }

            if (captureCamera == null)
            {
                var go = new GameObject("VR Cinematic Capture Camera");
                go.transform.SetParent(transform, false);

                captureCamera = go.AddComponent<Camera>();
                captureCamera.enabled = false;
                captureCamera.clearFlags = CameraClearFlags.Skybox;
                captureCamera.cullingMask = ~(1 << 5);
                captureCamera.depth = -10;
                captureCamera.targetTexture = target;

                brain = go.AddComponent<CinemachineBrain>();
                brain.DefaultBlend = new CinemachineBlendDefinition(
                    CinemachineBlendDefinition.Styles.Cut,
                    0f
                );
            }

            if (screenQuad == null)
            {
                screenQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                screenQuad.name = "VR Cinematic Screen";
                screenQuad.layer = 5;

                Collider collider = screenQuad.GetComponent<Collider>();
                if (collider != null)
                    Destroy(collider);

                // 面片不旋转：Quad 的正面朝 +Z，玩家相机从 -Z 方向看它的背面。
                // 使用 AlwaysOnTop 材质：画面不会被墙/家具挡住，可以放到更远处，
                // 避免贴脸时的“纸糊在镜头上”观感。
                Shader screenShader = Resources.Load<Shader>(
                    "Discussable/UIAlwaysOnTop");

                if (screenShader == null)
                    screenShader = Shader.Find("Game/UIAlwaysOnTop");

                if (screenShader == null)
                    screenShader = Shader.Find("Sprites/Default") ??
                                   Shader.Find("Unlit/Transparent");

                screenMaterial = new Material(screenShader);
                screenMaterial.mainTexture = target;
                screenMaterial.color = Color.white;
                screenMaterial.renderQueue = 3000;

                var renderer = screenQuad.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = screenMaterial;
                renderer.shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;

                screenQuad.SetActive(false);
            }

            if (playerCamera != null &&
                screenQuad.transform.parent != playerCamera.transform)
            {
                screenQuad.transform.SetParent(
                    playerCamera.transform,
                    false
                );
            }
        }

        private void LateUpdate()
        {
            if (IsShowing &&
                screenQuad != null &&
                screenQuad.activeSelf &&
                playerCamera != null)
            {
                UpdateScreenTransform();
            }
        }

        private void UpdateScreenTransform()
        {
            if (playerCamera == null || screenQuad == null)
                return;

            // 关键：尺寸按 VC 自己的垂直 FOV 算，而不是玩家相机 FOV。
            // 这样画面在头显里张开的角度与 Cinemachine 预览一致。
            float fov = 60f;
            bool orthographic = false;

            if (activeCamera != null)
            {
                fov = activeCamera.Lens.FieldOfView;
                orthographic = activeCamera.Lens.Orthographic;
            }

            if (!orthographic && fov < 1f)
            {
                fov = captureCamera != null &&
                      captureCamera.fieldOfView > 1f
                    ? captureCamera.fieldOfView
                    : 60f;
            }

            float distance = Mathf.Max(
                viewingDistance,
                playerCamera.nearClipPlane + 0.1f
            );

            float aspect = target != null && target.height > 0
                ? (float)target.width / target.height
                : 16f / 9f;

            float height;

            if (orthographic &&
                activeCamera != null &&
                activeCamera.Lens.OrthographicSize > 0f)
            {
                height = activeCamera.Lens.OrthographicSize * 2f;
            }
            else
            {
                height = 2f * Mathf.Tan(
                    fov * 0.5f * Mathf.Deg2Rad
                ) * distance;
            }

            height *= fovPadding * heightScale;

            float width = height * aspect * widthScale;

            screenQuad.transform.localPosition =
                new Vector3(0f, 0f, distance);
            // 负 Z 缩放只翻转三角形绕序，让面片从玩家一侧可见；
            // X/Y 不变，所以画面不会镜像。
            screenQuad.transform.localScale =
                new Vector3(width, height, -1f);
        }

        private void OnDisable()
        {
            RestoreCameraSwitchIfNeeded();
            RestoreHardCutIfNeeded();
        }

        private void OnDestroy()
        {
            RestoreCameraSwitchIfNeeded();
            RestoreHardCutIfNeeded();

            if (Instance == this)
                Instance = null;

            if (screenQuad != null)
                Destroy(screenQuad);

            if (screenMaterial != null)
                Destroy(screenMaterial);

            if (target != null)
            {
                target.Release();
                Destroy(target);
            }

            if (captureCamera != null)
                Destroy(captureCamera.gameObject);
        }
    }
}
