using System.Collections.Generic;
using RogueTPS.Audio;
using RogueTPS.Cameras;
using RogueTPS.Characters;
using RogueTPS.Combat;
using RogueTPS.Inputs;
using RogueTPS.Maps;
using RogueTPS.Player;
using RogueTPS.Progression;
using RogueTPS.Talents;
using RogueTPS.UI;
using RogueTPS.Upgrades;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RogueTPS.Hub
{
    /// <summary>
    /// 初始地图「营地」：Awake 调 HubBuilder 搭林间空地、在营火南 6 m 生成玩家并绑定相机与瞄准相机，
    /// Update 处理 E 进门（切到 Arena，从地图 1 新开一局）、Tab 开关天赋面板、M 开关「选择地图」面板
    /// （选定哪张就以哪张新开一局），以及调试键 N（进下一张图）。面板打开时关玩法输入并放开鼠标；关闭时恢复。
    /// 左下角自建小 Canvas 显示三行提示，靠近门 / 祭坛时对应行高亮；屏幕中心有与竞技场同款的准星。
    /// </summary>
    public sealed class HubDirector : MonoBehaviour
    {
        private const string GateHintFallback = "按 E 进入幽影林苑";
        private const string TalentHintText = "Tab 打开天赋树";
        private const string MapHintText = "M 选择地图";
        /// <summary>新一局开局的默认重掷次数（与 GameDirector 的 rerollsPerRun 默认值一致）。</summary>
        private const int DefaultRerolls = 3;
        /// <summary>换枪音效的仅声音节流间隔（秒）：不节流换枪本身，同枪重复不播。</summary>
        private const float EquipSoundCooldownSeconds = 0.25f;
        /// <summary>右下靶场面板文本刷新间隔（秒）：≤10Hz，候选解析与 E 执行仍每帧进行。</summary>
        private const float RangeUiRefreshInterval = 0.1f;
        /// <summary>选枪距离/角度比较容差，仅吸收浮点误差。</summary>
        private const float CmpEps = 1e-4f;
        private static readonly Color RangeBorderColor = new Color(0.30f, 0.78f, 0.72f, 0.90f);
        private static readonly Color RangeFillColor = new Color(0.10f, 0.11f, 0.13f, 0.82f);
        private static readonly string[] FixedDummyLabels = { "10m", "20m", "30m" };

        private static readonly Color HintColor = new Color(0.86f, 0.90f, 0.94f, 0.82f);
        private static readonly Color HintHighlightColor = new Color(1f, 0.694f, 0.231f, 1f); // 琥珀 #FFB13B
        /// <summary>准星颜色，与 HudController 的界面文字同色。</summary>
        private static readonly Color CrosshairColor = new Color(0.96f, 0.97f, 0.98f);

        [SerializeField] private GameObject playerPrefab;
        [SerializeField] private TpsCameraRig cameraRig;
        [SerializeField] private Material groundMaterial;
        [SerializeField] private GameObject[] treePrefabs;
        [SerializeField] private GameObject gatePrefab;
        [SerializeField] private GameObject campfirePrefab;
        [SerializeField] private GameObject talentShrinePrefab;
        [Tooltip("天赋面板挂载的 Canvas 根节点；留空时自己建一个 1920×1080 的 Canvas。")]
        [SerializeField] private Transform talentPanelParent;
        [SerializeField] private string arenaSceneName = "Arena";
        [Tooltip("「选择地图」面板里列出的地图，顺序要和竞技场 Game 物体上 GameDirector.maps 的一致；空项 = 第 1 张默认地图（冰封科研站）。")]
        [SerializeField] private MapDefinition[] selectableMaps;

        [Tooltip("枪架交互水平距离上限（米）：玩家到枪位的水平距离不超过该值才进入候选。")]
        [SerializeField, Range(1.8f, 3.0f)] private float rackInteractHorizontalRadius = 2.4f;
        [Tooltip("枪架交互眼点 3D 距离上限（米）。")]
        [SerializeField, Range(3.0f, 6.0f)] private float rackMaxEyeDistance = 4.0f;
        [Tooltip("视线锥半角（度）：锥内候选优先，锥外回退到水平距离最近候选。")]
        [SerializeField, Range(20f, 60f)] private float rackAimConeAngleDeg = 35f;
        [Tooltip("选枪眼点相对玩家脚底的高度（米）。")]
        [SerializeField, Range(1.2f, 1.8f)] private float eyeHeightForRack = 1.5f;
        [Tooltip("默认 false：营地试枪不带入竞技场，避免覆盖军械库天赋等开局规则。")]
        [SerializeField] private bool allowCarryHubWeaponIntoArena = false;

        // 靶场几何采用 FINAL-V1 方案 B 常量/字段定稿（不做 SerializeField 持久化，避免旧序列化缓存覆盖定稿默认值）。
        private Vector3 rangeOrigin = new Vector3(14f, 0f, -12f);
        private Vector3 rangeFacing = Vector3.forward;
        private float[] fixedDummyDistances = new float[] { 10f, 20f, 30f };
        private float[] fixedDummyAzimuthOffsetsDeg = new float[] { -26f, -10f, 0f };
        private Vector3 movingDummyCenter = new Vector3(22f, 0f, 0f);
        private float movingDummySpeed = 3f;
        private float movingDummyAmplitude = 3f;

        private PlayerHealth _playerHealth;
        private PlayerController _playerController;
        private PlayerWeapon _playerWeapon;
        private CharacterVisual _playerVisual;
        private HubGate _gate;
        private TalentTreePanel _talentPanel;
        private HubMapPanel _mapPanel;
        private HubPactPanel _pactPanel;
        private CompendiumPanel _compendiumPanel;
        private HubArchetypeDisplay _archetypeDisplay;
        private Transform _overlayRoot;
        private TextMeshProUGUI _gateHintText;
        private TextMeshProUGUI _talentHintText;
        private TextMeshProUGUI _mapHintText;
        private TextMeshProUGUI _pactHintText;
        private static readonly Vector3 PactStelePosition = new Vector3(-8f, 0f, 4f);
        private const float PactSteleRadius = 3f;
        private RectTransform _crosshair;
        private Light _campfireLight;
        private Light _shrineLight;
        private Transform _shrineCrystal;
        private float _campfireBaseIntensity;
        private float _shrineBaseIntensity;
        private bool _panelOpen;
        private bool _entering;
        private readonly List<WeaponPreviewRig> _rackSlots = new List<WeaponPreviewRig>();
        private readonly List<HubTargetDummy> _dummies = new List<HubTargetDummy>();
        private int _currentRackCandidateIndex = -1;
        private TextMeshProUGUI _rangePromptText;
        private TextMeshProUGUI _rangeStatsText;
        private float _rangeHudTextTimer;
        private readonly List<TMP_SubMeshUI> _submeshBuffer = new List<TMP_SubMeshUI>(8);
        private float _lastEquipSoundTime = -999f;
        private float _lastHitDamage;
        private bool _lastHitCrit;
        private bool _hasRangeHit;

        /// <summary>两座武器架合并后的有效展示枪槽（左架 x=-5.4 在前、右架在后，各架内按 WeaponNames 顺序）。</summary>
        public IReadOnlyList<WeaponPreviewRig> RackSlots => _rackSlots;

        /// <summary>当前枪架候选槽下标（无候选、面板打开、进门中或 GameplayEnabled=false 时为 -1）。</summary>
        public int CurrentRackCandidateIndex => _currentRackCandidateIndex;

        /// <summary>营地当前手持武器模型名（未生成玩家时为 null）。</summary>
        public string CurrentHubWeaponName => _playerVisual != null ? _playerVisual.CurrentWeaponName : null;

        /// <summary>靶场 4 个假人，固定顺序 D1、D2、D3、Mover。</summary>
        public IReadOnlyList<HubTargetDummy> TargetDummies => _dummies;

        /// <summary>右下交互提示 TMP（只读暴露，便于测试与集成免反射读取）。</summary>
        public TextMeshProUGUI RangePromptLabel => _rangePromptText;

        /// <summary>右下靶场统计 TMP（只读暴露，便于测试与集成免反射读取）。</summary>
        public TextMeshProUGUI RangeStatsLabel => _rangeStatsText;

        /// <summary>兼容别名：等价于 RangePromptLabel。</summary>
        public TextMeshProUGUI RangePromptText => _rangePromptText;
        /// <summary>兼容别名：等价于 RangeStatsLabel。</summary>
        public TextMeshProUGUI RangeStatsText => _rangeStatsText;

        /// <summary>最近一次命中假人触发 ShotHit 的直击合计伤害与暴击标记（溅射不更新）。</summary>
        public float LastRangeHitDamage => _lastHitDamage;
        public bool LastRangeHitCrit => _lastHitCrit;
        public bool HasRangeHit => _hasRangeHit;

        private void Awake()
        {
            // 从竞技场死亡返回营地时 GameInput 会被关掉、鼠标也会解锁，这里统一复位。
            GameInput.GameplayEnabled = true;
            if (cameraRig == null) cameraRig = FindObjectOfType<TpsCameraRig>();

            // 武器架要从 Player 预制体里抽枪模，模板必须在搭营地之前给好。
            WeaponPreviewRig.PlayerPrefabSource = playerPrefab;

            HubBuilder.Build(transform, groundMaterial, treePrefabs, gatePrefab, campfirePrefab, talentShrinePrefab,
                out _gate, out _campfireLight, out _shrineLight, out _shrineCrystal);
            if (_campfireLight != null) _campfireBaseIntensity = _campfireLight.intensity;
            if (_shrineLight != null) _shrineBaseIntensity = _shrineLight.intensity;

            if (rackInteractHorizontalRadius <= 0f) rackInteractHorizontalRadius = 2.4f;
            if (rackMaxEyeDistance <= 0f) rackMaxEyeDistance = 4.0f;
            if (rackAimConeAngleDeg <= 0f) rackAimConeAngleDeg = 35f;
            if (eyeHeightForRack <= 0f) eyeHeightForRack = 1.5f;

            CollectRackSlots();
            BuildTargetRange();

            // 新加的碰撞体要等物理同步后才生效；玩家与假人在同一个 Awake 里生成，不同步第一帧可能踩空/打空。
            Physics.SyncTransforms();

            SpawnPlayer();
            BuildHints();
            BuildTalentPanel();
            BuildMapPanel();
            BuildPactPanel();
            BuildCompendiumPanel();
            BuildPactStele();
            BuildArchetypeDisplay();
            ApplyPanelState(false);
        }

        private void Update()
        {
            UpdateAmbient();

            // 准星与竞技场一样跟随玩法输入：面板打开时隐藏。
            if (_crosshair != null) _crosshair.gameObject.SetActive(GameInput.GameplayEnabled);

            // 四个按键每帧都读走（Override 是读后即清）：面板开着或正在进门时按下，不会留到之后才触发。
            bool toggleMapPanel = GameInput.ReadDebugJumpPressed();
            bool toggleTalentPanel = GameInput.ReadTalentPanelPressed();
            bool toggleCompendium = GameInput.ReadCompendiumPressed();
            bool jumpToNextMap = GameInput.ReadDebugJumpNextPressed();
            bool interact = GameInput.ReadInteractPressed();

            if (!_entering)
            {
                bool mapOpen = _mapPanel != null && _mapPanel.IsOpen;
                bool talentOpen = _talentPanel != null && _talentPanel.IsOpen;
                bool pactOpen = _pactPanel != null && _pactPanel.IsOpen;
                bool compendiumOpen = _compendiumPanel != null && _compendiumPanel.IsOpen;

                if (toggleCompendium && _compendiumPanel != null)
                {
                    if (compendiumOpen)
                    {
                        _compendiumPanel.Close();
                    }
                    else
                    {
                        if (mapOpen) _mapPanel.Close();
                        if (talentOpen) _talentPanel.Close();
                        if (pactOpen) _pactPanel.Close();
                        _compendiumPanel.Open();
                    }
                }

                // M 开关「选择地图」，Tab 开关天赋树；所有面板互斥，打开一个就先关掉其它。
                if (toggleMapPanel && _mapPanel != null)
                {
                    if (talentOpen) _talentPanel.Close();
                    if (pactOpen) _pactPanel.Close();
                    if (_compendiumPanel != null && _compendiumPanel.IsOpen) _compendiumPanel.Close();
                    _mapPanel.Toggle();
                }
                else if (toggleTalentPanel && _talentPanel != null)
                {
                    if (mapOpen) _mapPanel.Close();
                    if (pactOpen) _pactPanel.Close();
                    if (_compendiumPanel != null && _compendiumPanel.IsOpen) _compendiumPanel.Close();
                    _talentPanel.Toggle();
                }
            }

            // 面板自己也有关闭按钮，所以每帧对齐状态而不是只在按键时切换。
            bool anyPanelOpen = (_mapPanel != null && _mapPanel.IsOpen)
                || (_talentPanel != null && _talentPanel.IsOpen)
                || (_pactPanel != null && _pactPanel.IsOpen)
                || (_compendiumPanel != null && _compendiumPanel.IsOpen);
            if (anyPanelOpen != _panelOpen) ApplyPanelState(anyPanelOpen);

            // 枪位候选与 E 分发每帧计算不节流；面板打开、进门中或禁输入时强制 -1 且吞掉本帧 E。
            bool rackBlocked = anyPanelOpen || _entering || !GameInput.GameplayEnabled;
            Vector3 rackPlayerPos = _playerController != null
                ? _playerController.transform.position
                : (_playerWeapon != null ? _playerWeapon.transform.position : transform.position);
            Vector3 rackLookDir = cameraRig != null ? cameraRig.transform.forward : transform.forward;
            _currentRackCandidateIndex = rackBlocked ? -1 : ResolveRackCandidate(rackPlayerPos, rackLookDir);
            UpdateHints();
            UpdateRangeUi();

            if (anyPanelOpen || _entering) return;

            // N 调试跳图优先；E：枪架候选 → 角色雕像 → 契约石碑 → 营门，一次只消费一次。
            if (jumpToNextMap)
            {
                EnterArena(0);
                return;
            }

            bool consumedByArchetype = false;
            if (interact && _currentRackCandidateIndex < 0 && _archetypeDisplay != null)
            {
                consumedByArchetype = _archetypeDisplay.Tick(rackPlayerPos, true);
                if (consumedByArchetype) RefreshArchetypeTint();
            }
            if (!consumedByArchetype && _archetypeDisplay != null) _archetypeDisplay.Tick(rackPlayerPos, false);

            if (!interact) return;
            int candidate = _currentRackCandidateIndex;
            if (candidate >= 0)
            {
                TryEquipRackSlot(candidate);
            }
            else if (consumedByArchetype)
            {
                // 已在雕像处切换角色
            }
            else if (_pactPanel != null && HorizontalDistance(rackPlayerPos, PactStelePosition) <= PactSteleRadius)
            {
                OpenPactPanel();
            }
            else if (CanEnterGate())
            {
                EnterArena(0);
            }
        }

        private void SpawnPlayer()
        {
            if (playerPrefab == null)
            {
                Debug.LogWarning("[HubDirector] 没有配置 playerPrefab，营地不生成玩家。");
                return;
            }

            // 营火南 6 m、面向北侧的门（预制体默认朝 +Z）。
            GameObject go = Instantiate(playerPrefab, HubBuilder.PlayerSpawn, Quaternion.identity);
            go.name = "Player";
            _playerHealth = go.GetComponent<PlayerHealth>();
            _playerController = go.GetComponent<PlayerController>();
            _playerVisual = go.GetComponent<CharacterVisual>();
            PlayerWeapon weapon = go.GetComponent<PlayerWeapon>();
            _playerWeapon = weapon;

            if (cameraRig != null)
            {
                cameraRig.SetTarget(go.transform);
                if (_playerController != null) _playerController.SetCamera(cameraRig.transform);
                if (weapon != null) weapon.SetAimCamera(cameraRig.GetComponent<Camera>());
            }

            // 初始数值表对齐：预制体 PlayerWeapon 自带兜底无名数值（伤害 20），对齐后初始 AK Damage=22、Rifle。
            WeaponDefinition init = WeaponCatalog.Find(_playerVisual != null ? _playerVisual.CurrentWeaponName : "AK")
                ?? WeaponCatalog.Find("AK");
            if (init != null && _playerWeapon != null)
            {
                _playerWeapon.ApplyBase(init, notifySwap: false);
                if (_playerVisual != null) _playerVisual.ShowOnlyWeapon(init.Name);
            }

            if (_playerWeapon != null) _playerWeapon.ShotHit += OnPlayerShotHit;
            RefreshArchetypeTint();
        }

        private void OnDestroy()
        {
            if (_playerWeapon != null) _playerWeapon.ShotHit -= OnPlayerShotHit;
        }

        // —— 屏幕提示 ——

        private void BuildHints()
        {
            var canvasGo = new GameObject("HubHintCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _gateHintText = CreateHintText(canvasGo.transform, new Vector2(48f, 92f));
            _talentHintText = CreateHintText(canvasGo.transform, new Vector2(48f, 48f));
            _mapHintText = CreateHintText(canvasGo.transform, new Vector2(48f, 136f));
            _pactHintText = CreateHintText(canvasGo.transform, new Vector2(48f, 180f));
            _gateHintText.text = _gate != null ? _gate.Prompt : GateHintFallback;
            _talentHintText.text = TalentHintText;
            _mapHintText.text = MapHintText;
            _pactHintText.text = "E 契约石碑 · J 战术图鉴";
            _crosshair = BuildCrosshair(canvasGo.transform);
            BuildRangePanel(canvasGo.transform);
        }

        /// <summary>与竞技场同款的中心准星（白点 + 四道短线）：营地里也能开枪，没有准星就没有瞄准参照。</summary>
        private static RectTransform BuildCrosshair(Transform parent)
        {
            var crosshairGo = new GameObject("Crosshair", typeof(RectTransform));
            crosshairGo.transform.SetParent(parent, false);
            RectTransform root = crosshairGo.GetComponent<RectTransform>();
            PlaceCenter(root, Vector2.zero, Vector2.zero);
            PlaceCenter(CreateCrosshairImage(root, "CrosshairDot").rectTransform, Vector2.zero, new Vector2(6f, 6f));
            PlaceCenter(CreateCrosshairImage(root, "CrosshairBar").rectTransform, new Vector2(0f, 16f), new Vector2(4f, 14f));
            PlaceCenter(CreateCrosshairImage(root, "CrosshairBar").rectTransform, new Vector2(0f, -16f), new Vector2(4f, 14f));
            PlaceCenter(CreateCrosshairImage(root, "CrosshairBar").rectTransform, new Vector2(16f, 0f), new Vector2(14f, 4f));
            PlaceCenter(CreateCrosshairImage(root, "CrosshairBar").rectTransform, new Vector2(-16f, 0f), new Vector2(14f, 4f));
            return root;
        }

        private static Image CreateCrosshairImage(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>();
            image.color = CrosshairColor;
            image.raycastTarget = false;
            return image;
        }

        private static void PlaceCenter(RectTransform rect, Vector2 anchoredPosition, Vector2 sizeDelta)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = sizeDelta;
            rect.localScale = Vector2.one;
        }

        private static TextMeshProUGUI CreateHintText(Transform parent, Vector2 anchoredPosition)
        {
            var go = new GameObject("HintText", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<TextMeshProUGUI>();
            text.fontSize = 30f;
            text.alignment = TextAlignmentOptions.Left;
            text.color = HintColor;
            text.raycastTarget = false;

            RectTransform rect = text.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = new Vector2(720f, 42f);
            rect.localScale = Vector3.one;
            return text;
        }

        private void UpdateHints()
        {
            bool hasPlayer = _playerController != null;
            Vector3 playerPosition = hasPlayer ? _playerController.transform.position : Vector3.zero;

            bool nearGate = hasPlayer && _gate != null
                && HorizontalDistance(playerPosition, _gate.WorldPosition) <= HubGate.TriggerRadius;
            bool nearShrine = hasPlayer
                && HorizontalDistance(playerPosition, HubBuilder.ShrinePosition) <= HubBuilder.ShrineRadius;
            bool hasWeaponFocus = _currentRackCandidateIndex >= 0;

            if (_gateHintText != null)
            {
                _gateHintText.text = _gate != null ? _gate.Prompt : GateHintFallback;
                _gateHintText.color = (!hasWeaponFocus && nearGate) ? HintHighlightColor : HintColor;
            }
            if (_talentHintText != null)
            {
                _talentHintText.color = (!hasWeaponFocus && nearShrine) ? HintHighlightColor : HintColor;
            }
            if (_pactHintText != null)
            {
                bool nearStele = hasPlayer && HorizontalDistance(playerPosition, PactStelePosition) <= PactSteleRadius;
                _pactHintText.color = (!hasWeaponFocus && nearStele) ? HintHighlightColor : HintColor;
            }
        }

        // —— 武器架选枪与靶场（A3） ——

        private void CollectRackSlots()
        {
            _rackSlots.Clear();
            HubArmory[] armories = transform.GetComponentsInChildren<HubArmory>(true);
            System.Array.Sort(armories, CompareArmoryPosition);

            for (int a = 0; a < armories.Length; a++)
            {
                HubArmory armory = armories[a];
                if (armory == null) continue;

                IReadOnlyList<WeaponPreviewRig> slots = armory.Slots;
                for (int i = 0; i < slots.Count; i++)
                {
                    WeaponPreviewRig slot = slots[i];
                    if (slot != null && slot.HasModel && !string.IsNullOrEmpty(slot.WeaponName))
                    {
                        _rackSlots.Add(slot);
                    }
                }
            }
        }

        private static int CompareArmoryPosition(HubArmory a, HubArmory b)
        {
            if (ReferenceEquals(a, b)) return 0;
            if (a == null) return 1;
            if (b == null) return -1;

            Vector3 pa = a.transform.position;
            Vector3 pb = b.transform.position;
            int cmpX = pa.x.CompareTo(pb.x);
            return cmpX != 0 ? cmpX : pa.z.CompareTo(pb.z);
        }

        /// <summary>
        /// 纯函数选枪解析（不读写面板/进门/候选缓存状态）：先按水平距离与眼距过滤，再优先视线锥内最小夹角，
        /// 锥内为空回退水平距离最近；距离与角度比较带 1e-4 容差，完全平局保留更小下标（左架优先）。零 GC 分配。
        /// </summary>
        public int ResolveRackCandidate(Vector3 playerPos, Vector3 lookDir)
        {
            Vector3 eye = playerPos + Vector3.up * eyeHeightForRack;
            bool validLook = lookDir.sqrMagnitude >= 1e-8f;

            int bestConeIndex = -1;
            float bestConeAngle = 0f;
            float bestConeEyeDist = 0f;

            int bestFallbackIndex = -1;
            float bestFallbackHDist = 0f;
            float bestFallbackYDiff = 0f;

            for (int i = 0; i < _rackSlots.Count; i++)
            {
                WeaponPreviewRig slot = _rackSlots[i];
                if (slot == null || !slot.HasModel || string.IsNullOrEmpty(slot.WeaponName)) continue;

                Vector3 p = slot.transform.position;
                float dx = p.x - playerPos.x;
                float dz = p.z - playerPos.z;
                float hDist = Mathf.Sqrt(dx * dx + dz * dz);
                if (hDist > rackInteractHorizontalRadius + CmpEps) continue;

                float eyeDist = Vector3.Distance(eye, p);
                if (eyeDist > rackMaxEyeDistance + CmpEps) continue;

                float yDiff = Mathf.Abs(p.y - eye.y);
                if (bestFallbackIndex < 0 || IsBetterFallback(hDist, yDiff, bestFallbackHDist, bestFallbackYDiff))
                {
                    bestFallbackIndex = i;
                    bestFallbackHDist = hDist;
                    bestFallbackYDiff = yDiff;
                }

                if (!validLook) continue;

                Vector3 toSlot = p - eye;
                float angle = toSlot.sqrMagnitude < 1e-8f ? 0f : Vector3.Angle(lookDir, toSlot);
                if (angle > rackAimConeAngleDeg + CmpEps) continue;

                if (bestConeIndex < 0 || IsBetterCone(angle, eyeDist, bestConeAngle, bestConeEyeDist))
                {
                    bestConeIndex = i;
                    bestConeAngle = angle;
                    bestConeEyeDist = eyeDist;
                }
            }

            return bestConeIndex >= 0 ? bestConeIndex : bestFallbackIndex;
        }

        private static bool IsBetterCone(float angle, float eyeDist, float bestAngle, float bestEyeDist)
        {
            if (Mathf.Abs(angle - bestAngle) > CmpEps) return angle < bestAngle;
            if (Mathf.Abs(eyeDist - bestEyeDist) > CmpEps) return eyeDist < bestEyeDist;
            return false;
        }

        private static bool IsBetterFallback(float hDist, float yDiff, float bestHDist, float bestYDiff)
        {
            if (Mathf.Abs(hDist - bestHDist) > CmpEps) return hDist < bestHDist;
            if (Mathf.Abs(yDiff - bestYDiff) > CmpEps) return yDiff < bestYDiff;
            return false;
        }

        /// <summary>
        /// 装备枪架指定槽位：按 WeaponName 查 WeaponCatalog 数值表，成对调用 ApplyBase 与 ShowOnlyWeapon。
        /// 换枪本身不受声音节流限制；仅换到不同枪且距上次播音 ≥0.25s 时播一次 upgrade 音。
        /// </summary>
        public bool TryEquipRackSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _rackSlots.Count || _playerWeapon == null || _playerVisual == null)
            {
                Debug.LogWarning($"[HubDirector] 枪架装备失败：slotIndex={slotIndex} 越界或玩家武器组件未就绪。");
                return false;
            }

            WeaponPreviewRig rig = _rackSlots[slotIndex];
            WeaponDefinition def = rig != null ? WeaponCatalog.Find(rig.WeaponName) : null;
            if (def == null || !_playerVisual.HasWeapon(def.Name))
            {
                string rawName = rig != null ? rig.WeaponName : "null";
                Debug.LogWarning($"[HubDirector] 枪架槽位 {slotIndex} 无法装备：武器 {rawName} 不在数值表或角色模型中。");
                return false;
            }

            bool changed = CurrentHubWeaponName != def.Name;
            _playerWeapon.ApplyBase(def, notifySwap: false);
            _playerVisual.ShowOnlyWeapon(def.Name);

            if (changed && Time.unscaledTime - _lastEquipSoundTime >= EquipSoundCooldownSeconds)
            {
                SfxPlayer.PlayUpgrade();
                _lastEquipSoundTime = Time.unscaledTime;
            }

            return true;
        }

        private void OnPlayerShotHit(IDamageable target, float damage, bool crit)
        {
            if (target is HubTargetDummy dummy && _dummies.Contains(dummy))
            {
                _lastHitDamage = damage;
                _lastHitCrit = crit;
                _hasRangeHit = true;
            }
        }

        private void BuildTargetRange()
        {
            _dummies.Clear();
            var rangeRoot = new GameObject("HubTargetRange");
            rangeRoot.transform.SetParent(transform, false);

            // 射击位地面薄标记与移动轨道条：复用假人的 3 个静态共享材质，0 启用碰撞体。
            CreateFlatMarker(rangeRoot.transform, "RangeOriginMarker",
                new Vector3(rangeOrigin.x, 0.01f, rangeOrigin.z), new Vector3(1.2f, 0.02f, 1.2f),
                HubTargetDummy.SharedCrimson);
            CreateFlatMarker(rangeRoot.transform, "MoverTrackStrip",
                new Vector3(movingDummyCenter.x, 0.01f, movingDummyCenter.z),
                new Vector3(Mathf.Max(0.1f, movingDummyAmplitude * 2f), 0.02f, 0.12f),
                HubTargetDummy.SharedDark);

            Vector3 facing = rangeFacing;
            facing.y = 0f;
            if (facing.sqrMagnitude < 1e-6f) facing = Vector3.forward;
            facing.Normalize();

            float[] dists = fixedDummyDistances != null && fixedDummyDistances.Length >= 3
                ? fixedDummyDistances
                : new float[] { 10f, 20f, 30f };
            float[] azimuths = fixedDummyAzimuthOffsetsDeg != null && fixedDummyAzimuthOffsetsDeg.Length >= 3
                ? fixedDummyAzimuthOffsetsDeg
                : new float[] { -26f, -10f, 0f };

            for (int i = 0; i < 3; i++)
            {
                Vector3 dir = (Quaternion.AngleAxis(azimuths[i], Vector3.up) * facing).normalized;
                Vector3 pos = rangeOrigin + dir * dists[i];
                pos.y = 0f;

                HubTargetDummy dummy = HubTargetDummy.Create(rangeRoot.transform, pos, 0f, movingDummySpeed);
                dummy.gameObject.name = "HubTargetDummy_D" + (i + 1);
                dummy.SetDistanceLabel(FixedDummyLabels[i]);
                dummy.AttachLabelTo(rangeRoot.transform);
                _dummies.Add(dummy);
            }

            Vector3 moverPos = new Vector3(movingDummyCenter.x, 0f, movingDummyCenter.z);
            HubTargetDummy mover = HubTargetDummy.Create(rangeRoot.transform, moverPos, movingDummyAmplitude, movingDummySpeed);
            mover.gameObject.name = "HubTargetDummy_Mover";
            mover.SetDistanceLabel("MOVE");
            mover.AttachLabelTo(rangeRoot.transform);
            _dummies.Add(mover);
        }

        private static void CreateFlatMarker(Transform parent, string markerName, Vector3 worldPosition,
            Vector3 localScale, Material material)
        {
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            marker.name = markerName;
            marker.layer = 0;
            marker.transform.SetParent(parent, false);
            marker.transform.position = worldPosition;
            marker.transform.localRotation = Quaternion.identity;
            marker.transform.localScale = localScale;

            StripPrimitiveCollider(marker);

            MeshRenderer renderer = marker.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static void StripPrimitiveCollider(GameObject go)
        {
            if (go == null) return;
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                col.enabled = false;
                Object.Destroy(col);
            }
        }

        private void BuildRangePanel(Transform canvasTransform)
        {
            var panelGo = new GameObject("RangePanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            panelGo.transform.SetParent(canvasTransform, false);
            RectTransform panelRect = panelGo.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(1f, 0f);
            panelRect.anchorMax = new Vector2(1f, 0f);
            panelRect.pivot = new Vector2(1f, 0f);
            panelRect.anchoredPosition = new Vector2(-48f, 108f);
            panelRect.sizeDelta = new Vector2(560f, 96f);
            panelRect.localScale = Vector3.one;

            Image border = panelGo.GetComponent<Image>();
            border.color = RangeBorderColor;
            border.raycastTarget = false;

            // 内衬底先建（第 0 个子物体），提示两行后建渲染在其上方；描边靠外框与内衬四边各差 2px 形成，不挂 Outline。
            var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            fillGo.transform.SetParent(panelGo.transform, false);
            RectTransform fillRect = fillGo.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = new Vector2(2f, 2f);
            fillRect.offsetMax = new Vector2(-2f, -2f);
            fillRect.localScale = Vector3.one;

            Image fillImage = fillGo.GetComponent<Image>();
            fillImage.color = RangeFillColor;
            fillImage.raycastTarget = false;

            _rangePromptText = CreateRangeText(panelGo.transform, "RangePrompt", new Vector2(14f, 48f));
            _rangeStatsText = CreateRangeText(panelGo.transform, "RangeStats", new Vector2(14f, 8f));
            _rangePromptText.text = BuildRangePromptText();
            _rangeStatsText.text = BuildRangeStatsText();
            _rangeHudTextTimer = 0f;
            FixSubmeshRaycastTargets();
        }

        private static TextMeshProUGUI CreateRangeText(Transform parent, string textName, Vector2 anchoredPosition)
        {
            var go = new GameObject(textName, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            TextMeshProUGUI text = go.GetComponent<TextMeshProUGUI>();
            text.fontSize = 26f;
            text.alignment = TextAlignmentOptions.Left;
            text.color = HintColor;
            text.raycastTarget = false;
            text.richText = false;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;

            RectTransform rect = text.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.zero;
            rect.sizeDelta = new Vector2(532f, 36f);
            rect.anchoredPosition = anchoredPosition;
            rect.localScale = Vector3.one;
            return text;
        }

        private void UpdateRangeUi()
        {
            Color promptColor = _currentRackCandidateIndex >= 0 ? HintHighlightColor : HintColor;
            if (_rangePromptText != null && _rangePromptText.color != promptColor) _rangePromptText.color = promptColor;
            if (_rangeStatsText != null && _rangeStatsText.color != HintColor) _rangeStatsText.color = HintColor;

            _rangeHudTextTimer -= Time.unscaledDeltaTime;
            RefreshRangeHudText(false);
        }

        /// <summary>测试辅助：先对全部假人做当前时刻窗口清理，再立即强制刷新一次两行文本（不绕过节流内部写入逻辑）。</summary>
        public void RefreshRangeHudForTest()
        {
            for (int i = 0; i < _dummies.Count; i++)
            {
                if (_dummies[i] != null) _dummies[i].PruneAt(Time.time);
            }
            RefreshRangeHudText(true);
        }

        private void RefreshRangeHudText(bool force)
        {
            if (!force && _rangeHudTextTimer > 0f) return;
            _rangeHudTextTimer = RangeUiRefreshInterval;

            bool promptChanged = SetTextIfChanged(_rangePromptText, BuildRangePromptText());
            bool statsChanged = SetTextIfChanged(_rangeStatsText, BuildRangeStatsText());
            if (promptChanged || statsChanged) FixSubmeshRaycastTargets();
        }

        private string BuildRangePromptText()
        {
            int c = _currentRackCandidateIndex;
            if (c >= 0 && c < _rackSlots.Count)
            {
                WeaponPreviewRig slot = _rackSlots[c];
                WeaponDefinition def = slot != null ? WeaponCatalog.Find(slot.WeaponName) : null;
                if (def != null)
                {
                    return $"按 E 装备: {def.Title} ({ShortCategoryName(def.WeaponType)})";
                }
            }

            string currentTitle = WeaponCatalog.Find(CurrentHubWeaponName)?.Title ?? "突击步枪";
            return $"当前装备: {currentTitle} (营地内)";
        }

        private string BuildRangeStatsText()
        {
            float dps = 0f;
            for (int i = 0; i < _dummies.Count; i++)
            {
                if (_dummies[i] != null) dps += _dummies[i].CurrentDps;
            }

            string critLabel = !_hasRangeHit ? "-" : (_lastHitCrit ? "暴击" : "普通");
            return $"射击场 DPS(3s): {dps:0} | 上次伤害: {_lastHitDamage:0} ({critLabel})";
        }

        /// <summary>短类名只用字体静态表已覆盖的汉字（近战→武器、爆炸→火炮），不改 WeaponTypeInfo。</summary>
        private static string ShortCategoryName(WeaponType type)
        {
            if (type == WeaponType.Rifle) return "步枪";
            if (type == WeaponType.Pistol) return "手枪";
            if (type == WeaponType.Shotgun) return "霰弹";
            if (type == WeaponType.Melee) return "武器";
            if (type == WeaponType.Sniper) return "狙击";
            if (type == WeaponType.Explosive) return "火炮";
            return "武器";
        }

        private static bool SetTextIfChanged(TextMeshProUGUI text, string value)
        {
            if (text != null && text.text != value)
            {
                text.text = value;
                return true;
            }
            return false;
        }

        private void FixSubmeshRaycastTargets()
        {
            FixSubmeshRaycastFor(_rangePromptText);
            FixSubmeshRaycastFor(_rangeStatsText);
        }

        private void FixSubmeshRaycastFor(TextMeshProUGUI tmp)
        {
            if (tmp == null) return;
            tmp.ForceMeshUpdate();
            tmp.GetComponentsInChildren<TMP_SubMeshUI>(true, _submeshBuffer);
            for (int i = 0; i < _submeshBuffer.Count; i++)
            {
                TMP_SubMeshUI sub = _submeshBuffer[i];
                if (sub != null && sub.raycastTarget) sub.raycastTarget = false;
            }
            _submeshBuffer.Clear();
        }

        // —— 天赋面板 ——

        private void BuildTalentPanel()
        {
            Transform parent = talentPanelParent;
            if (parent == null)
            {
                parent = CreateTalentCanvas().transform;
            }
            else
            {
                EnsureEventSystem();
            }

            var panelGo = new GameObject("TalentTreePanel", typeof(RectTransform));
            panelGo.transform.SetParent(parent, false);
            _talentPanel = panelGo.AddComponent<TalentTreePanel>();
            _talentPanel.Initialize(parent);
            _overlayRoot = parent;
        }

        /// <summary>「选择地图」面板与天赋面板共用同一个覆盖层 Canvas（同一层级，不会互相压住）。</summary>
        private void BuildMapPanel()
        {
            Transform parent = _overlayRoot != null ? _overlayRoot : CreateTalentCanvas().transform;
            if (FindObjectOfType<EventSystem>() == null) EnsureEventSystem();

            var panelGo = new GameObject("HubMapPanel", typeof(RectTransform));
            panelGo.transform.SetParent(parent, false);
            _mapPanel = panelGo.AddComponent<HubMapPanel>();
            _mapPanel.Initialize(parent, selectableMaps, MapDefinition.DefaultTitle);
            _mapPanel.MapChosen += OnMapChosen;
        }

        private void OnMapChosen(int mapIndex)
        {
            EnterArena(mapIndex);
        }

        /// <summary>F2：契约石碑面板（与天赋 / 选图 / 图鉴共用覆盖层 Canvas，互斥打开）。</summary>
        private void BuildPactPanel()
        {
            Transform parent = _overlayRoot != null ? _overlayRoot : CreateTalentCanvas().transform;
            if (FindObjectOfType<EventSystem>() == null) EnsureEventSystem();

            var panelGo = new GameObject("HubPactPanel", typeof(RectTransform));
            panelGo.transform.SetParent(parent, false);
            _pactPanel = panelGo.AddComponent<HubPactPanel>();
            _pactPanel.Initialize(parent);
        }

        private void BuildCompendiumPanel()
        {
            _compendiumPanel = gameObject.AddComponent<CompendiumPanel>();
            _compendiumPanel.Initialize(null);
        }

        private void OpenPactPanel()
        {
            if (_pactPanel == null) return;
            if (_mapPanel != null && _mapPanel.IsOpen) _mapPanel.Close();
            if (_talentPanel != null && _talentPanel.IsOpen) _talentPanel.Close();
            if (_compendiumPanel != null && _compendiumPanel.IsOpen) _compendiumPanel.Close();
            _pactPanel.Open();
        }

        /// <summary>契约石碑的占位模型：幽紫方尖碑与符文光条（无碰撞，交互靠距离判定）。</summary>
        private void BuildPactStele()
        {
            var root = new GameObject("PactStele");
            root.transform.SetParent(transform, false);
            root.transform.position = PactStelePosition;

            GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pillar.name = "StelePillar";
            pillar.transform.SetParent(root.transform, false);
            pillar.transform.localPosition = new Vector3(0f, 1.3f, 0f);
            pillar.transform.localScale = new Vector3(1.0f, 2.6f, 0.7f);
            Collider col = pillar.GetComponent<Collider>();
            if (col != null) Destroy(col);
            MeshRenderer renderer = pillar.GetComponent<MeshRenderer>();
            if (renderer != null) renderer.sharedMaterial = RogueTPS.Fx.FxMaterials.Unlit(new Color(0.32f, 0.16f, 0.48f, 1f));

            for (int i = 0; i < 3; i++)
            {
                GameObject rune = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rune.name = "SteleRune" + i;
                rune.transform.SetParent(root.transform, false);
                rune.transform.localPosition = new Vector3(0f, 0.7f + i * 0.65f, -0.38f);
                rune.transform.localScale = new Vector3(0.42f, 0.1f, 0.04f);
                Collider runeCol = rune.GetComponent<Collider>();
                if (runeCol != null) Destroy(runeCol);
                MeshRenderer runeRenderer = rune.GetComponent<MeshRenderer>();
                if (runeRenderer != null) runeRenderer.sharedMaterial = RogueTPS.Fx.FxMaterials.Unlit(new Color(0.78f, 0.5f, 1f, 1f));
            }
        }

        private void BuildArchetypeDisplay()
        {
            _archetypeDisplay = gameObject.AddComponent<HubArchetypeDisplay>();
            _archetypeDisplay.Initialize(transform);
            _archetypeDisplay.ArchetypeChosen += OnArchetypeChosen;
        }

        private void OnArchetypeChosen(string archetypeId)
        {
            RefreshArchetypeTint();
        }

        private void RefreshArchetypeTint()
        {
            if (_playerVisual == null) return;
            ArchetypeDefinition def = ArchetypeCatalog.Find(ArchetypeCatalog.GetSelectedId());
            if (def != null) _playerVisual.SetTint(def.Color);
        }

        private static Canvas CreateTalentCanvas()
        {
            EnsureEventSystem();
            var canvasGo = new GameObject("TalentCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        /// <summary>面板按钮要走旧版输入模块的点击事件，场景里没有 EventSystem 就补一个。</summary>
        private static void EnsureEventSystem()
        {
            if (FindObjectOfType<EventSystem>() != null) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        private void ApplyPanelState(bool open)
        {
            _panelOpen = open;
            GameInput.GameplayEnabled = !open && !_entering;
            Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = open;
        }

        // —— 进门 ——

        private bool CanEnterGate()
        {
            if (_gate == null || _playerController == null) return false;
            return HorizontalDistance(_playerController.transform.position, _gate.WorldPosition) <= HubGate.TriggerRadius;
        }

        /// <summary>
        /// 进入竞技场并新开一局。mapIndex 默认 0（第 1 张图：营门正常进入或调试键 N）；
        /// 「选择地图」面板把玩家选中的地图下标传进来。
        /// </summary>
        private void EnterArena(int mapIndex = 0)
        {
            if (_entering) return;
            _entering = true;

            if (_talentPanel != null && _talentPanel.IsOpen) _talentPanel.Close();
            if (_mapPanel != null && _mapPanel.IsOpen) _mapPanel.Close();
            if (_pactPanel != null && _pactPanel.IsOpen) _pactPanel.Close();
            if (_compendiumPanel != null && _compendiumPanel.IsOpen) _compendiumPanel.Close();
            _panelOpen = false;
            GameInput.GameplayEnabled = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (_gate != null) _gate.PlayEnter();

            // 从营地出发就是新一局：清掉旧存档，建一份按初始值填好的 RunState（MapIndex 由调用方决定）。
            // 血量 / 重掷次数必须填非零值，否则 Arena 里的 GameDirector.RestoreFrom 会恢复出 0 血；
            // 武器名留空表示没有存档武器，开局枪由 GameDirector 的默认值和天赋（军械库）决定。
            // 天赋在 RestoreFrom 之后叠加（见 GameDirector.Awake），这里不要预填天赋数值。
            RunState.Reset();
            RunState run = RunState.Create();
            run.MapIndex = Mathf.Max(0, mapIndex);
            run.StartMapIndex = run.MapIndex;
            run.MaxHealth = _playerHealth != null ? _playerHealth.MaxHealth : 100f;
            run.Health = run.MaxHealth;
            run.Rerolls = DefaultRerolls;
            // F2：把营地契约石碑中勾选的惩罚契约 / 规则变体带入新一局（Heat 由 Id 列表与档位计算）。
            ChallengePactCatalog.EnsureSelectionLoaded();
            run.ActivePactIds = new List<string>(ChallengePactCatalog.SelectedPactIds);
            run.ActiveChallengePackId = ChallengePactCatalog.SelectedPackId;
            run.ActiveHeat = string.IsNullOrEmpty(run.ActiveChallengePackId)
                ? ChallengePactCatalog.ComputeHeat(run.ActivePactIds)
                : 0;
            // F4：带入营地选择的角色战术原型。
            run.ArchetypeId = ArchetypeCatalog.GetSelectedId();
            // 默认 allowCarryHubWeaponIntoArena=false：营地试枪不带入竞技场，保持军械库天赋等开局规则。
            run.WeaponName = allowCarryHubWeaponIntoArena ? CurrentHubWeaponName : null;
            SceneManager.LoadScene(arenaSceneName);
        }

        // —— 环境氛围 ——

        private void UpdateAmbient()
        {
            float time = Time.time;
            if (_campfireLight != null)
            {
                // 两个不同频率的正弦叠加当火苗抖动，比 Random 抖动省且连续。
                float flicker = 0.86f + 0.09f * Mathf.Sin(time * 11.3f) + 0.05f * Mathf.Sin(time * 23.7f + 1.3f);
                _campfireLight.intensity = _campfireBaseIntensity * flicker;
            }
            if (_shrineLight != null)
            {
                float pulse = 0.82f + 0.18f * Mathf.Sin(time * 1.6f);
                _shrineLight.intensity = _shrineBaseIntensity * pulse;
            }
            if (_shrineCrystal != null)
            {
                _shrineCrystal.Rotate(Vector3.up, 24f * Time.deltaTime, Space.Self);
            }
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
