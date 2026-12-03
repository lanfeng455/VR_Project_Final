namespace Game.Interaction
{
    /// <summary>
    /// 可以把一个 <see cref="Grabbable"/> 暂时固定在某个面上的吸附源。
    /// 磁铁和白板都实现它，拾取代码只看这个接口，不区分具体是哪一种。
    /// </summary>
    public interface ISnapAnchor
    {
        bool HasAttached { get; }

        Grabbable Attached { get; }

        /// <summary>
        /// 解除指定物体的吸附，让物体恢复动力学与重力。
        /// 传 null 表示解除该锚点上的全部吸附（停用/销毁时用）。
        /// </summary>
        void Detach(Grabbable target);
    }
}
