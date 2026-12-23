using System;
using System.Collections.Generic;
using UnityEngine;

namespace RogueTPS.Characters
{
    /// <summary>
    /// Toon Shooter Kit 角色的表现层：只显示一把武器，并按状态切换 Animator 状态。
    /// 预制体默认把 14 把武器全部显示出来，所以这里要收掉多余的。
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class CharacterVisual : MonoBehaviour
    {
        private static readonly string[] WeaponModelNames =
        {
            "AK", "GrenadeLauncher", "Knife_1", "Knife_2", "Pistol", "Revolver", "Revolver_Small",
            "RocketLauncher", "ShortCannon", "Shotgun", "Shovel", "SMG", "Sniper", "Sniper_2"
        };

        /// <summary>预制体里 14 把枪的模型名（WeaponCatalog 的数值表用的是同一套名字）。</summary>
        public static IReadOnlyList<string> WeaponNames => WeaponModelNames;

        /// <summary>当前显示的武器模型名。</summary>
        public string CurrentWeaponName => weaponName;

        [SerializeField] private string weaponName = "AK";
        [SerializeField] private string idleState = "CharacterArmature|Idle";
        [SerializeField] private string runState = "CharacterArmature|Run_Gun";
        [SerializeField] private string shootState = "CharacterArmature|Idle_Shoot";
        [SerializeField] private string jumpState = "CharacterArmature|Jump_Idle";
        [SerializeField] private string hitState = "CharacterArmature|HitReact";
        [SerializeField] private string punchState = "CharacterArmature|Punch";
        [SerializeField] private string deathState = "CharacterArmature|Death";
        [SerializeField] private float flashDuration = 0.1f;
        [SerializeField] private Color flashColor = Color.white;

        [Tooltip("占位换色：乘到渲染器材质的 _BaseColor 上。白色 = 不染色。")]
        [SerializeField] private Color tint = Color.white;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private Animator _animator;
        private string _currentState;
        private float _oneShotTimer;
        private bool _dead;

        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;
        private MaterialPropertyBlock _tintBlock;
        private float _flashTimer;
        private bool _flashing;

        /// <summary>Awake 时预判 7 个状态名是否存在于控制器里（砂眼这类无动画对象挂空控制器）。</summary>
        private Dictionary<string, bool> _stateCache;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _renderers = GetComponentsInChildren<Renderer>(true);
            _block = new MaterialPropertyBlock();
            ShowOnlyWeapon(weaponName);
            CacheStates();
        }

        private void CacheStates()
        {
            _stateCache = new Dictionary<string, bool>();
            if (_animator == null) return;

            string[] names = { idleState, runState, shootState, jumpState, hitState, punchState, deathState };
            for (int i = 0; i < names.Length; i++)
            {
                if (string.IsNullOrEmpty(names[i]) || _stateCache.ContainsKey(names[i])) continue;
                _stateCache[names[i]] = _animator.HasState(0, Animator.StringToHash(names[i]));
            }
        }

        /// <summary>控制器里有没有这个状态。缓存里没有的状态现查一次。</summary>
        private bool HasState(string state)
        {
            if (string.IsNullOrEmpty(state)) return false;
            if (_stateCache != null && _stateCache.TryGetValue(state, out bool cached)) return cached;
            if (_animator == null) return false;
            return _animator.HasState(0, Animator.StringToHash(state));
        }

        /// <summary>
        /// 占位换色：把每个渲染器各材质的 _BaseColor 乘以 tint 后常驻写进属性块（不改共享材质）。
        /// 白色等于不染色；受击白闪结束后会恢复染色。
        /// </summary>
        public void SetTint(Color value)
        {
            tint = value;
            ApplyTint();
        }

        private void ApplyTint()
        {
            if (_renderers == null) return;

            bool useTint = !Mathf.Approximately(tint.r, 1f) || !Mathf.Approximately(tint.g, 1f) || !Mathf.Approximately(tint.b, 1f);
            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer renderer = _renderers[i];
                if (renderer == null) continue;

                if (!useTint)
                {
                    renderer.SetPropertyBlock(null);
                    continue;
                }

                Material[] materials = renderer.sharedMaterials;
                for (int index = 0; index < materials.Length; index++)
                {
                    Material material = materials[index];
                    if (material == null || !material.HasProperty(BaseColorId)) continue;

                    if (_tintBlock == null) _tintBlock = new MaterialPropertyBlock();
                    Color baseColor = material.GetColor(BaseColorId);
                    _tintBlock.SetColor(BaseColorId, new Color(baseColor.r * tint.r, baseColor.g * tint.g, baseColor.b * tint.b, baseColor.a));
                    renderer.SetPropertyBlock(_tintBlock, index);
                }
            }
        }

        /// <summary>
        /// 受击白闪：只在渲染器上挂 MaterialPropertyBlock 临时改 _BaseColor，
        /// 不碰共享材质（角色材质是 FBX 内嵌资产），也不新建材质。对 Visual 下所有渲染器生效。
        /// </summary>
        public void PlayFlash() => PlayFlash(flashDuration);

        /// <summary>指定时长的白闪（Boss 半血咆哮用 0.3 秒）。</summary>
        public void PlayFlash(float duration)
        {
            if (_renderers == null || _block == null) return;

            _flashTimer = Mathf.Max(0.01f, duration);
            if (_flashing) return;

            _flashing = true;
            _block.SetColor(BaseColorId, flashColor);
            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer renderer = _renderers[i];
                if (renderer != null) renderer.SetPropertyBlock(_block);
            }
        }

        private void Update()
        {
            if (!_flashing) return;

            _flashTimer -= Time.deltaTime;
            if (_flashTimer > 0f) return;
            ClearFlash();
        }

        /// <summary>清掉属性块，渲染器回到共享材质自己的颜色（有占位染色时恢复染色）。</summary>
        private void ClearFlash()
        {
            _flashing = false;
            _flashTimer = 0f;
            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer renderer = _renderers[i];
                if (renderer != null) renderer.SetPropertyBlock(null);
            }
            ApplyTint();
        }

        /// <summary>预制体里有没有这把枪的模型。</summary>
        public bool HasWeapon(string name)
        {
            return !string.IsNullOrEmpty(name) && Array.IndexOf(WeaponModelNames, name) >= 0;
        }

        public void ShowOnlyWeapon(string name)
        {
            // 名字不在表里就保持现状：照旧逻辑会把 14 把枪全部隐藏，角色手上就没有枪了。
            if (!HasWeapon(name)) return;

            weaponName = name;
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (Array.IndexOf(WeaponModelNames, t.name) < 0) continue;
                t.gameObject.SetActive(t.name == name);
            }
        }

        /// <summary>每帧调用：根据是否着地、移动速度切换循环动画。</summary>
        public void TickLocomotion(bool grounded, float speed, float verticalVelocity)
        {
            if (_dead) return;
            if (_oneShotTimer > 0f)
            {
                _oneShotTimer -= Time.deltaTime;
                if (_oneShotTimer > 0f) return;
            }

            string target = !grounded ? jumpState : speed > 0.4f ? runState : idleState;
            CrossFade(target, 0.15f);
        }

        public void PlayShoot() => PlayOneShot(shootState, 0.3f);

        public void PlayHit() => PlayOneShot(hitState, 0.4f);

        public void PlayPunch() => PlayOneShot(punchState, 0.7f);

        public void PlayDeath()
        {
            _dead = true;
            _oneShotTimer = 0f;
            CrossFade(deathState, 0.1f);
        }

        private void PlayOneShot(string state, float duration)
        {
            if (_dead) return;
            CrossFade(state, 0.06f);
            _oneShotTimer = duration;
        }

        private void CrossFade(string state, float duration)
        {
            if (_currentState == state) return;
            // 控制器里没有这个状态（砂眼这类无动画对象）就直接返回，不播、也不记状态。
            if (!HasState(state)) return;
            _currentState = state;
            _animator.CrossFadeInFixedTime(state, duration);
        }
    }
}
