using System.Collections;
using UnityEngine;

namespace Game.Interaction
{
    /// <summary>
    /// 绕自身 Y 轴旋转的门。
    /// 挂在「门轴」空物体上，门板作为它的子物体，
    /// 这样旋转轴心自然落在门框一侧，而不是门板中心。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HingedDoor : MonoBehaviour
    {
        [Header("旋转")]
        [Tooltip("开门角度（度）。负值向另一侧开。")]
        [SerializeField] private float openAngle = 95f;

        [Tooltip("从关闭转到打开的时长（秒）。")]
        [SerializeField, Min(0.05f)] private float openSeconds = 0.9f;

        [Header("初始")]
        [Tooltip("勾选表示进入场景时门是开着的。")]
        [SerializeField] private bool startOpen;

        [Header("音效")]
        [SerializeField] private AudioClip openClip;
        [SerializeField] private AudioClip closeClip;
        [SerializeField, Range(0f, 1f)] private float volume = 1f;

        private Quaternion closedRotation;
        private Quaternion openRotation;
        private AudioSource audioSource;
        private Coroutine routine;

        public bool IsOpen { get; private set; }

        public bool IsMoving => routine != null;

        private void Awake()
        {
            closedRotation = transform.localRotation;
            openRotation =
                closedRotation * Quaternion.Euler(0f, openAngle, 0f);

            audioSource = GetComponent<AudioSource>();

            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 1f;
            }

            if (startOpen)
            {
                transform.localRotation = openRotation;
                IsOpen = true;
            }
        }

        /// <summary>打开门并播放开门声。</summary>
        public void Open()
        {
            RotateTo(true);
        }

        /// <summary>关上门并播放关门声。</summary>
        public void Close()
        {
            RotateTo(false);
        }

        public void Toggle()
        {
            RotateTo(!IsOpen);
        }

        private void RotateTo(bool open)
        {
            if (routine == null && IsOpen == open)
                return;

            if (routine != null)
                StopCoroutine(routine);

            routine = StartCoroutine(RotateRoutine(open));
        }

        private IEnumerator RotateRoutine(bool open)
        {
            IsOpen = open;

            AudioClip clip = open ? openClip : closeClip;

            if (clip != null)
                audioSource.PlayOneShot(clip, volume);

            Quaternion from = transform.localRotation;
            Quaternion to = open ? openRotation : closedRotation;

            float t = 0f;

            while (t < 1f)
            {
                t += Time.deltaTime / openSeconds;

                float eased = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));

                transform.localRotation = Quaternion.Slerp(from, to, eased);

                yield return null;
            }

            transform.localRotation = to;
            routine = null;
        }
    }
}
