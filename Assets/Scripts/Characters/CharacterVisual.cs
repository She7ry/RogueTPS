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

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private Animator _animator;
        private string _currentState;
        private float _oneShotTimer;
        private bool _dead;

        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;
        private float _flashTimer;
        private bool _flashing;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _renderers = GetComponentsInChildren<Renderer>(true);
            _block = new MaterialPropertyBlock();
            ShowOnlyWeapon(weaponName);
        }

        /// <summary>
        /// 受击白闪：只在渲染器上挂 MaterialPropertyBlock 临时改 _BaseColor，
        /// 不碰共享材质（角色材质是 FBX 内嵌资产），也不新建材质。
        /// </summary>
        public void PlayFlash()
        {
            if (_renderers == null || _block == null) return;

            _flashTimer = flashDuration;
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

        /// <summary>清掉属性块，渲染器回到共享材质自己的颜色。</summary>
        private void ClearFlash()
        {
            _flashing = false;
            _flashTimer = 0f;
            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer renderer = _renderers[i];
                if (renderer != null) renderer.SetPropertyBlock(null);
            }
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
            _currentState = state;
            _animator.CrossFadeInFixedTime(state, duration);
        }
    }
}
