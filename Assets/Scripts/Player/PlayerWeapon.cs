using RogueTPS.Audio;
using RogueTPS.Characters;
using RogueTPS.Enemies;
using RogueTPS.Fx;
using RogueTPS.Inputs;
using UnityEngine;

namespace RogueTPS.Player
{
    /// <summary>
    /// 即时命中射击：准星固定在屏幕中心，瞄准点是屏幕中心那条射线打到的地方，子弹从枪口飞向瞄准点。
    /// </summary>
    public sealed class PlayerWeapon : MonoBehaviour
    {
        [SerializeField] private Camera aimCamera;
        [SerializeField] private CharacterVisual visual;
        [SerializeField] private Vector3 muzzleOffset = new Vector3(0.35f, 1.35f, 0.6f);
        [SerializeField] private float damage = 20f;
        [SerializeField] private float fireRate = 6f;
        [SerializeField] private float range = 90f;
        [SerializeField] private float spreadDegrees = 1.2f;
        [SerializeField] private float critChance = 0.1f;
        [SerializeField] private float critMultiplier = 2f;
        [SerializeField] private int multishot = 1;
        [SerializeField] private float lifeOnKill;
        [SerializeField] private float knockbackImpulse = 2.5f;
        [SerializeField] private LayerMask hitMask = ~0;

        private PlayerHealth _health;
        private float _cooldown;
        private Vector3 _aimPoint;

        /// <summary>当前瞄准点（屏幕中心射线打到的地方）。角色朝向也用它。</summary>
        public Vector3 AimPoint => _aimPoint;

        public float Damage { get => damage; set => damage = value; }
        public float FireRate { get => fireRate; set => fireRate = value; }
        public float CritChance { get => critChance; set => critChance = Mathf.Clamp01(value); }
        public int Multishot { get => multishot; set => multishot = Mathf.Max(1, value); }
        public float LifeOnKill { get => lifeOnKill; set => lifeOnKill = value; }

        private void Awake()
        {
            _health = GetComponent<PlayerHealth>();
            if (visual == null) visual = GetComponent<CharacterVisual>();

            // 子弹和准星射线都不能打到玩家自己。
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0 && hitMask.value == -1) hitMask = hitMask.value & ~(1 << playerLayer);
        }

        public void SetAimCamera(Camera value)
        {
            aimCamera = value;
        }

        private void Update()
        {
            _aimPoint = aimCamera != null
                ? GetAimPoint()
                : transform.position + transform.forward * range;

            if (_health != null && _health.IsDead) return;
            _cooldown -= Time.deltaTime;
            if (_cooldown > 0f || aimCamera == null) return;
            if (!GameInput.GameplayEnabled || !GameInput.ReadFireHeld()) return;

            // 鼠标在游戏画面之外（比如点到编辑器面板上）时不开火。
            Vector2 mouse = GameInput.ReadMousePosition();
            if (mouse.x < 0f || mouse.y < 0f || mouse.x > Screen.width || mouse.y > Screen.height) return;

            _cooldown = 1f / Mathf.Max(0.1f, fireRate);
            Fire();
        }

        private void Fire()
        {
            Vector3 muzzle = transform.TransformPoint(muzzleOffset);
            Vector3 baseDir = _aimPoint - muzzle;
            if (baseDir.sqrMagnitude < 0.01f) baseDir = transform.forward;
            baseDir.Normalize();

            for (int i = 0; i < multishot; i++)
            {
                Vector3 dir = baseDir;
                if (multishot > 1)
                    dir = (dir + transform.right * ((i - (multishot - 1) * 0.5f) * 0.07f)).normalized;
                dir = ApplySpread(dir, spreadDegrees);

                Vector3 end = muzzle + dir * range;
                if (Physics.Raycast(muzzle, dir, out RaycastHit hit, range, hitMask, QueryTriggerInteraction.Ignore))
                {
                    end = hit.point;
                    var enemy = hit.collider.GetComponentInParent<EnemyHealth>();
                    if (enemy != null)
                    {
                        bool crit = Random.value < critChance;
                        float dealt = crit ? damage * critMultiplier : damage;
                        enemy.TakeDamage(dealt, hit.point);
                        DamageText.Spawn(hit.point + Vector3.up * 0.35f, dealt, crit);

                        var enemyController = hit.collider.GetComponentInParent<EnemyController>();
                        if (enemyController != null) enemyController.ApplyKnockback(dir * knockbackImpulse);

                        if (enemy.IsDead && lifeOnKill > 0f && _health != null) _health.Heal(lifeOnKill);
                    }
                    ImpactFlash.Spawn(hit.point - dir * 0.05f, 0.12f);
                }
                Tracer.Spawn(muzzle, end);
            }

            ImpactFlash.Spawn(muzzle + baseDir * 0.15f, 0.22f);
            if (visual != null) visual.PlayShoot();
            SfxPlayer.PlayShoot();
        }

        private Vector3 GetAimPoint()
        {
            Ray aimRay = aimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 fallback = aimRay.origin + aimRay.direction * range;

            // 镜头在角色身后，镜头和角色之间的命中一律忽略。
            float skip = Vector3.Distance(aimCamera.transform.position, transform.position);
            RaycastHit[] hits = Physics.RaycastAll(aimRay, range, hitMask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            Vector3 point = fallback;
            foreach (var hit in hits)
            {
                if (hit.distance <= skip || hit.distance >= best) continue;
                best = hit.distance;
                point = hit.point;
            }
            return point;
        }

        private static Vector3 ApplySpread(Vector3 dir, float degrees)
        {
            if (degrees <= 0f) return dir;
            float angle = Random.Range(0f, degrees) * Mathf.Deg2Rad;
            float around = Random.Range(0f, Mathf.PI * 2f);
            Vector3 side = Vector3.Cross(dir, Vector3.up);
            if (side.sqrMagnitude < 0.001f) side = Vector3.right;
            side.Normalize();
            Vector3 up = Vector3.Cross(side, dir);
            return (dir + (side * Mathf.Cos(around) + up * Mathf.Sin(around)) * Mathf.Tan(angle)).normalized;
        }
    }
}
