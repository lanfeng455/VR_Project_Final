using UnityEngine;

namespace Game.Player
{
    /// <summary>
    /// 左摇杆拨动一次做固定角度转向，右摇杆蓄力传送。
    /// 蓄力时从脚下发出地面蓄力条和落点圆盘，
    /// 路径上做球体投射，遇墙自动缩短落点。
    /// </summary>
    public sealed class JoystickLocomotion : MonoBehaviour
    {
        [Header("引用")]
        [Tooltip("通常是 CenterEyeAnchor；留空时自动使用 Camera.main。")]
        [SerializeField] private Transform head;

        [Header("转向")]
        [Tooltip("左摇杆拨动一次旋转的角度（度）。")]
        [SerializeField] private float snapAngle = 30f;

        [Tooltip("超过这个值才触发一次转向，回中后才能再次触发。")]
        [SerializeField, Range(0.1f, 0.9f)]
        private float turnDeadZone = 0.6f;

        [Header("蓄力传送")]
        [Tooltip("蓄满后最远传送距离（米）。")]
        [SerializeField] private float maxDistance = 5f;

        [Tooltip("从开始推到蓄满需要的秒数。")]
        [SerializeField, Min(0.1f)] private float chargeSeconds = 1.2f;

        [Tooltip("低于这个蓄力比例不传送。")]
        [SerializeField, Range(0f, 0.5f)]
        private float minCharge = 0.08f;

        [SerializeField, Range(0f, 0.5f)]
        private float moveDeadZone = 0.2f;

        [Header("碰撞检测")]
        [Tooltip("玩家身体半径，用于传送路径的球体检测。")]
        [SerializeField, Min(0.05f)] private float bodyRadius = 0.25f;

        [Tooltip("会阻挡传送的层。默认全部。")]
        [SerializeField] private LayerMask obstacleMask = ~0;

        [Header("蓄力条")]
        [SerializeField]
        private Color indicatorColor = new Color(0.35f, 0.85f, 1f, 0.85f);

        [Tooltip("蓄力条离地高度（米）。")]
        [SerializeField] private float groundHeight = 0.03f;

        [SerializeField, Min(0.01f)] private float barWidth = 0.07f;

        private Transform indicatorRoot;
        private Transform bar;
        private Transform dot;
        private Material indicatorMaterial;

        private readonly RaycastHit[] hits = new RaycastHit[16];

        private Vector3 direction;
        private float charge;
        private float currentDistance;
        private bool charging;
        private bool turnLatched;

        private void Update()
        {
            HandleTurn();
            HandleTeleport();
        }

        private void HandleTurn()
        {
            Vector2 axis = OVRInput.Get(
                OVRInput.Axis2D.PrimaryThumbstick,
                OVRInput.Controller.LTouch
            );

            if (Mathf.Abs(axis.x) < turnDeadZone)
            {
                turnLatched = false;
                return;
            }

            if (turnLatched)
                return;

            turnLatched = true;

            transform.Rotate(
                Vector3.up,
                axis.x > 0f ? snapAngle : -snapAngle,
                Space.World
            );
        }

        private void HandleTeleport()
        {
            Vector2 axis = OVRInput.Get(
                OVRInput.Axis2D.PrimaryThumbstick,
                OVRInput.Controller.RTouch
            );

            if (axis.magnitude >= moveDeadZone)
            {
                charging = true;

                charge = Mathf.Clamp01(
                    charge + Time.deltaTime / chargeSeconds
                );

                Vector3 forward = HeadForward();
                Vector3 right = Vector3.Cross(Vector3.up, forward);

                direction = forward * axis.y + right * axis.x;

                if (direction.sqrMagnitude < 0.0001f)
                    return;

                direction.Normalize();

                UpdateIndicator();
                return;
            }

            if (!charging)
                return;

            charging = false;

            if (charge >= minCharge && currentDistance > 0.05f)
                Teleport();

            charge = 0f;
            currentDistance = 0f;
            HideIndicator();
        }

        private void Teleport()
        {
            // 只移动水平位置。XR Origin 的 Y 是追踪基准，
            // 用射线改写它会把整个 Rig 压到地板以下，
            // 表现为相机贴地被拖着走。
            Vector3 target = transform.position + direction * currentDistance;

            target.y = transform.position.y;

            transform.position = target;
        }

        private Vector3 HeadForward()
        {
            Transform view = head;

            if (view == null && Camera.main != null)
                view = Camera.main.transform;

            Vector3 forward = view != null
                ? view.forward
                : transform.forward;

            forward = Vector3.ProjectOnPlane(forward, Vector3.up);

            return forward.sqrMagnitude < 0.0001f
                ? transform.forward
                : forward.normalized;
        }

        /// <summary>玩家脚下的地面位置，蓄力条从这里发出。</summary>
        private Vector3 GroundOrigin()
        {
            Vector3 world = transform.position;

            if (head != null)
                world = head.position;

            // 不依赖 transform.position.y：组件可能挂在相机或
            // Camera Offset 上，那样 Y 就是头部高度。
            float y = FindGroundY(world) + groundHeight;

            return new Vector3(world.x, y, world.z);
        }

        /// <summary>从给定位置向下找地面高度。</summary>
        private float FindGroundY(Vector3 worldPosition)
        {
            Vector3 start = worldPosition + Vector3.up * 0.3f;

            if (Physics.Raycast(
                    start,
                    Vector3.down,
                    out RaycastHit hit,
                    5f,
                    obstacleMask,
                    QueryTriggerInteraction.Ignore))
            {
                return hit.point.y;
            }

            return transform.position.y;
        }

        /// <summary>球体投射，返回被墙截断后的实际传送距离。</summary>
        private float ResolveDistance(
            Vector3 origin,
            Vector3 heading,
            float wanted)
        {
            Vector3 center = origin + Vector3.up * (bodyRadius + 0.05f);

            int count = Physics.SphereCastNonAlloc(
                center,
                bodyRadius,
                heading,
                hits,
                wanted,
                obstacleMask,
                QueryTriggerInteraction.Ignore
            );

            float best = wanted;

            for (int i = 0; i < count; i++)
            {
                Transform hitTransform = hits[i].transform;

                if (hitTransform == null)
                    continue;

                if (hitTransform == transform ||
                    hitTransform.IsChildOf(transform))
                {
                    continue;
                }

                if (hits[i].distance < best)
                    best = hits[i].distance;
            }

            return Mathf.Max(0f, best - 0.05f);
        }

        private void UpdateIndicator()
        {
            EnsureIndicator();

            indicatorRoot.gameObject.SetActive(true);

            Vector3 origin = GroundOrigin();
            float wanted = maxDistance * charge;

            currentDistance = ResolveDistance(origin, direction, wanted);

            float length = Mathf.Max(0.02f, currentDistance);
            Vector3 end = origin + direction * length;

            bar.position = origin + direction * (length * 0.5f);
            bar.rotation = Quaternion.LookRotation(direction, Vector3.up);
            bar.localScale = new Vector3(barWidth, 0.01f, length);

            dot.position = end;
            dot.localScale = new Vector3(0.4f, 0.005f, 0.4f);
        }

        private void HideIndicator()
        {
            if (indicatorRoot != null)
                indicatorRoot.gameObject.SetActive(false);
        }

        private void EnsureIndicator()
        {
            if (indicatorRoot != null)
                return;

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");

            if (shader == null)
                shader = Shader.Find("Unlit/Color");

            indicatorMaterial = new Material(shader);
            indicatorMaterial.color = indicatorColor;

            indicatorRoot = new GameObject("Teleport Indicator").transform;

            bar = CreatePart(PrimitiveType.Cube, "Charge Bar");
            dot = CreatePart(PrimitiveType.Cylinder, "Landing Dot");

            indicatorRoot.gameObject.SetActive(false);
        }

        private Transform CreatePart(PrimitiveType type, string name)
        {
            GameObject part = GameObject.CreatePrimitive(type);

            part.name = name;

            Collider collider = part.GetComponent<Collider>();

            if (collider != null)
                Destroy(collider);

            part.transform.SetParent(indicatorRoot, false);
            part.GetComponent<Renderer>().sharedMaterial = indicatorMaterial;

            return part.transform;
        }

        private void OnDestroy()
        {
            if (indicatorRoot != null)
                Destroy(indicatorRoot.gameObject);

            if (indicatorMaterial != null)
                Destroy(indicatorMaterial);
        }

        /// <summary>演出期间锁定/恢复移动与转向。</summary>
        public void SetControlEnabled(bool value)
        {
            if (value == enabled)
                return;

            if (!value)
            {
                charging = false;
                charge = 0f;
                currentDistance = 0f;
                turnLatched = false;
                HideIndicator();
            }

            enabled = value;
        }
    }
}
