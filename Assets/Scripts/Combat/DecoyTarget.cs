using RogueTPS.Fx;
using UnityEngine;

namespace RogueTPS.Combat
{
    /// <summary>
    /// 诱饵投影：全息分身，有生命值、持续固定时间，被打爆或到时自动消失。
    /// 绝不登记进 WaveSpawner 账本；没有碰撞体，只作为敌人 AI 的目标点被直接引用。
    /// 同一时刻只保留最新一个分身（Current）。
    /// </summary>
    public sealed class DecoyTarget : MonoBehaviour
    {
        /// <summary>近战敌人优先追击分身的距离（米）。</summary>
        public const float TauntRadius = 10f;
        public const float DefaultLifetime = 6f;

        public static DecoyTarget Current { get; private set; }

        private float _maxHealth;
        private float _health;
        private float _lifetime;
        private float _age;
        private bool _dead;

        public bool IsActive => !_dead && _health > 0f;
        public float Health => _health;
        public float MaxHealth => _maxHealth;
        public float TimeLeft => Mathf.Max(0f, _lifetime - _age);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Current = null;
        }

        /// <summary>在 position 生成一个分身；已有分身会被销毁替换。</summary>
        public static DecoyTarget Spawn(Vector3 position, float maxHealth, float lifetime)
        {
            if (maxHealth <= 0f || lifetime <= 0f) return null;
            if (Current != null) Destroy(Current.gameObject);

            GameObject go = new GameObject("DecoyTarget");
            go.transform.position = position;

            // 全息分身外观：青色发光躯干 + 头部，纯代码几何体。
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(go.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            body.transform.localScale = new Vector3(0.55f, 0.9f, 0.55f);
            StripCollider(body);
            Tint(body, EquipmentFx.DecoyColor);

            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "Head";
            head.transform.SetParent(go.transform, false);
            head.transform.localPosition = new Vector3(0f, 1.85f, 0f);
            head.transform.localScale = Vector3.one * 0.42f;
            StripCollider(head);
            Tint(head, EquipmentFx.DecoyColor);

            DecoyTarget decoy = go.AddComponent<DecoyTarget>();
            decoy._maxHealth = maxHealth;
            decoy._health = maxHealth;
            decoy._lifetime = lifetime;
            Current = decoy;
            return decoy;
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

        /// <summary>受到敌人攻击：扣血，归零即退场。返回实际扣掉的生命。</summary>
        public float TakeDamage(float amount)
        {
            if (!IsActive || amount <= 0f) return 0f;
            float before = _health;
            _health = Mathf.Max(0f, _health - amount);
            if (_health <= 0f) Dismiss();
            return before - _health;
        }

        /// <summary>立即退场（被打爆 / 更换分身 / 切图）。</summary>
        public void Dismiss()
        {
            if (_dead) return;
            _dead = true;
            if (Current == this) Current = null;
            Destroy(gameObject);
        }

        private void Update()
        {
            if (_dead) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return; // timeScale == 0：暂停

            _age += dt;
            if (_age >= _lifetime) Dismiss();
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
        }
    }
}
