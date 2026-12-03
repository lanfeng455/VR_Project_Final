using Game.Tutorial;
using UnityEngine;
#if !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

namespace Game.Story
{
    /// <summary>
    /// 故事复盘入口。外部交互（选项、挂绳、调试按钮）调用 PlayRecap，
    /// 激活挂有 TutorialDirector 的复盘序列根对象。
    /// 开发快捷键：F8 直接复盘，F9 直接跳到职员表。
    /// </summary>
    public sealed class StoryRecapLauncher : MonoBehaviour
    {
        [Tooltip("挂有 TutorialDirector 的复盘序列根对象，默认未激活。")]
        [SerializeField] private GameObject recapDirector;

        [Tooltip("复用的挂绳开关根节点；开场会把它搬到复盘舞台。")]
        [SerializeField] private Transform recapRope;

        [Tooltip("挂绳在复盘舞台上的落点。")]
        [SerializeField] private Transform recapRopeAnchor;

        [Header("开发快捷键")]
        [Tooltip("F8 = 直接播放复盘，F9 = 直接跳到职员表。")]
        [SerializeField] private bool enableDevHotkeys = true;

        public GameObject RecapDirector => recapDirector;

        public void PlayRecap()
        {
            if (recapDirector == null)
            {
                Debug.LogWarning(
                    "[RECAP] StoryRecapLauncher: recapDirector 未指定。",
                    this
                );
                return;
            }

            if (recapDirector.activeSelf)
                return;

            if (recapRope != null && recapRopeAnchor != null)
            {
                recapRope.SetPositionAndRotation(
                    recapRopeAnchor.position,
                    recapRopeAnchor.rotation
                );
            }

            recapDirector.SetActive(true);

            Debug.Log("[RECAP] 开始复盘序列。", this);
        }

        /// <summary>
        /// 开发用：跳过复盘步骤，直接进入职员表。
        /// 会激活复盘根对象但停掉 TutorialDirector，只让 RecapCredits 跑。
        /// </summary>
        public void PlayCredits()
        {
            if (recapDirector == null)
            {
                Debug.LogWarning(
                    "[RECAP] StoryRecapLauncher: recapDirector 未指定。",
                    this
                );
                return;
            }

            TutorialDirector director =
                recapDirector.GetComponent<TutorialDirector>();

            // 复盘正在进行时，先停掉步骤协程再跳。
            if (recapDirector.activeSelf &&
                director != null &&
                director.enabled)
            {
                director.SkipToEnd();
            }

            if (!recapDirector.activeSelf)
                recapDirector.SetActive(true);

            if (director != null)
                director.enabled = false;

            RecapCredits credits =
                recapDirector.GetComponent<RecapCredits>();

            if (credits == null)
            {
                credits = FindFirstObjectByType<RecapCredits>(
                    FindObjectsInactive.Include
                );
            }

            if (credits == null)
            {
                Debug.LogError(
                    "[RECAP] 找不到 RecapCredits，无法跳到职员表。",
                    this
                );
                return;
            }

            Debug.Log("[RECAP] 直接跳到职员表。", this);
            credits.Begin(director);
        }

        private void Update()
        {
            if (!enableDevHotkeys)
                return;

#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.F8))
                PlayRecap();

            if (Input.GetKeyDown(KeyCode.F9))
                PlayCredits();
#else
            Keyboard keyboard = Keyboard.current;

            if (keyboard == null)
                return;

            if (keyboard.f8Key.wasPressedThisFrame)
                PlayRecap();

            if (keyboard.f9Key.wasPressedThisFrame)
                PlayCredits();
#endif
        }

        [ContextMenu("Play Recap")]
        private void PlayRecapFromContextMenu()
        {
            PlayRecap();
        }

        [ContextMenu("Play Credits")]
        private void PlayCreditsFromContextMenu()
        {
            PlayCredits();
        }
    }
}
