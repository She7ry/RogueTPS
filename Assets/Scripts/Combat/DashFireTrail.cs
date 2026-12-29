using RogueTPS.Fx;
using UnityEngine;

namespace RogueTPS.Combat
{
    /// <summary>
    /// 火油轨迹留下的火团：不挡路，持续 duration 秒，每 0.25 秒对站在上面的敌人结算一次伤害。
    /// 用固定周期和 AreaDamage 去重，避免每帧多次触发 / 同一碰撞体多算。
    /// </summary>
    public sealed class DashFireTrail : MonoBehaviour
    {
        public const float TickInterval = 0.25f;
        public const float DefaultRadius = 1.0f;
        private static readonly Color FireColor = new Color(1f, 0.42f, 0.12f, 1f);

        private float _damagePerSecond;
        private float _radius = DefaultRadius;
        private float _duration = 3f;
        private float _age;
        private float _tickTimer;
        private bool _initialized;

        /// <summary>当前火团的每秒伤害（测试观察用）。</summary>
        public float DamagePerSecond => _damagePerSecond;

        /// <summary>当前火团半径（米）。</summary>
        public float Radius => _radius;

        /// <summary>剩余寿命（秒）。</summary>
        public float TimeLeft => Mathf.Max(0f, _duration - _age);

        /// <summary>在指定位置生成一团火。damagePerSecond 已按当前武器伤害换算好。</summary>
        public static DashFireTrail Spawn(Vector3 position, float damagePerSecond, float duration, float radius = DefaultRadius)
        {
            if (damagePerSecond <= 0f || duration <= 0f) return null;

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "DashFireTrail";
            go.transform.position = position + Vector3.up * 0.06f;
            go.transform.rotation = Quaternion.identity;
            // Unity 圆柱默认半径 0.5、高 2：压扁成贴地圆盘。
            go.transform.localScale = new Vector3(radius * 2f, 0.05f, radius * 2f);

            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
                Destroy(collider);
            }
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null) renderer.sharedMaterial = FxMaterials.Unlit(FireColor);

            DashFireTrail trail = go.AddComponent<DashFireTrail>();
            trail._damagePerSecond = damagePerSecond;
            trail._duration = duration;
            trail._radius = Mathf.Max(0.1f, radius);
            trail._tickTimer = TickInterval; // 第一跳延迟一个周期，避免落地瞬间多一次结算
            trail._initialized = true;
            return trail;
        }

        private void Update()
        {
            if (!_initialized) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;

            _age += dt;
            _tickTimer -= dt;
            while (_tickTimer <= 0f)
            {
                _tickTimer += TickInterval;
                AreaDamage.Apply(transform.position, _radius, _damagePerSecond * TickInterval, DamageTarget.Enemies);
            }

            if (_age >= _duration) Destroy(gameObject);
        }
    }
}
