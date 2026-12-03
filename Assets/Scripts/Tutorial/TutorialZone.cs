using UnityEngine;

namespace Game.Tutorial
{
    /// <summary>
    /// 玩家进入检测区。
    /// 默认用 XZ 平面距离判定，不依赖碰撞体——VR 里玩家通常是
    /// XR Origin 整体位移，CharacterController 不一定存在，
    /// 用 Trigger 很容易永远不触发。
    /// 在 Scene 视图里会画出绿色范围圆，方便摆位。
    /// </summary>
    public sealed class TutorialZone : MonoBehaviour
    {
        [Header("判定方式")]
        [Tooltip("勾选后只用水平距离判定，不依赖碰撞体。VR 推荐。")]
        [SerializeField] private bool useDistance = true;

        [Tooltip("水平判定半径（米），只看 X/Z 平面。")]
        [SerializeField, Min(0.1f)] private float radius = 1.2f;

        [Tooltip("垂直容差（米）。相机与判定点高度差超过该值视为不在同一层。")]
        [SerializeField, Min(0.1f)] private float heightTolerance = 2f;

        [Header("Gizmo")]
        [Tooltip("在 Scene 视图里画出判定范围。")]
        [SerializeField] private bool drawGizmo = true;

        public bool PlayerInside { get; private set; }

        private Camera playerCamera;
        private CharacterController playerBody;
        private bool resolved;

        private void Awake()
        {
            Resolve();
        }

        private void Update()
        {
            if (!useDistance)
                return;

            PlayerInside = IsWithinDistance();
        }

        /// <summary>距离模式下的即时判定，供外部查询。</summary>
        public bool IsPlayerWithin()
        {
            return IsWithinDistance();
        }

        private bool IsWithinDistance()
        {
            Vector3 position = PlayerPosition();
            Vector3 delta = position - transform.position;

            float sqrHorizontal =
                delta.x * delta.x + delta.z * delta.z;

            return sqrHorizontal <= radius * radius &&
                   Mathf.Abs(delta.y) <= heightTolerance;
        }

        private Vector3 PlayerPosition()
        {
            Resolve();

            if (playerCamera != null)
                return playerCamera.transform.position;

            if (playerBody != null)
                return playerBody.transform.position;

            return transform.position;
        }

        private void Resolve()
        {
            if (resolved && playerCamera != null)
                return;

            playerCamera = Camera.main;
            playerBody = FindFirstObjectByType<CharacterController>();
            resolved = true;
        }

        private void OnDrawGizmos()
        {
            if (!useDistance || !drawGizmo)
                return;

            Gizmos.color = new Color(0.25f, 0.9f, 0.45f, 0.9f);
            Gizmos.DrawWireSphere(transform.position, radius);

            Gizmos.color = new Color(0.25f, 0.9f, 0.45f, 0.3f);
            DrawCircle(transform.position + Vector3.up * heightTolerance);
            DrawCircle(transform.position + Vector3.down * heightTolerance);
        }

        private void DrawCircle(Vector3 center)
        {
            const int segments = 48;
            Vector3 previous =
                center + new Vector3(radius, 0f, 0f);

            for (int i = 1; i <= segments; i++)
            {
                float angle = i / (float)segments * Mathf.PI * 2f;

                Vector3 next = center + new Vector3(
                    Mathf.Cos(angle) * radius,
                    0f,
                    Mathf.Sin(angle) * radius
                );

                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }

        // ----- Trigger 模式（useDistance 关闭时生效）-----

        private static readonly string[] NameMarkers =
        {
            "player", "xr origin", "ovrcamerarig", "camera rig", "explorer"
        };

        private void OnTriggerEnter(Collider other)
        {
            Check(other, true);
        }

        private void OnTriggerExit(Collider other)
        {
            Check(other, false);
        }

        private void OnTriggerStay(Collider other)
        {
            Check(other, true);
        }

        private void Check(Collider other, bool inside)
        {
            if (useDistance || other == null)
                return;

            if (other.GetComponentInParent<CharacterController>() == null)
            {
                string name = other.gameObject.name.ToLowerInvariant();
                bool matched = false;

                for (int i = 0; i < NameMarkers.Length; i++)
                {
                    if (name.Contains(NameMarkers[i]))
                    {
                        matched = true;
                        break;
                    }
                }

                if (!matched)
                    return;
            }

            PlayerInside = inside;
        }
    }
}
