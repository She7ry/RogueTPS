using RogueTPS.Cameras;
using RogueTPS.Inputs;
using RogueTPS.Maps;
using RogueTPS.Player;
using RogueTPS.Talents;
using RogueTPS.UI;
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

        private PlayerHealth _playerHealth;
        private PlayerController _playerController;
        private HubGate _gate;
        private TalentTreePanel _talentPanel;
        private HubMapPanel _mapPanel;
        private Transform _overlayRoot;
        private TextMeshProUGUI _gateHintText;
        private TextMeshProUGUI _talentHintText;
        private TextMeshProUGUI _mapHintText;
        private RectTransform _crosshair;
        private Light _campfireLight;
        private Light _shrineLight;
        private Transform _shrineCrystal;
        private float _campfireBaseIntensity;
        private float _shrineBaseIntensity;
        private bool _panelOpen;
        private bool _entering;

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

            // 新加的碰撞体要等物理同步后才生效；玩家在同一个 Awake 里生成，不同步第一帧可能踩空。
            Physics.SyncTransforms();

            SpawnPlayer();
            BuildHints();
            BuildTalentPanel();
            BuildMapPanel();
            ApplyPanelState(false);
        }

        private void Update()
        {
            UpdateAmbient();
            UpdateHints();

            // 准星与竞技场一样跟随玩法输入：面板打开时隐藏。
            if (_crosshair != null) _crosshair.gameObject.SetActive(GameInput.GameplayEnabled);

            // 四个按键每帧都读走（Override 是读后即清）：面板开着或正在进门时按下，不会留到之后才触发。
            bool toggleMapPanel = GameInput.ReadDebugJumpPressed();
            bool toggleTalentPanel = GameInput.ReadTalentPanelPressed();
            bool jumpToNextMap = GameInput.ReadDebugJumpNextPressed();
            bool interact = GameInput.ReadInteractPressed();

            if (!_entering)
            {
                bool mapOpen = _mapPanel != null && _mapPanel.IsOpen;
                bool talentOpen = _talentPanel != null && _talentPanel.IsOpen;

                // M 开关「选择地图」，Tab 开关天赋树；两个面板互斥，打开一个就先关掉另一个。
                if (toggleMapPanel && _mapPanel != null)
                {
                    if (talentOpen) _talentPanel.Close();
                    _mapPanel.Toggle();
                }
                else if (toggleTalentPanel && _talentPanel != null)
                {
                    if (mapOpen) _mapPanel.Close();
                    _talentPanel.Toggle();
                }
            }

            // 面板自己也有关闭按钮，所以每帧对齐状态而不是只在按键时切换。
            bool open = (_mapPanel != null && _mapPanel.IsOpen) || (_talentPanel != null && _talentPanel.IsOpen);
            if (open != _panelOpen) ApplyPanelState(open);

            if (open || _entering) return;

            // N 进下一张图（营地排在第 1 张图之前，所以就是第 1 张）；E 在营门旁进第 1 张图。
            if (jumpToNextMap) EnterArena(0);
            else if (interact && CanEnterGate()) EnterArena(0);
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
            PlayerWeapon weapon = go.GetComponent<PlayerWeapon>();

            if (cameraRig != null)
            {
                cameraRig.SetTarget(go.transform);
                if (_playerController != null) _playerController.SetCamera(cameraRig.transform);
                if (weapon != null) weapon.SetAimCamera(cameraRig.GetComponent<Camera>());
            }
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
            _gateHintText.text = _gate != null ? _gate.Prompt : GateHintFallback;
            _talentHintText.text = TalentHintText;
            _mapHintText.text = MapHintText;
            _crosshair = BuildCrosshair(canvasGo.transform);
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

            if (_gateHintText != null)
            {
                _gateHintText.text = _gate != null ? _gate.Prompt : GateHintFallback;
                _gateHintText.color = nearGate ? HintHighlightColor : HintColor;
            }
            if (_talentHintText != null)
            {
                _talentHintText.color = nearShrine ? HintHighlightColor : HintColor;
            }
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
            run.MaxHealth = _playerHealth != null ? _playerHealth.MaxHealth : 100f;
            run.Health = run.MaxHealth;
            run.Rerolls = DefaultRerolls;
            run.WeaponName = null;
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
