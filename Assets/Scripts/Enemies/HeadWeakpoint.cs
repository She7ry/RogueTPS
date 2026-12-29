using UnityEngine;

namespace RogueTPS.Enemies
{
    /// <summary>
    /// 头部弱点纯解析几何工具（无组件、无碰撞体、不改预制体与 EnemyHealth）。
    /// 在 CharacterController 胶囊内部用解析射线-球求交判断爆头，避免内层碰撞体抢外层次近入口或干扰穿透链。
    /// </summary>
    public static class HeadWeakpoint
    {
        /// <summary>
        /// 计算弱点球的球心、世界半径与身体胶囊半径（均随根节点 lossyScale 同步缩放）。
        /// 非飞行单位球心为 cc.center.y + cc.height * (centerHeightRatio - 0.5f)；飞行单位对齐眼球胶囊中心 cc.center。
        /// </summary>
        public static bool TryGetHeadSphere(CharacterController cc, float centerHeightRatio, float radiusRatio,
            out Vector3 center, out float radius, out float bodyRadius,
            bool isFlying = false, float flyingRadiusRatio = 0.55f)
        {
            if (cc == null)
            {
                center = Vector3.zero;
                radius = 0f;
                bodyRadius = 0f;
                return false;
            }

            Vector3 s = cc.transform.lossyScale;
            float scale = Mathf.Max(0.0001f, Mathf.Max(Mathf.Abs(s.x), Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z))));

            Vector3 localCenter;
            float localRadius;
            if (isFlying)
            {
                localCenter = cc.center;
                localRadius = Mathf.Max(0.2f, cc.radius * flyingRadiusRatio);
            }
            else
            {
                localCenter = new Vector3(cc.center.x, cc.center.y + cc.height * (centerHeightRatio - 0.5f), cc.center.z);
                localRadius = Mathf.Max(0.15f, cc.height * radiusRatio);
            }

            center = cc.transform.TransformPoint(localCenter);
            radius = localRadius * scale;
            bodyRadius = Mathf.Max(0.05f, cc.radius * scale);
            return true;
        }

        /// <summary>
        /// 判断从 origin 出发、沿 direction 的归一化射线在打到胶囊入口 hitDistance 附近时是否穿过弱点球。
        /// 既要求进球点不过晚（防腿部入射后上方延长线误穿头），也要求球段未在胶囊入口前提前结束。
        /// </summary>
        public static bool RayHitsHeadSphere(Vector3 origin, Vector3 direction, Vector3 sphereCenter,
            float sphereRadius, float bodyRadius, float hitDistance)
        {
            if (direction.sqrMagnitude < 1e-8f || sphereRadius <= 0f || hitDistance < 0f) return false;

            Vector3 dir = direction.normalized;
            Vector3 m = origin - sphereCenter;
            float b = Vector3.Dot(m, dir);
            float c = Vector3.Dot(m, m) - sphereRadius * sphereRadius;
            float disc = b * b - c;
            if (disc < 0f) return false;

            float sq = Mathf.Sqrt(disc);
            float tNear = -b - sq;
            float tFar = -b + sq;
            if (tFar < 0f) return false;

            return tNear <= hitDistance + Mathf.Max(bodyRadius, sphereRadius * 2f) && tFar >= hitDistance - 0.05f;
        }

        /// <summary>结合 CharacterController 尺寸与缩放计算弱点球，再执行射线区间判定。</summary>
        public static bool IsHeadshot(CharacterController cc, Vector3 origin, Vector3 direction, float hitDistance,
            float centerHeightRatio, float radiusRatio, bool isFlying = false, float flyingRadiusRatio = 0.55f)
        {
            if (!TryGetHeadSphere(cc, centerHeightRatio, radiusRatio, out Vector3 center, out float radius,
                out float bodyRadius, isFlying, flyingRadiusRatio))
            {
                return false;
            }

            return RayHitsHeadSphere(origin, direction, center, radius, bodyRadius, hitDistance);
        }
    }
}
