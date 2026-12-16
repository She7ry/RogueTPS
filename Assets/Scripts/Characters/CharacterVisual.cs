using System;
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
        private static readonly string[] WeaponNames =
        {
            "AK", "GrenadeLauncher", "Knife_1", "Knife_2", "Pistol", "Revolver", "Revolver_Small",
            "RocketLauncher", "ShortCannon", "Shotgun", "Shovel", "SMG", "Sniper", "Sniper_2"
        };

        [SerializeField] private string weaponName = "AK";
        [SerializeField] private string idleState = "CharacterArmature|Idle";
        [SerializeField] private string runState = "CharacterArmature|Run_Gun";
        [SerializeField] private string shootState = "CharacterArmature|Idle_Shoot";
        [SerializeField] private string jumpState = "CharacterArmature|Jump_Idle";
        [SerializeField] private string hitState = "CharacterArmature|HitReact";
        [SerializeField] private string punchState = "CharacterArmature|Punch";
        [SerializeField] private string deathState = "CharacterArmature|Death";

        private Animator _animator;
        private string _currentState;
        private float _oneShotTimer;
        private bool _dead;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            ShowOnlyWeapon(weaponName);
        }

        public void ShowOnlyWeapon(string name)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (Array.IndexOf(WeaponNames, t.name) < 0) continue;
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
