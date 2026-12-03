using System.Collections;
using UnityEngine;

namespace Game.Tutorial
{
    /// <summary>
    /// 拉绳开关：绳子和手柄都由场景/预制体提前摆好，
    /// 代码只负责交互判定、拉下位移、音效和显隐，不生成任何物体。
    /// </summary>
    public sealed class PullCordSwitch : TouchSwitch
    {
        [Header("场景引用")]
        [Tooltip("拉下时整体下移的视觉根（绳 + 手柄）。")]
        [SerializeField] private Transform visualRoot;

        [Tooltip("手柄。visualRoot 为空时退化为只移动手柄。")]
        [SerializeField] private Transform handle;

        [Header("拉下反馈")]
        [SerializeField] private Vector3 pulledLocalOffset =
            new Vector3(0f, -0.16f, 0f);

        [SerializeField, Min(0.01f)] private float pullDuration = 0.16f;

        [Header("出场")]
        [Tooltip("出场时从上方多高的位置落下来（米）。")]
        [SerializeField, Min(0f)] private float appearDropHeight = 0.35f;

        [SerializeField, Min(0.01f)] private float appearDuration = 0.35f;

        [Tooltip("出场下落音效，由你指定音频文件。")]
        [SerializeField] private AudioClip appearClip;

        [SerializeField, Range(0f, 1f)] private float appearVolume = 0.7f;

        [Header("回收")]
        [Tooltip("拉完之后向上回收的高度（米）。")]
        [SerializeField, Min(0f)] private float retractHeight = 1.6f;

        [SerializeField, Min(0.01f)] private float retractDuration = 0.4f;

        private Vector3 visualHome;
        private Vector3 handleHome;
        private Coroutine pullRoutine;
        private Coroutine appearRoutine;
        private Coroutine retractRoutine;
        private float readyTime;
        private bool homesCaptured;
        private bool retracted;

        /// <summary>拉绳回收完成，才允许 TutorialDirector 推进下一步。</summary>
        public override bool ReadyForNext => retracted;

        private Transform VisualTarget =>
            visualRoot != null ? visualRoot : handle;

        protected override void Awake()
        {
            base.Awake();
            CaptureHomes();

            if (VisualTarget == null)
            {
                Debug.LogWarning(
                    "[TUTORIAL] PullCordSwitch: visualRoot 和 handle 都没指定，" +
                    "出场下落动画和出现音效都不会播放。请在 Inspector 里把 " +
                    "Visual 和 Handle 拖到对应字段。",
                    this
                );
            }
        }

        private void CaptureHomes()
        {
            if (visualRoot != null)
                visualHome = visualRoot.localPosition;

            if (handle != null)
                handleHome = handle.localPosition;

            homesCaptured = true;
        }

        private void OnEnable()
        {
            readyTime = Time.time + 0.6f;
            retracted = false;
            DisarmTouch();

            if (!homesCaptured)
                CaptureHomes();

            if (appearRoutine != null)
                StopCoroutine(appearRoutine);

            appearRoutine = StartCoroutine(AppearRoutine());
        }

        private void OnDisable()
        {
            if (appearRoutine != null)
            {
                StopCoroutine(appearRoutine);
                appearRoutine = null;
            }

            if (pullRoutine != null)
            {
                StopCoroutine(pullRoutine);
                pullRoutine = null;
            }

            if (retractRoutine != null)
            {
                StopCoroutine(retractRoutine);
                retractRoutine = null;
            }

            retracted = false;
            OutlineHighlight.Set(gameObject, false, null);

            if (homesCaptured)
                RestoreHomes();
        }

        protected override bool CanFlip()
        {
            return Time.time >= readyTime;
        }

        protected override void Flip()
        {
            // base.Flip() 会按 hideHighlightOnFlip 收掉描边提示。
            base.Flip();

            if (appearRoutine != null)
            {
                StopCoroutine(appearRoutine);
                appearRoutine = null;
            }

            if (homesCaptured)
            {
                Transform target = VisualTarget;

                if (target != null)
                    target.localPosition = visualRoot != null
                        ? visualHome
                        : handleHome;
            }

            if (pullRoutine != null)
                StopCoroutine(pullRoutine);

            if (retractRoutine != null)
            {
                StopCoroutine(retractRoutine);
                retractRoutine = null;
            }

            retracted = false;
            pullRoutine = StartCoroutine(PullRoutine());
        }

        public override void ResetSwitch()
        {
            base.ResetSwitch();

            if (pullRoutine != null)
            {
                StopCoroutine(pullRoutine);
                pullRoutine = null;
            }

            if (retractRoutine != null)
            {
                StopCoroutine(retractRoutine);
                retractRoutine = null;
            }

            if (appearRoutine != null)
            {
                StopCoroutine(appearRoutine);
                appearRoutine = null;
            }

            retracted = false;

            if (!homesCaptured)
            {
                readyTime = Time.time + 0.6f;
                return;
            }

            RestoreHomes();

            // 复位后先把绳子停在玩家看不到的高处；
            // 等本 Step 的内容播完，由 TutorialDirector 调 DropIn() 放下。
            ParkAbove();
            OutlineHighlight.Set(gameObject, false, null);

            readyTime = Time.time + 0.6f;
        }

        /// <summary>
        /// 把绳子从上方放下来，作为「现在可以拉」的提示。
        /// 由 TutorialDirector 在本 Step 内容（台词）结束后调用。
        /// </summary>
        public void DropIn()
        {
            if (!isActiveAndEnabled || !homesCaptured)
                return;

            if (appearRoutine != null)
                return;

            retracted = false;
            readyTime = Time.time + 0.6f;
            DisarmTouch();
            appearRoutine = StartCoroutine(AppearRoutine());
        }

        /// <summary>把视觉根停到落下动画的起点（玩家看不到）。</summary>
        private void ParkAbove()
        {
            Transform target = VisualTarget;

            if (target == null || !homesCaptured)
                return;

            Vector3 home = visualRoot != null
                ? visualHome
                : handleHome;

            target.localPosition = home + Vector3.up * appearDropHeight;
        }

        private void RestoreHomes()
        {
            if (visualRoot != null)
                visualRoot.localPosition = visualHome;

            if (handle != null)
                handle.localPosition = handleHome;
        }

        private IEnumerator AppearRoutine()
        {
            Transform target = VisualTarget;

            if (target == null || !homesCaptured)
                yield break;

            Vector3 home = visualRoot != null
                ? visualHome
                : handleHome;

            Vector3 from = home + Vector3.up * appearDropHeight;

            target.localPosition = from;

            // 场景整体很暗，落下时给一圈透视描边，
            // 让玩家第一眼就能看到「可以拉了」。
            OutlineHighlight.Set(gameObject, true, null);

            if (appearClip != null)
            {
                AudioSource.PlayClipAtPoint(
                    appearClip,
                    transform.position,
                    appearVolume
                );
            }

            float elapsed = 0f;

            while (elapsed < appearDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / appearDuration);
                target.localPosition = Vector3.Lerp(
                    from,
                    home,
                    Mathf.SmoothStep(0f, 1f, t)
                );
                yield return null;
            }

            target.localPosition = home;
            appearRoutine = null;
        }

        private IEnumerator PullRoutine()
        {
            Transform target = visualRoot != null
                ? visualRoot
                : handle;

            if (target == null)
            {
                // 没有可动的视觉根时不阻塞流程。
                retracted = true;
                yield break;
            }

            Vector3 from = target.localPosition;
            Vector3 to = from + pulledLocalOffset;
            float elapsed = 0f;

            while (elapsed < pullDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / pullDuration);
                target.localPosition = Vector3.Lerp(from, to, t);
                yield return null;
            }

            target.localPosition = to;
            pullRoutine = null;

            retractRoutine = StartCoroutine(RetractRoutine());
        }

        /// <summary>拉完之后绳子向上回收，收完才允许进入下一步。</summary>
        private IEnumerator RetractRoutine()
        {
            Transform target = visualRoot != null
                ? visualRoot
                : handle;

            if (target == null)
            {
                retracted = true;
                retractRoutine = null;
                yield break;
            }

            Vector3 from = target.localPosition;
            Vector3 to = from + Vector3.up * retractHeight;
            float elapsed = 0f;

            while (elapsed < retractDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / retractDuration);
                target.localPosition = Vector3.Lerp(
                    from,
                    to,
                    Mathf.SmoothStep(0f, 1f, t)
                );
                yield return null;
            }

            target.localPosition = to;
            retractRoutine = null;
            retracted = true;
        }
    }
}
