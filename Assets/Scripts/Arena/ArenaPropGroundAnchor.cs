using UnityEngine;

namespace RogueTPS.Arena
{
    /// <summary>
    /// 半埋道具用：告诉 ArenaBuilder 物体自身坐标里哪一层是地面。生成时把这一层对齐到地面，
    /// 低于它的部分（沉进地里的那截）留在地下。没有这个组件的预制体仍按包围盒底面落地。
    /// 挂在预制体根节点上。
    /// </summary>
    public sealed class ArenaPropGroundAnchor : MonoBehaviour
    {
        [Tooltip("物体自身坐标里代表地面的高度（米）。0 = 根节点就在地面。")]
        public float groundLevel;
    }
}
