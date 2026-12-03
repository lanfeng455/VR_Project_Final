using Game.Tutorial;
using UnityEngine;

namespace Game.Interaction
{
    /// <summary>
    /// 关键道具的引导描边，复用教程里 Case Report 的同一套效果
    /// （<see cref="OutlineHighlight"/>，绿色发光壳、可穿墙）。
    ///
    /// 时机：
    /// - 物体出现（OnEnable / 被场景状态机激活）→ 显示描边；
    /// - 被抓起（Grabbable.Grabbed）→ 关闭描边；
    /// - 放下（Grabbable.Released）→ 重新显示描边。
    ///
    /// 挂在道具根节点（或任意子节点）即可，会自动向上找 Grabbable。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PickupHighlight : MonoBehaviour
    {
        [Tooltip("留空时自动向上查找 Grabbable。")]
        [SerializeField] private Grabbable grabbable;

        [Tooltip("物体出现时立即高亮。关掉则只在放下后高亮。")]
        [SerializeField] private bool highlightOnEnable = true;

        private bool highlighted;

        private void Awake()
        {
            if (grabbable == null)
                grabbable = GetComponentInParent<Grabbable>();

            if (grabbable == null)
                grabbable = GetComponent<Grabbable>();
        }

        private Grabbable Target => grabbable;

        private GameObject TargetObject
        {
            get
            {
                Grabbable target = Target;

                return target != null
                    ? target.gameObject
                    : gameObject;
            }
        }

        private void OnEnable()
        {
            Grabbable target = Target;

            if (target == null)
            {
                Debug.LogWarning(
                    "PickupHighlight: 找不到 Grabbable，描边不会生效。",
                    this);

                return;
            }

            target.Grabbed += HandleGrabbed;
            target.Released += HandleReleased;

            if (highlightOnEnable && !target.IsHeld)
                Show();
        }

        private void OnDisable()
        {
            Grabbable target = Target;

            if (target != null)
            {
                target.Grabbed -= HandleGrabbed;
                target.Released -= HandleReleased;
            }

            Hide();
        }

        private void HandleGrabbed(Grabbable item)
        {
            Hide();
        }

        private void HandleReleased(Grabbable item)
        {
            if (isActiveAndEnabled && !item.IsHeld)
                Show();
        }

        private void Show()
        {
            if (highlighted || !isActiveAndEnabled)
                return;

            OutlineHighlight.Set(TargetObject, true, null);
            highlighted = true;
        }

        private void Hide()
        {
            if (!highlighted)
                return;

            OutlineHighlight.Set(TargetObject, false, null);
            highlighted = false;
        }
    }
}
