using System.Collections;
using UnityEngine;

namespace Game.Tutorial
{
    /// <summary>
    /// 玩家用手/手柄实际敲门的计数器。
    /// 手部锚点进入半径算一次，必须离开后再进入才会累计，
    /// 达到 requiredKnocks 后 Reached = true。
    /// </summary>
    public sealed class KnockableTarget : MonoBehaviour
    {
        [Header("判定")]
        [SerializeField, Min(0.05f)] private float touchRadius = 0.2f;

        [SerializeField, Min(1)] private int requiredKnocks = 3;

        [Tooltip("两次敲门之间的最小间隔（秒）。")]
        [SerializeField, Min(0f)] private float cooldown = 0.35f;

        [Header("音效")]
        [SerializeField] private AudioClip knockClip;

        [SerializeField, Range(0f, 1f)] private float knockVolume = 0.5f;

        [Tooltip("敲门声播放位置；留空使用本物体位置。")]
        [SerializeField] private Transform knockPoint;

        [Header("视觉反馈")]
        [Tooltip("敲门时轻微抖动的物体，通常直接指向门。")]
        [SerializeField] private Transform knockVisual;

        [SerializeField, Min(0f)] private float shakeDistance = 0.012f;
        [SerializeField, Min(0.01f)] private float shakeDuration = 0.12f;

        public int Count { get; private set; }
        public int Required => requiredKnocks;
        public bool Reached => Count >= requiredKnocks;

        private OVRCameraRig rig;
        private bool leftInside;
        private bool rightInside;
        private float lastKnockTime = -10f;

        private Vector3 visualHome;
        private bool visualHomeCaptured;
        private Coroutine shakeRoutine;

        private void Awake()
        {
            rig = FindFirstObjectByType<OVRCameraRig>();
            CaptureVisualHome();
        }

        private void OnDisable()
        {
            if (shakeRoutine != null)
            {
                StopCoroutine(shakeRoutine);
                shakeRoutine = null;
            }

            if (knockVisual != null && visualHomeCaptured)
                knockVisual.localPosition = visualHome;
        }

        private void OnEnable()
        {
            // 启用的第一帧不把“已经放在门上的手”算成敲门，
            // 必须先离开判定区再靠近。
            leftInside = true;
            rightInside = true;
        }

        private void Update()
        {
            if (Reached)
                return;

            if (rig == null)
            {
                rig = FindFirstObjectByType<OVRCameraRig>();

                if (rig == null)
                    return;
            }

            bool left = IsNear(rig.leftHandAnchor);
            bool right = IsNear(rig.rightHandAnchor);

            bool entered = (left && !leftInside) || (right && !rightInside);

            leftInside = left;
            rightInside = right;

            if (entered && Time.time - lastKnockTime >= cooldown)
                Knock();
        }

        private bool IsNear(Transform hand)
        {
            if (hand == null)
                return false;

            Vector3 point = knockPoint != null
                ? knockPoint.position
                : transform.position;

            return (hand.position - point).sqrMagnitude <=
                   touchRadius * touchRadius;
        }

        private void Knock()
        {
            Count++;
            lastKnockTime = Time.time;

            if (knockClip != null)
            {
                Vector3 point = knockPoint != null
                    ? knockPoint.position
                    : transform.position;

                AudioSource.PlayClipAtPoint(
                    knockClip,
                    point,
                    knockVolume
                );
            }

            PlayShake();

            Debug.Log(
                $"[TUTORIAL] knock {Count}/{requiredKnocks}",
                this
            );
        }

        private void PlayShake()
        {
            if (knockVisual == null)
                return;

            CaptureVisualHome();

            if (shakeRoutine != null)
            {
                StopCoroutine(shakeRoutine);
                knockVisual.localPosition = visualHome;
            }

            shakeRoutine = StartCoroutine(ShakeRoutine());
        }

        private void CaptureVisualHome()
        {
            if (knockVisual == null || visualHomeCaptured)
                return;

            visualHome = knockVisual.localPosition;
            visualHomeCaptured = true;
        }

        private IEnumerator ShakeRoutine()
        {
            float elapsed = 0f;

            while (elapsed < shakeDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / shakeDuration);
                float wave = Mathf.Sin(t * Mathf.PI * 4f) * (1f - t);
                knockVisual.localPosition =
                    visualHome + Vector3.forward * (shakeDistance * wave);
                yield return null;
            }

            knockVisual.localPosition = visualHome;
            shakeRoutine = null;
        }

        public void ResetKnocks()
        {
            Count = 0;
            leftInside = false;
            rightInside = false;
            lastKnockTime = -10f;
        }
    }
}
