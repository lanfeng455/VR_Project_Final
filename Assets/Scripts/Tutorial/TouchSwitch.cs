using System;
using UnityEngine;

namespace Game.Tutorial
{
    /// <summary>
    /// 触碰式灯开关：手柄进入判定范围就算扳动，触发一次 Flipped。
    ///
    /// 默认用「手部锚点到开关的距离」判定，因为 Unity 的
    /// Trigger 事件要求一方带 Rigidbody，而 Meta 的手部碰撞体
    /// 通常没有，OnTriggerEnter 根本不会触发。
    /// 取消 Use Distance 才会退回 Trigger 模式。
    /// </summary>
    public class TouchSwitch : MonoBehaviour
    {
        [Header("触发方式")]
        [Tooltip("用手部/手柄到开关的距离判定，不依赖 Trigger。")]
        [SerializeField] private bool useDistance = true;

        [Tooltip("手部锚点进入这个半径就算碰到（米）。")]
        [SerializeField, Min(0.05f)] private float touchRadius = 0.3f;

        [Header("联动")]
        [Tooltip("扳动时切这些灯组。")]
        [SerializeField] private LightGroup[] toggleLights;

        [Tooltip("扳动后灯组的目标状态。")]
        [SerializeField] private bool lightsOnAfterFlip = true;

        [Tooltip("扳动后关闭自身高亮。")]
        [SerializeField] private bool hideHighlightOnFlip = true;

        [Tooltip("扳动时播放一次的音效。")]
        [SerializeField] private AudioClip flipClip;

        public bool Flipped { get; private set; }

        /// <summary>
        /// 扳动后的表现是否播完。拉绳要等绳子回收完才允许推进下一步，
        /// 普通开关直接返回 true。
        /// </summary>
        public virtual bool ReadyForNext => true;

        public event Action FlippedEvent;

        private static readonly string[] HandMarkers =
        {
            "hand", "controller", "poke", "index", "tip"
        };

        private AudioSource audioSource;
        private OVRCameraRig rig;
        private bool armed;

        protected virtual void Awake()
        {
            audioSource = GetComponent<AudioSource>();
            rig = FindFirstObjectByType<OVRCameraRig>();
        }

        private void Update()
        {
            if (!useDistance || Flipped)
                return;

            if (rig == null)
            {
                rig = FindFirstObjectByType<OVRCameraRig>();

                if (rig == null)
                    return;
            }

            bool near = IsNear(rig.leftHandAnchor) ||
                        IsNear(rig.rightHandAnchor);

            // 手必须先离开判定范围才重新上膛。
            // 否则 ResetSwitch 之后手还停在原处，会在 readyTime 到点后
            // 自动再扳一次，表现为「没拉绳就进入下一步」。
            if (!near)
            {
                armed = true;
                return;
            }

            if (armed && CanFlip())
            {
                armed = false;
                Flip();
            }
        }

        /// <summary>额外条件（如拉绳出现后的短暂上膛时间）。</summary>
        protected virtual bool CanFlip()
        {
            return true;
        }

        private bool IsNear(Transform hand)
        {
            if (hand == null)
                return false;

            return (hand.position - transform.position).sqrMagnitude <=
                touchRadius * touchRadius;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!useDistance)
                TryFlip(other);
        }

        private void OnTriggerStay(Collider other)
        {
            if (!useDistance)
                TryFlip(other);
        }

        private void TryFlip(Collider other)
        {
            if (Flipped || other == null)
                return;

            string hitName = other.gameObject.name.ToLowerInvariant();

            for (int i = 0; i < HandMarkers.Length; i++)
            {
                if (hitName.Contains(HandMarkers[i]))
                {
                    Flip();
                    return;
                }
            }
        }

        protected virtual void Flip()
        {
            Flipped = true;

            if (toggleLights != null)
            {
                for (int i = 0; i < toggleLights.Length; i++)
                {
                    if (toggleLights[i] != null)
                        toggleLights[i].SetOn(lightsOnAfterFlip);
                }
            }

            if (hideHighlightOnFlip)
                OutlineHighlight.Set(gameObject, false, null);

            if (flipClip != null)
            {
                if (audioSource == null)
                {
                    AudioSource.PlayClipAtPoint(
                        flipClip,
                        transform.position
                    );
                }
                else
                {
                    audioSource.PlayOneShot(flipClip);
                }
            }

            string targets = toggleLights == null
                ? "0"
                : toggleLights.Length.ToString();

            Debug.Log(
                $"[TUTORIAL] switch flipped: light groups={targets}, " +
                $"on={lightsOnAfterFlip}",
                this
            );

            FlippedEvent?.Invoke();
        }

        /// <summary>重置为未扳动状态（重进教程 / 编辑器调试用）。</summary>
        public virtual void ResetSwitch()
        {
            Flipped = false;
            armed = false;
        }

        /// <summary>要求手先离开范围，才能再扳一次。</summary>
        protected void DisarmTouch()
        {
            armed = false;
        }
    }
}
