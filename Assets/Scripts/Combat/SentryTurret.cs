using System.Collections.Generic;
using RogueTPS.Enemies;
using RogueTPS.Fx;
using RogueTPS.Game;
using RogueTPS.Player;
using UnityEngine;

namespace RogueTPS.Combat
{
    /// <summary>
    /// 哨戒炮台：无敌装置，部署后持续一段时间，每 fireInterval 秒向射程内最近的存活敌人
    /// 直接结算一次武器百分比伤害（走 EnemyHealth.TakeDamage，击杀正常计入 WaveSpawner 账本）。
    /// 同时最多存在 2 座，超出时替换最早部署的一座；不登记进 WaveSpawner 敌人账本。
    /// </summary>
    public sealed class SentryTurret : MonoBehaviour
    {
        public const float Range = 25f;
        public const float FireInterval = 0.35f;
        public const float DamageRatio = 0.6f;
        public const float DefaultLifetime = 12f;
        public const int MaxCount = 2;

        private static readonly List<SentryTurret> Active = new List<SentryTurret>();
        private static readonly Color BaseColor = new Color(0.28f, 0.32f, 0.36f, 1f);

        private PlayerWeapon _weapon;
        private float _damageMultiplier = 1f;
        private float _lifetime;
        private float _age;
        private float _fireTimer;
        private int _shotsFired;

        /// <summary>当前场上存活的炮台数。</summary>
        public static int ActiveCount => Active.Count;

        /// <summary>当前在场炮台（测试观察用，按部署顺序）。</summary>
        public static IReadOnlyList<SentryTurret> ActiveTurrets => Active;

        /// <summary>已开火次数（测试观察用）。</summary>
        public int ShotsFired => _shotsFired;

        /// <summary>剩余持续秒数。</summary>
        public float TimeLeft => Mathf.Max(0f, _lifetime - _age);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Active.Clear();
        }

        /// <summary>
        /// 在 position 部署一座炮台。weapon 用于每次开火时读取当前 EffectiveDamage；
        /// damageMultiplier 承载「自动释放协议」的 -20% 输出惩罚。
        /// </summary>
        public static SentryTurret Spawn(Vector3 position, PlayerWeapon weapon, float damageMultiplier, float lifetime)
        {
            if (lifetime <= 0f) return null;

            // 超过上限：替换最早部署的那座。
            while (Active.Count >= MaxCount)
            {
                SentryTurret oldest = Active[0];
                Active.RemoveAt(0);
                if (oldest != null) Destroy(oldest.gameObject);
            }

            GameObject go = new GameObject("SentryTurret");
            go.transform.position = position;

            GameObject baseGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            baseGo.name = "Base";
            baseGo.transform.SetParent(go.transform, false);
            baseGo.transform.localPosition = new Vector3(0f, 0.25f, 0f);
            baseGo.transform.localScale = new Vector3(0.7f, 0.25f, 0.7f);
            StripCollider(baseGo);
            Tint(baseGo, BaseColor);

            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Cube);
            head.name = "Head";
            head.transform.SetParent(go.transform, false);
            head.transform.localPosition = new Vector3(0f, 0.95f, 0f);
            head.transform.localScale = new Vector3(0.45f, 0.4f, 0.6f);
            StripCollider(head);
            Tint(head, EquipmentFx.SentryColor);

            GameObject barrel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            barrel.name = "Barrel";
            barrel.transform.SetParent(go.transform, false);
            barrel.transform.localPosition = new Vector3(0f, 0.95f, 0.45f);
            barrel.transform.localScale = new Vector3(0.14f, 0.14f, 0.55f);
            StripCollider(barrel);
            Tint(barrel, BaseColor);

            SentryTurret turret = go.AddComponent<SentryTurret>();
            turret._weapon = weapon;
            turret._damageMultiplier = Mathf.Max(0f, damageMultiplier);
            turret._lifetime = lifetime;
            // 首发起步略延迟一点，避免落地瞬间就开火。
            turret._fireTimer = FireInterval;
            Active.Add(turret);
            return turret;
        }

        private static void StripCollider(GameObject go)
        {
            Collider collider = go.GetComponent<Collider>();
            if (collider == null) return;
            collider.enabled = false;
            Destroy(collider);
        }

        private static void Tint(GameObject go, Color color)
        {
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null) renderer.sharedMaterial = FxMaterials.Unlit(color);
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return; // timeScale == 0：暂停

            _age += dt;
            if (_age >= _lifetime)
            {
                Destroy(gameObject);
                return;
            }

            GameDirector game = GameDirector.Instance;
            if (game == null || game.CurrentPhase != GameDirector.Phase.Fighting) return;

            _fireTimer -= dt;
            if (_fireTimer > 0f) return;
            _fireTimer = FireInterval;

            EnemyHealth target = FindNearestEnemy(game);
            if (target == null) return;

            // 索敌朝向只影响观感：整座炮台转向目标。
            Vector3 to = target.transform.position - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(to.normalized);

            float baseDamage = _weapon != null ? _weapon.EffectiveDamage : 20f;
            float damage = baseDamage * _damageMultiplier * DamageRatio;
            Vector3 muzzle = transform.position + Vector3.up * 1.0f;
            Vector3 aimPoint = target.transform.position + Vector3.up * 0.9f;
            Tracer.Spawn(muzzle, aimPoint);
            target.TakeDamage(damage, aimPoint);
            _shotsFired++;
        }

        private EnemyHealth FindNearestEnemy(GameDirector game)
        {
            EnemyHealth best = null;
            float bestSqr = Range * Range;

            if (game.Spawner != null)
            {
                int count = game.Spawner.Alive;
                for (int i = 0; i < count; i++)
                {
                    EnemyHealth enemy = game.Spawner.GetAlive(i);
                    if (enemy == null || enemy.IsDead) continue;
                    float sqr = (enemy.transform.position - transform.position).sqrMagnitude;
                    if (sqr > bestSqr) continue;
                    bestSqr = sqr;
                    best = enemy;
                }
                return best;
            }

            EnemyHealth[] all = FindObjectsOfType<EnemyHealth>();
            for (int i = 0; i < all.Length; i++)
            {
                EnemyHealth enemy = all[i];
                if (enemy == null || enemy.IsDead) continue;
                float sqr = (enemy.transform.position - transform.position).sqrMagnitude;
                if (sqr > bestSqr) continue;
                bestSqr = sqr;
                best = enemy;
            }
            return best;
        }

        private void OnDestroy()
        {
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                if (Active[i] == this) Active.RemoveAt(i);
            }
        }
    }
}
