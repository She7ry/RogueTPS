using RogueTPS.Arena;
using RogueTPS.Audio;
using RogueTPS.Cameras;
using RogueTPS.Inputs;
using RogueTPS.Player;
using RogueTPS.UI;
using RogueTPS.Upgrades;
using RogueTPS.Waves;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RogueTPS.Game
{
    /// <summary>
    /// 一局游戏的流程：开场 → 打波次 → 选增益 → 下一波；玩家死亡后按 R 重开。
    /// </summary>
    public sealed class GameDirector : MonoBehaviour
    {
        public enum Phase
        {
            Intro,
            Fighting,
            Upgrade,
            Dead
        }

        [SerializeField] private ArenaBuilder arena;
        [SerializeField] private WaveSpawner spawner;
        [SerializeField] private TpsCameraRig cameraRig;
        [SerializeField] private HudController hud;
        [SerializeField] private GameObject playerPrefab;
        [SerializeField] private float hurtShake = 0.25f;

        private float _phaseTimer;
        private UpgradeDefinition[] _offer;

        public static GameDirector Instance { get; private set; }

        public ArenaBuilder Arena => arena;
        public Transform PlayerTransform { get; private set; }
        public PlayerHealth PlayerHealth { get; private set; }
        public PlayerController PlayerController { get; private set; }
        public PlayerWeapon PlayerWeapon { get; private set; }
        public Phase CurrentPhase { get; private set; } = Phase.Intro;
        public int Wave { get; private set; }
        public int EnemiesRemaining => spawner != null ? spawner.Pending + spawner.Alive : 0;

        private void Awake()
        {
            Instance = this;
            if (arena == null) arena = GetComponent<ArenaBuilder>();
            if (spawner == null) spawner = GetComponent<WaveSpawner>();
            if (hud == null) hud = GetComponent<HudController>();
            if (cameraRig == null) cameraRig = FindObjectOfType<TpsCameraRig>();

            if (arena != null) arena.Build();
            SpawnPlayer();
            if (hud != null) hud.Bind(this);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Time.timeScale = 1f;
        }

        private void Start()
        {
            CurrentPhase = Phase.Intro;
            _phaseTimer = 1.5f;
            SetCursorLocked(true);
            SfxPlayer.PlayBgmLoop();
        }

        private void Update()
        {
            switch (CurrentPhase)
            {
                case Phase.Intro:
                    _phaseTimer -= Time.deltaTime;
                    if (_phaseTimer <= 0f) StartWave();
                    break;

                case Phase.Fighting:
                    if (spawner == null || spawner.IsWaveCleared)
                    {
                        CurrentPhase = Phase.Upgrade;
                        _phaseTimer = 1f;
                        _offer = null;
                    }
                    break;

                case Phase.Upgrade:
                    if (_offer == null)
                    {
                        _phaseTimer -= Time.unscaledDeltaTime;
                        if (_phaseTimer <= 0f) OfferUpgrades();
                    }
                    else
                    {
                        int pick = GameInput.ReadPickPressed();
                        if (pick >= 0) ChooseUpgrade(pick);
                    }
                    break;

                case Phase.Dead:
                    if (GameInput.ReadRestartPressed()) Restart();
                    break;
            }

            UpdateCursor();
        }

        public void ChooseUpgrade(int index)
        {
            if (CurrentPhase != Phase.Upgrade || _offer == null) return;
            if (index < 0 || index >= _offer.Length) return;

            ApplyUpgrade(_offer[index]);
            SfxPlayer.PlayUpgrade();
            _offer = null;
            Time.timeScale = 1f;
            GameInput.GameplayEnabled = true;
            SetCursorLocked(true);
            if (hud != null) hud.HideUpgrades();

            CurrentPhase = Phase.Intro;
            _phaseTimer = 1.5f;
        }

        private void StartWave()
        {
            Wave++;
            if (spawner != null) spawner.StartWave(Wave);
            CurrentPhase = Phase.Fighting;
            if (hud != null) hud.OnWaveStarted(Wave);
        }

        private void OfferUpgrades()
        {
            _offer = UpgradeCatalog.PickRandom(3).ToArray();
            Time.timeScale = 0f;
            GameInput.GameplayEnabled = false;
            SetCursorLocked(false);
            if (hud != null) hud.ShowUpgrades(_offer);
        }

        private void ApplyUpgrade(UpgradeDefinition upgrade)
        {
            switch (upgrade.Effect)
            {
                case UpgradeEffect.Damage:
                    if (PlayerWeapon != null) PlayerWeapon.Damage *= 1f + upgrade.Value;
                    break;
                case UpgradeEffect.FireRate:
                    if (PlayerWeapon != null) PlayerWeapon.FireRate *= 1f + upgrade.Value;
                    break;
                case UpgradeEffect.MaxHealth:
                    if (PlayerHealth != null) PlayerHealth.AddMaxHealth(upgrade.Value, true);
                    break;
                case UpgradeEffect.MoveSpeed:
                    if (PlayerController != null) PlayerController.MoveSpeed *= 1f + upgrade.Value;
                    break;
                case UpgradeEffect.CritChance:
                    if (PlayerWeapon != null) PlayerWeapon.CritChance += upgrade.Value;
                    break;
                case UpgradeEffect.Multishot:
                    if (PlayerWeapon != null) PlayerWeapon.Multishot += Mathf.RoundToInt(upgrade.Value);
                    break;
                case UpgradeEffect.LifeOnKill:
                    if (PlayerWeapon != null) PlayerWeapon.LifeOnKill += upgrade.Value;
                    break;
            }
        }

        private void SpawnPlayer()
        {
            if (playerPrefab == null) return;

            GameObject go = Instantiate(playerPrefab, new Vector3(0f, 0.1f, 0f), Quaternion.identity);
            go.name = "Player";
            PlayerTransform = go.transform;
            PlayerHealth = go.GetComponent<PlayerHealth>();
            PlayerController = go.GetComponent<PlayerController>();
            PlayerWeapon = go.GetComponent<PlayerWeapon>();

            if (cameraRig != null)
            {
                cameraRig.SetTarget(go.transform);
                if (PlayerController != null) PlayerController.SetCamera(cameraRig.transform);
                if (PlayerWeapon != null) PlayerWeapon.SetAimCamera(cameraRig.GetComponent<Camera>());
            }
            if (PlayerHealth != null)
            {
                PlayerHealth.Died += OnPlayerDied;
                PlayerHealth.Damaged += OnPlayerDamaged;
            }
        }

        /// <summary>玩家受伤时震屏一次；幅度在 TpsCameraRig 里 0.3 秒内衰减到 0。</summary>
        private void OnPlayerDamaged(float amount)
        {
            if (cameraRig != null) cameraRig.AddShake(hurtShake);
        }

        private void OnPlayerDied()
        {
            CurrentPhase = Phase.Dead;
            GameInput.GameplayEnabled = false;
            SetCursorLocked(false);
            if (hud != null) hud.ShowGameOver(Wave);
        }

        private void Restart()
        {
            Time.timeScale = 1f;
            GameInput.GameplayEnabled = true;
            SceneManager.LoadScene(gameObject.scene.name);
        }

        /// <summary>
        /// 玩法进行时锁定鼠标；选增益和死亡时解锁，方便点击界面。
        /// </summary>
        private void UpdateCursor()
        {
            if (GameInput.GameplayEnabled && CurrentPhase != Phase.Dead)
            {
                // 按 Esc 会被系统解锁，再点一下画面就重新锁定。
                if (Cursor.lockState != CursorLockMode.Locked && GameInput.ReadFirePressed()) SetCursorLocked(true);
            }
            else
            {
                SetCursorLocked(false);
            }
        }

        private static void SetCursorLocked(bool locked)
        {
            if (GameInput.OverrideEnabled) return; // 自动化测试时不锁用户的鼠标
            CursorLockMode mode = locked ? CursorLockMode.Locked : CursorLockMode.None;
            if (Cursor.lockState != mode) Cursor.lockState = mode;
        }
    }
}
