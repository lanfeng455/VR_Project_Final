using UnityEngine;

namespace Game.UI
{
    /// <summary>
    /// SDK 每帧会按 imposter 状态重写 noDepthBufferTesting。
    /// 这里只在其后恢复字幕所需的值；Overlay 的启停和初始化
    /// 完全交还给 OVROverlayCanvas，避免 XR 尚未就绪时提前启动。
    /// </summary>
    [DefaultExecutionOrder(10000)]
    [RequireComponent(typeof(OVROverlayCanvas))]
    public sealed class OverlayNoDepthTest : MonoBehaviour
    {
        private OVROverlay overlay;

        private void LateUpdate()
        {
            if (overlay == null)
                overlay = GetComponentInChildren<OVROverlay>(true);

            if (overlay != null && !overlay.noDepthBufferTesting)
                overlay.noDepthBufferTesting = true;
        }
    }
}
