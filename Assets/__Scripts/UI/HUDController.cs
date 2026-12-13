using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Supermarket.Building;
using Supermarket.Config;
using Supermarket.Core;
using Supermarket.Customers;
using Supermarket.Employees;
using Supermarket.Products;
using Supermarket.Progression;
using Supermarket.Progression.Tasks;
using Supermarket.Store;
using GameWallet = Supermarket.Economy.Economy;
using Supermarket.Tutorial;

namespace Supermarket.UI
{
    /// <summary>
    /// Drives the authored Tycoon HUD Canvas prefab. The three tab bodies are
    /// static hierarchies in the prefab; this controller only shows the active
    /// one and writes the current game values into its authored text/buttons.
    /// </summary>
    public class HUDController : MonoBehaviour
    {
        public GameManager game;
        public GameClock clock;
        public GameWallet economy;
        public NotificationCenter notices;
        public SectionManager sections;
        public SectionConfig sectionConfig;
        public EmployeeManager employees;
        public EmployeeConfig employeeConfig;
        public UpgradeSystem upgrades;
        public Inventory inventory;
        public OrderManager orders;
        public SalesProcessor sales;
        public ProgressionManager progression;
        public TaskManager tasks;
        public LiquorLicense license;
        public BuildController buildController;
        public CameraMovement cameraMovement;
        public ProductCatalog catalog;
        public TutorialManager tutorial;
        public TutorialTargetRegistry tutorialTargets;

        [Header("Authored Canvas")]
        public GameObject hudPrefab;
        public GameObject daySummaryPrefab;
        public GameObject gameOverPrefab;

        enum PanelKind { None, Employees, Upgrades, Orders, Inventory, Statistics }

        static readonly Color Dark = new Color(0.06f, 0.09f, 0.13f, 0.94f);
        static readonly Color Light = new Color(0.91f, 0.94f, 0.97f, 1f);
        static readonly Color Accent = new Color(0.32f, 0.68f, 0.42f, 1f);
        static readonly Color Warn = new Color(0.92f, 0.49f, 0.28f, 1f);
        static readonly Color Red = new Color(0.88f, 0.31f, 0.26f, 1f);
        static readonly Color Yellow = new Color(0.95f, 0.76f, 0.25f, 1f);
        static readonly Color Disabled = new Color(0.19f, 0.21f, 0.25f, 1f);
        static readonly Color DisabledText = new Color(0.55f, 0.58f, 0.62f, 1f);
        static readonly Color NeutralButton = new Color(0.3f, 0.33f, 0.38f, 1f);
        static readonly Color InactiveTab = new Color(0.24f, 0.28f, 0.34f, 1f);

        static readonly StoreSectionType[] UpgradeSections =
        {
            StoreSectionType.Storage, StoreSectionType.Butcher, StoreSectionType.Bakery,
            StoreSectionType.Deli, StoreSectionType.Alcohol
        };

        static readonly string[] EmployeeLabels = { "Cashier", "Unloader", "Stocker", "Butcher", "Baker", "Deli" };

        static readonly EmployeeRole[] EmployeeRoles =
        {
            EmployeeRole.Checkout, EmployeeRole.Unloader, EmployeeRole.Stocker,
            EmployeeRole.Butcher, EmployeeRole.Bakery, EmployeeRole.Deli
        };

        HUDView _view;
        GameObject _hudInstance;
        GameObject _daySummaryInstance;
        DaySummaryView _daySummary;
        bool _daySummaryOpen;
        GameObject _gameOverInstance;
        GameOverView _gameOver;
        bool _gameOverOpen;
        bool _buildControllerWasEnabled;
        bool _cameraMovementWasEnabled;
        int _lastDay = -1;
        int _lastMinuteOfDay = -1;
        PanelKind _openPanel;
        readonly List<Toast> _toasts = new List<Toast>();
        readonly Dictionary<string, int> _cart = new Dictionary<string, int>();

        class Toast
        {
            public GameObject go;
            public CanvasGroup group;
            public float expiry;
        }

        void Awake()
        {
            if (game == null) game = FindFirstObjectByType<GameManager>();
            if (game != null)
            {
                if (clock == null) clock = game.clock;
                if (economy == null) economy = game.economy;
                if (notices == null) notices = game.notices;
                if (sections == null) sections = game.sections;
                if (employees == null) employees = game.employees;
                if (upgrades == null) upgrades = game.upgrades;
                if (inventory == null) inventory = game.inventory;
                if (orders == null) orders = game.orders;
                if (sales == null) sales = game.sales;
                if (progression == null) progression = game.progression;
                if (tasks == null) tasks = game.tasks;
                if (license == null) license = game.license;
                game.SaveLoaded += OnSaveLoaded;
            }
            if (tasks == null) tasks = FindFirstObjectByType<TaskManager>(FindObjectsInactive.Include);
            if (tasks == null)
            {
                GameObject host = game != null ? game.gameObject : gameObject;
                tasks = host.GetComponent<TaskManager>();
                if (tasks == null) tasks = host.AddComponent<TaskManager>();
            }
            if (game != null && game.tasks == null) game.tasks = tasks;
            if (tasks != null) tasks.Bind(sections, economy, notices, upgrades, clock);
            if (cameraMovement == null) cameraMovement = FindFirstObjectByType<CameraMovement>();
            if (employeeConfig == null && employees != null) employeeConfig = employees.config;
            if (catalog == null) catalog = FindFirstObjectByType<ProductCatalog>();
            if (catalog == null && orders != null) catalog = orders.catalog;
            if (tutorial == null) tutorial = FindFirstObjectByType<TutorialManager>();
            if (tutorialTargets == null) tutorialTargets = FindFirstObjectByType<TutorialTargetRegistry>();
            if (tutorial != null)
            {
                if (tutorial.hud == null) tutorial.hud = this;
                if (tutorial.targets == null && tutorialTargets != null) tutorial.targets = tutorialTargets;
            }
        }

        void Start()
        {
            EnsureEventSystem();
            if (!InstantiateView()) return;
            if (notices != null) notices.NoticeRaised += OnNotice;
            if (sections != null) sections.Changed += OnStateChangedUI;
            if (employees != null) employees.CountsChanged += OnStateChangedUI;
            if (upgrades != null) upgrades.Changed += OnStateChangedUI;
            if (inventory != null) inventory.Changed += OnStateChangedUI;
            if (tasks != null)
            {
                tasks.TasksChanged += OnTasksChanged;
                tasks.TaskCompleted += OnTaskCompleted;
            }
            if (game != null) game.DayReportReady += ShowDayReport;
            if (game != null) game.GameOver += ShowGameOver;
            if (game != null) game.NewGameStarted += OnNewGameStarted;

            RefreshStatus();
            RefreshTasksPanel();
            if (game != null && game.IsGameOver) ShowGameOver();
            else if (game != null && game.PendingReport != null) ShowDayReport(game.PendingReport);
        }

        void OnDestroy()
        {
            if (notices != null) notices.NoticeRaised -= OnNotice;
            if (sections != null) sections.Changed -= OnStateChangedUI;
            if (employees != null) employees.CountsChanged -= OnStateChangedUI;
            if (upgrades != null) upgrades.Changed -= OnStateChangedUI;
            if (inventory != null) inventory.Changed -= OnStateChangedUI;
            if (tasks != null)
            {
                tasks.TasksChanged -= OnTasksChanged;
                tasks.TaskCompleted -= OnTaskCompleted;
            }
            if (game != null)
            {
                game.DayReportReady -= ShowDayReport;
                game.GameOver -= ShowGameOver;
                game.NewGameStarted -= OnNewGameStarted;
                game.SaveLoaded -= OnSaveLoaded;
            }
        }

        void OnStateChangedUI()
        {
            RefreshPanel();
        }

        void OnTasksChanged()
        {
            RefreshTasksPanel();
        }

        void OnTaskCompleted(TaskDefinition task)
        {
            RefreshTasksPanel();
        }

        void OnSaveLoaded()
        {
            RefreshTasksPanel();
            if (game != null && game.PendingReport != null) ShowDayReport(game.PendingReport);
        }

        void Update()
        {
            RefreshStatus();
            for (int i = _toasts.Count - 1; i >= 0; i--)
            {
                Toast t = _toasts[i];
                if (t.go == null) { _toasts.RemoveAt(i); continue; }
                float remain = t.expiry - Time.unscaledTime;
                if (remain <= 0f)
                {
                    Destroy(t.go);
                    _toasts.RemoveAt(i);
                    continue;
                }
                if (remain < 1f && t.group != null) t.group.alpha = remain;
            }
        }

        void RegisterTutorialTargets()
        {
            if (_view == null) return;
            if (tutorialTargets == null && tutorial != null) tutorialTargets = tutorial.GetComponent<TutorialTargetRegistry>();
            if (tutorialTargets == null) return;

            if (_view.storeButton != null) tutorialTargets.RegisterUI("ui.store", _view.storeButton.GetComponent<RectTransform>());
            if (_view.upgradesTab != null) tutorialTargets.RegisterUI("ui.upgrades_tab", _view.upgradesTab.GetComponent<RectTransform>());
            if (_view.employeesTab != null) tutorialTargets.RegisterUI("ui.employees_tab", _view.employeesTab.GetComponent<RectTransform>());

            HudUpgradesView upgradesView = _view.upgrades;
            if (upgradesView != null)
            {
                if (upgradesView.storageRows != null && upgradesView.storageRows.Length > 0 && upgradesView.storageRows[0] != null)
                    tutorialTargets.RegisterUI("ui.upgrades.storage", upgradesView.storageRows[0].GetComponent<RectTransform>());
                if (upgradesView.licenseStatusText != null)
                    tutorialTargets.RegisterUI("ui.upgrades.license_status", upgradesView.licenseStatusText.GetComponent<RectTransform>());
                if (upgradesView.licenseStage1Row != null)
                    tutorialTargets.RegisterUI("ui.upgrades.license1", upgradesView.licenseStage1Row.GetComponent<RectTransform>());
                if (upgradesView.licenseStage2Row != null)
                    tutorialTargets.RegisterUI("ui.upgrades.license2", upgradesView.licenseStage2Row.GetComponent<RectTransform>());
                if (upgradesView.alcoholSectionPurchaseRow != null)
                    tutorialTargets.RegisterUI("ui.upgrades.alcohol", upgradesView.alcoholSectionPurchaseRow.GetComponent<RectTransform>());
            }

            HudEmployeesView employeesView = _view.employees;
            if (employeesView != null)
            {
                if (employeesView.wagesText != null)
                    tutorialTargets.RegisterUI("ui.employees.wages", employeesView.wagesText.GetComponent<RectTransform>());
                if (employeesView.rows != null && employeesView.rows.Length > 0 && employeesView.rows[0] != null)
                    tutorialTargets.RegisterUI("ui.employees.rows", employeesView.rows[0].GetComponent<RectTransform>());
            }
        }

        bool InstantiateView()
        {
            if (hudPrefab == null)
            {
                Debug.LogError("HUDController needs an authored HUD Canvas prefab assigned.", this);
                enabled = false;
                return false;
            }

            _hudInstance = Instantiate(hudPrefab, transform);
            _view = _hudInstance.GetComponent<HUDView>();
            if (_view == null)
            {
                Debug.LogError("Authored HUD prefab is missing its HUDView component.", this);
                enabled = false;
                return false;
            }

            EnsureTaskPanel();

            EnsureSecondaryStoreTabs();
            if (_view.storeButton != null) _view.storeButton.onClick.AddListener(OpenStore);
            if (_view.modalCloseButton != null) _view.modalCloseButton.onClick.AddListener(ClosePanel);
            if (_view.employeesTab != null) _view.employeesTab.onClick.AddListener(delegate { ShowPanel(PanelKind.Employees); });
            if (_view.upgradesTab != null) _view.upgradesTab.onClick.AddListener(delegate { ShowPanel(PanelKind.Upgrades); });
            if (_view.ordersTab != null) _view.ordersTab.onClick.AddListener(delegate { ShowPanel(PanelKind.Orders); });
            if (_view.inventoryTab != null) _view.inventoryTab.onClick.AddListener(delegate { ShowPanel(PanelKind.Inventory); });
            if (_view.statisticsTab != null) _view.statisticsTab.onClick.AddListener(delegate { ShowPanel(PanelKind.Statistics); });
            if (_view.orders != null)
            {
                if (_view.orders.topSubmitButton != null) _view.orders.topSubmitButton.onClick.AddListener(SubmitSuggestedOrder);
                if (_view.orders.bottomSubmitButton != null) _view.orders.bottomSubmitButton.onClick.AddListener(SubmitCart);
                if (_view.orders.clearCartButton != null) _view.orders.clearCartButton.onClick.AddListener(ClearCart);
            }

            ShowStaticPanel(PanelKind.None);
            if (_view.modalRoot != null) _view.modalRoot.SetActive(false);
            RegisterTutorialTargets();
            return true;
        }

        void RefreshStatus()
        {
            if (_view == null || _view.dayText == null) return;

            int day = clock == null ? 1 : clock.Day;
            float businessHours = clock != null && clock.config != null ? Mathf.Max(1f, clock.config.businessHoursPerDay) : 16f;
            int minuteOfDay = Mathf.FloorToInt((clock == null ? 0f : clock.DayProgress) * businessHours * 60f);
            if (day == _lastDay && minuteOfDay == _lastMinuteOfDay) return;

            _lastDay = day;
            _lastMinuteOfDay = minuteOfDay;
            string time = clock == null ? "12:00 AM" : clock.TimeText;
            _view.dayText.text = "Day " + day + "   " + time;
        }

        void ShowDayReport(DayReport report)
        {
            if (report == null) return;
            if (daySummaryPrefab == null)
            {
                Debug.LogError("HUDController needs an authored Day Summary prefab assigned.", this);
                return;
            }

            if (!_daySummaryOpen)
            {
                _daySummaryOpen = true;
                _buildControllerWasEnabled = buildController != null && buildController.enabled;
                if (buildController != null)
                {
                    // Build mode pauses customer sales. If a day ends while building, clear build mode
                    // before disabling the controller so the next day doesn't resume in a stuck state.
                    if (buildController.IsInBuildMode) buildController.SetBuildMode(false);
                    buildController.enabled = false;
                }
                _cameraMovementWasEnabled = cameraMovement != null && cameraMovement.enabled;
                if (cameraMovement != null) cameraMovement.enabled = false;
            }

            if (_daySummaryInstance == null)
            {
                _daySummaryInstance = Instantiate(daySummaryPrefab, transform);
                _daySummary = _daySummaryInstance.GetComponent<DaySummaryView>();
                if (_daySummary == null)
                {
                    Debug.LogError("Authored Day Summary prefab is missing its DaySummaryView component.", this);
                    Destroy(_daySummaryInstance);
                    _daySummaryInstance = null;
                    _daySummaryOpen = false;
                    if (buildController != null) buildController.enabled = _buildControllerWasEnabled;
                    if (cameraMovement != null) cameraMovement.enabled = _cameraMovementWasEnabled;
                    return;
                }
                if (_daySummary.continueButton != null)
                    _daySummary.continueButton.onClick.AddListener(OnDaySummaryContinue);
            }

            _daySummary.Apply(report);
            _daySummaryInstance.SetActive(true);
        }

        void OnDaySummaryContinue()
        {
            if (_daySummaryInstance != null) _daySummaryInstance.SetActive(false);
            _daySummaryOpen = false;
            if (buildController != null) buildController.enabled = _buildControllerWasEnabled;
            if (cameraMovement != null) cameraMovement.enabled = _cameraMovementWasEnabled;
            if (game != null) game.ContinueToNextDay();
        }

        void ShowGameOver()
        {
            if (_gameOverOpen) return;

            if (_daySummaryInstance != null) _daySummaryInstance.SetActive(false);
            _daySummaryOpen = false;
            ClosePanel();

            if (gameOverPrefab == null)
            {
                Debug.LogError("HUDController needs an authored Game Over prefab assigned.", this);
                return;
            }

            _gameOverOpen = true;
            if (buildController != null)
            {
                buildController.SetBuildMode(false);
                buildController.enabled = false;
            }
            if (cameraMovement != null) cameraMovement.enabled = false;

            if (_gameOverInstance == null)
            {
                _gameOverInstance = Instantiate(gameOverPrefab, transform);
                _gameOver = _gameOverInstance.GetComponent<GameOverView>();
                if (_gameOver == null)
                {
                    Debug.LogError("Authored Game Over prefab is missing its GameOverView component.", this);
                    Destroy(_gameOverInstance);
                    _gameOverInstance = null;
                    _gameOverOpen = false;
                    if (buildController != null) buildController.enabled = true;
                    if (cameraMovement != null) cameraMovement.enabled = true;
                    return;
                }
                if (_gameOver.newGameButton != null)
                    _gameOver.newGameButton.onClick.AddListener(StartNewGame);
            }

            _gameOver.Apply(economy == null ? 0 : economy.Balance);
            _gameOverInstance.SetActive(true);
        }

        void StartNewGame()
        {
            if (game == null) return;
            if (game.save != null) game.save.ResetGame();
            else game.ResetAll();
        }

        void OnNewGameStarted()
        {
            if (_gameOverInstance != null) _gameOverInstance.SetActive(false);
            if (_daySummaryInstance != null) _daySummaryInstance.SetActive(false);
            _gameOverOpen = false;
            _daySummaryOpen = false;
            if (buildController != null) buildController.enabled = true;
            if (cameraMovement != null)
            {
                cameraMovement.enabled = true;
                cameraMovement.zoomEnabled = true;
            }
            RefreshStatus();
            RefreshTasksPanel();
        }

        void OpenStore()
        {
            if (tutorial != null) tutorial.Notify(TutorialIds.StoreOpened);
            ShowPanel(PanelKind.Employees);
        }

        void EnsureSecondaryStoreTabs()
        {
            if (_view == null || _view.modalRoot == null) return;

            Transform window = _view.modalContent != null ? _view.modalContent.parent : null;
            if (window == null && _view.employeesTab != null) window = _view.employeesTab.transform.parent != null ? _view.employeesTab.transform.parent.parent : null;
            if (window == null) return;

            Transform tabs = _view.employeesTab != null ? _view.employeesTab.transform.parent : null;
            if (tabs != null)
            {
                RectTransform tabsRect = tabs as RectTransform;
                if (tabsRect != null && tabsRect.sizeDelta.y < 100f)
                {
                    tabsRect.sizeDelta = new Vector2(tabsRect.sizeDelta.x, 108f);
                    // move existing buttons up slightly
                    MoveTab(_view.employeesTab, new Vector2(-350f, 24f));
                    MoveTab(_view.upgradesTab, new Vector2(0f, 24f));
                    MoveTab(_view.ordersTab, new Vector2(350f, 24f));
                }

                if (_view.inventoryTab == null)
                    _view.inventoryTab = CreateSecondaryTab(tabs, "InventoryTab", "Inventory", new Vector2(-180f, -24f));
                if (_view.statisticsTab == null)
                    _view.statisticsTab = CreateSecondaryTab(tabs, "StatisticsTab", "Statistics", new Vector2(180f, -24f));
            }

            // Shift content down to make room for second tab row.
            if (_view.modalScroll != null)
            {
                RectTransform scrollRect = _view.modalScroll.GetComponent<RectTransform>();
                if (scrollRect != null && scrollRect.offsetMax.y > -150f)
                    scrollRect.offsetMax = new Vector2(scrollRect.offsetMax.x, -196f);
            }

            if (_view.inventoryPanel == null)
                _view.inventoryPanel = CreateInventoryPanel();
            if (_view.statisticsPanel == null)
                _view.statisticsPanel = CreateStatisticsPanel();
        }

        static void MoveTab(Button button, Vector2 pos)
        {
            if (button == null) return;
            RectTransform rect = button.GetComponent<RectTransform>();
            if (rect != null) rect.anchoredPosition = pos;
        }

        Button CreateSecondaryTab(Transform parent, string name, string label, Vector2 anchoredPos)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = new Vector2(320f, 42f);
            Image image = go.GetComponent<Image>();
            image.color = InactiveTab;
            Button button = go.GetComponent<Button>();
            button.targetGraphic = image;

            GameObject textGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(go.transform, false);
            RectTransform textRect = textGo.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            Text text = textGo.GetComponent<Text>();
            text.text = label;
            text.alignment = TextAnchor.MiddleCenter;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 30;
            text.color = Light;
            return button;
        }

        GameObject CreateInventoryPanel()
        {
            if (_view == null || _view.modalContent == null) return null;
            GameObject panel = CreatePanelRoot("Inventory Panel", _view.modalContent);
            HudInventoryView view = panel.AddComponent<HudInventoryView>();

            CreateHeaderRow(panel.transform, "Product", "Storage", "Shelf/Ready", "Total");
            List<HudInventoryRowView> rows = new List<HudInventoryRowView>();
            if (catalog != null)
            {
                for (int i = 0; i < catalog.products.Count; i++)
                {
                    ProductInfo p = catalog.products[i];
                    if (p == null) continue;
                    rows.Add(CreateInventoryRow(panel.transform, p.displayName));
                }
            }
            view.rows = rows.ToArray();
            _view.inventory = view;
            panel.SetActive(false);
            return panel;
        }

        GameObject CreateStatisticsPanel()
        {
            if (_view == null || _view.modalContent == null) return null;
            GameObject panel = CreatePanelRoot("Statistics Panel", _view.modalContent);
            HudStatisticsView view = panel.AddComponent<HudStatisticsView>();

            List<Text> headings = new List<Text>();
            List<HudRowView> rows = new List<HudRowView>();

            // Use Upgrades-tab style: section title rows followed by stat rows.
            AddStatsSection(panel.transform, "Employees / Store", headings, rows, new[]
            {
                "Checkout", "Storage", "Butcher", "Bakery", "Deli", "Alcohol"
            });

            view.sectionHeadings = headings.ToArray();
            view.rows = rows.ToArray();

            GameObject summary = new GameObject("Summary", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            summary.transform.SetParent(panel.transform, false);
            LayoutElement le = summary.GetComponent<LayoutElement>();
            le.preferredHeight = 48f;
            Text summaryText = summary.GetComponent<Text>();
            summaryText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            summaryText.fontSize = 22;
            summaryText.alignment = TextAnchor.MiddleLeft;
            summaryText.color = Light;
            summaryText.text = "";
            view.summaryText = summaryText;

            _view.statistics = view;
            panel.SetActive(false);
            return panel;
        }

        void AddStatsSection(Transform parent, string title, List<Text> headings, List<HudRowView> rows, string[] labels)
        {
            headings.Add(CreateSectionHeading(parent, title));
            for (int i = 0; i < labels.Length; i++)
                rows.Add(CreateStatRow(parent, labels[i]));
        }

        Text CreateSectionHeading(Transform parent, string title)
        {
            GameObject go = new GameObject("Heading_" + title, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = new Color(0.18f, 0.20f, 0.24f, 1f);
            LayoutElement le = go.GetComponent<LayoutElement>();
            le.preferredHeight = 42f;
            Text text = CreateText(go.transform, "Label", title, 24, FontStyle.Bold, Light, TextAnchor.MiddleLeft, new Vector2(16f, 0f), new Vector2(-16f, 0f));
            return text;
        }

        HudRowView CreateStatRow(Transform parent, string label)
        {
            GameObject go = new GameObject("Stat_" + label, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = Dark;
            LayoutElement le = go.GetComponent<LayoutElement>();
            le.preferredHeight = 48f;

            HudRowView row = go.AddComponent<HudRowView>();
            row.background = go.GetComponent<Image>();
            row.label = CreateText(go.transform, "Label", label, 22, FontStyle.Normal, Light, TextAnchor.MiddleLeft, new Vector2(16f, 0f), new Vector2(-260f, 0f));
            row.priceText = CreateText(go.transform, "Value", "", 22, FontStyle.Normal, Light, TextAnchor.MiddleRight, new Vector2(0f, 0f), new Vector2(-16f, 0f));
            row.priceText.rectTransform.anchorMin = new Vector2(0f, 0f);
            row.priceText.rectTransform.anchorMax = new Vector2(1f, 1f);
            row.priceText.rectTransform.offsetMin = new Vector2(16f, 0f);
            row.priceText.rectTransform.offsetMax = new Vector2(-16f, 0f);
            // hide unused buttons by leaving null
            return row;
        }

        GameObject CreatePanelRoot(string name, Transform parent)
        {
            GameObject panel = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            panel.transform.SetParent(parent, false);
            RectTransform rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(0f, 0f);

            VerticalLayoutGroup layout = panel.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(0, 0, 6, 6);
            layout.spacing = 0;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            ContentSizeFitter fitter = panel.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return panel;
        }

        void CreateHeaderRow(Transform parent, string c1, string c2, string c3, string c4)
        {
            GameObject row = new GameObject("Header", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            row.GetComponent<Image>().color = new Color(0.18f, 0.20f, 0.24f, 1f);
            row.GetComponent<LayoutElement>().preferredHeight = 48f;
            CreateHeaderCell(row.transform, c1, 16f, 420f, TextAnchor.MiddleLeft);
            CreateHeaderCell(row.transform, c2, 430f, 180f, TextAnchor.MiddleCenter);
            CreateHeaderCell(row.transform, c3, 620f, 200f, TextAnchor.MiddleCenter);
            CreateHeaderCell(row.transform, c4, 830f, 220f, TextAnchor.MiddleCenter);
        }

        void CreateHeaderCell(Transform parent, string label, float x, float width, TextAnchor anchor)
        {
            GameObject go = new GameObject(label, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(x, 0f);
            rect.sizeDelta = new Vector2(width, 0f);
            Text text = go.GetComponent<Text>();
            text.text = label;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 30;
            text.fontStyle = FontStyle.Bold;
            text.color = Light;
            text.alignment = anchor;
        }

        HudInventoryRowView CreateInventoryRow(Transform parent, string name)
        {
            GameObject row = new GameObject("Inv_" + name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            Image bg = row.GetComponent<Image>();
            bg.color = Dark;
            row.GetComponent<LayoutElement>().preferredHeight = 48f;
            HudInventoryRowView view = row.AddComponent<HudInventoryRowView>();
            view.background = bg;
            view.nameText = CreateCell(row.transform, "Name", name, 16f, 420f, TextAnchor.MiddleLeft);
            view.storageText = CreateCell(row.transform, "Storage", "0", 430f, 180f, TextAnchor.MiddleCenter);
            view.shelfText = CreateCell(row.transform, "Shelf", "0", 620f, 200f, TextAnchor.MiddleCenter);
            view.totalText = CreateCell(row.transform, "Total", "0", 830f, 220f, TextAnchor.MiddleCenter);
            return view;
        }

        Text CreateCell(Transform parent, string name, string value, float x, float width, TextAnchor anchor)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(x, 0f);
            rect.sizeDelta = new Vector2(width, 0f);
            Text text = go.GetComponent<Text>();
            text.text = value;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 30;
            text.color = Light;
            text.alignment = anchor;
            return text;
        }

        Text CreateText(Transform parent, string name, string value, int fontSize, FontStyle style, Color color, TextAnchor anchor, Vector2 offsetMin, Vector2 offsetMax)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            Text text = go.GetComponent<Text>();
            text.text = value;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = color;
            text.alignment = anchor;
            return text;
        }

        void ShowPanel(PanelKind kind)
        {
            if (_view == null || _view.modalRoot == null) return;

            _openPanel = kind;
            _view.modalRoot.SetActive(true);
            if (cameraMovement != null) cameraMovement.zoomEnabled = false;
            ApplyTabColors(kind);
            ShowStaticPanel(kind);
            RefreshPanel();
            if (_view.modalScroll != null) _view.modalScroll.verticalNormalizedPosition = 1f;

            if (tutorial != null)
            {
                if (kind == PanelKind.Upgrades)
                {
                    tutorial.Notify(TutorialIds.UpgradesOpened);
                    tutorial.Notify(TutorialIds.AlcoholOpened);
                }
                else if (kind == PanelKind.Employees)
                {
                    tutorial.Notify(TutorialIds.EmployeesOpened);
                }
            }
        }

        void EnsureTaskPanel()
        {
            if (_view == null) return;

            if (_view.tasks == null)
            {
                _view.tasks = _view.GetComponentInChildren<HudTasksView>(true);
                if (_view.tasks != null && _view.tasksPanel == null)
                    _view.tasksPanel = _view.tasks.gameObject;
            }

            if (_view.tasks == null)
            {
#if UNITY_EDITOR
                // Editor-only recovery so Play Mode works before setup rewires the HUD prefab.
                // Permanent fix: run Tools > Supermarket > Final Game > Setup Final Game to
                // embed/wire the TasksPanel prefab instance inside TycoonHUD.prefab (option 2).
                GameObject prefab = FindTasksPanelPrefabAssetForEditor();
                if (prefab != null)
                {
                    GameObject panel = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab, _view.transform);
                    panel.name = prefab.name;
                    PositionTaskPanel(panel.GetComponent<RectTransform>());
                    if (_view.noticesContainer != null)
                        panel.transform.SetSiblingIndex(_view.noticesContainer.GetSiblingIndex());
                    _view.tasks = panel.GetComponent<HudTasksView>();
                    _view.tasksPanel = panel;
                    Debug.LogWarning("HUD was missing TasksPanel prefab instance; instantiated it for this session. Run Tools > Supermarket > Final Game > Setup Final Game to embed it into TycoonHUD.prefab.", this);
                    RefreshTasksPanel();
                    return;
                }
#endif
                Debug.LogError("HUD is missing a TasksPanel prefab instance. Run Tools > Supermarket > Final Game > Setup Final Game, or add Assets/_Prefabs/UI/TasksPanel.prefab to TycoonHUD.prefab and wire HUDView.tasks/tasksPanel.", this);
                return;
            }

            if (_view.tasksPanel == null) _view.tasksPanel = _view.tasks.gameObject;
            RefreshTasksPanel();
        }

        static void PositionTaskPanel(RectTransform rect)
        {
            if (rect == null) return;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(20f, -20f);
        }

#if UNITY_EDITOR
        static GameObject FindTasksPanelPrefabAssetForEditor()
        {
            string[] guids = UnityEditor.AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Prefabs/UI" });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guids[i]);
                GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null && prefab.GetComponent<HudTasksView>() != null)
                    return prefab;
            }
            return null;
        }
#endif

        void ClosePanel()
        {
            _openPanel = PanelKind.None;
            if (_view != null && _view.modalRoot != null) _view.modalRoot.SetActive(false);
            if (cameraMovement != null) cameraMovement.zoomEnabled = true;
        }

        void ShowStaticPanel(PanelKind kind)
        {
            if (_view == null) return;

            if (_view.employeesPanel != null) _view.employeesPanel.SetActive(kind == PanelKind.Employees);
            if (_view.upgradesPanel != null) _view.upgradesPanel.SetActive(kind == PanelKind.Upgrades);
            if (_view.ordersPanel != null) _view.ordersPanel.SetActive(kind == PanelKind.Orders);
            if (_view.inventoryPanel != null) _view.inventoryPanel.SetActive(kind == PanelKind.Inventory);
            if (_view.statisticsPanel != null) _view.statisticsPanel.SetActive(kind == PanelKind.Statistics);
        }

        void ApplyTabColors(PanelKind kind)
        {
            SetTabColor(_view.employeesTab, kind == PanelKind.Employees);
            SetTabColor(_view.upgradesTab, kind == PanelKind.Upgrades);
            SetTabColor(_view.ordersTab, kind == PanelKind.Orders);
            SetTabColor(_view.inventoryTab, kind == PanelKind.Inventory);
            SetTabColor(_view.statisticsTab, kind == PanelKind.Statistics);
        }

        static void SetTabColor(Button button, bool selected)
        {
            if (button == null) return;
            Image image = button.targetGraphic as Image;
            if (image == null) image = button.GetComponent<Image>();
            if (image != null) image.color = selected ? Accent : InactiveTab;
        }

        void RefreshTasksPanel()
        {
            if (_view == null || _view.tasks == null) return;

            HudTasksView view = _view.tasks;
            if (view.listContainer != null)
            {
                for (int i = view.listContainer.childCount - 1; i >= 0; i--)
                {
                    Transform child = view.listContainer.GetChild(i);
                    if (view.rowTemplate != null && child.gameObject == view.rowTemplate) continue;
                    Destroy(child.gameObject);
                }
            }

            IReadOnlyList<TaskDefinition> defs = tasks == null ? null : tasks.Definitions;
            int total = defs == null ? 0 : defs.Count;
            int completed = tasks == null ? 0 : tasks.CompletedCount;
            string title = tasks == null ? "Tasks" : tasks.CurrentSetTitle;
            if (view.headingText != null)
                view.headingText.text = title + " (" + completed + "/" + total + ")";

            if (defs == null || view.rowTemplate == null || view.listContainer == null) return;

            for (int i = 0; i < defs.Count; i++)
            {
                TaskDefinition task = defs[i];
                if (task == null) continue;

                GameObject rowObj = Instantiate(view.rowTemplate, view.listContainer);
                rowObj.name = "Task_" + task.id;
                rowObj.SetActive(true);

                HudTaskRowView row = rowObj.GetComponent<HudTaskRowView>();
                bool done = tasks.IsComplete(task.id);

                if (row != null)
                {
                    if (row.titleText != null) row.titleText.text = string.IsNullOrWhiteSpace(task.title) ? task.id : task.title;
                    if (row.descriptionText != null) row.descriptionText.text = task.description ?? string.Empty;
                    if (row.rewardText != null) row.rewardText.text = task.reward > 0 ? "+$" + task.reward : string.Empty;
                    if (row.statusText != null)
                    {
                        row.statusText.text = done ? "Done" : "Active";
                        row.statusText.color = done ? Accent : Warn;
                    }
                    if (row.background != null) row.background.color = done ? new Color(0.11f, 0.18f, 0.14f, 0.95f) : new Color(0.12f, 0.14f, 0.18f, 0.95f);
                    if (row.titleText != null) row.titleText.color = done ? Accent : Light;
                    if (row.descriptionText != null) row.descriptionText.color = done ? new Color(0.72f, 0.8f, 0.74f, 1f) : new Color(0.78f, 0.82f, 0.86f, 1f);
                }
            }
        }

        void RefreshPanel()
        {
            if (_view == null || _openPanel == PanelKind.None) return;

            switch (_openPanel)
            {
                case PanelKind.Employees: RefreshEmployeesPanel(); break;
                case PanelKind.Upgrades: RefreshUpgradesPanel(); break;
                case PanelKind.Orders: RefreshOrdersPanel(); break;
                case PanelKind.Inventory: RefreshInventoryPanel(); break;
                case PanelKind.Statistics: RefreshStatisticsPanel(); break;
            }
        }

        void RefreshEmployeesPanel()
        {
            HudEmployeesView view = _view.employees;
            if (view == null) return;

            HudRowView[] rows = view.rows;
            for (int i = 0; i < EmployeeRoles.Length; i++)
            {
                if (rows == null || i >= rows.Length) break;
                HudRowView row = rows[i];
                if (row == null) continue;

                EmployeeRole role = EmployeeRoles[i];
                bool roleUnlocked = employees != null && employees.IsRoleUnlocked(role);
                string label = employees == null
                    ? EmployeeLabels[i]
                    : EmployeeLabels[i] + "   " + employees.Count(role) + " / " + employees.Max(role) +
                      "   $" + Wage(role) + "/day" + (roleUnlocked ? string.Empty : "   (locked)");
                SetRowLabel(row, label, true);

                ShowButton(row.leftButton);
                ConfigureButton(row.leftButton, row.leftLabel, "-", NeutralButton,
                    employees == null ? null : delegate { employees.TryFire(role); RefreshPanel(); }, employees != null && employees.Count(role) > 0);

                ShowButton(row.rightButton);
                // Section staff cannot be hired until their section is unlocked.
                ConfigureButton(row.rightButton, row.rightLabel, "+", Accent,
                    employees == null ? null : delegate { employees.TryHire(role); RefreshPanel(); }, employees != null && roleUnlocked);
            }

            if (view.wagesText != null)
            {
                view.wagesText.text = "Daily wages: $" + (employees == null ? 0 : employees.DailyWages) + " / day";
            }
        }

        int Wage(EmployeeRole role)
        {
            return WageFor(employeeConfig, role);
        }

        /// <summary>Reads the configured daily wage for one staffable role.</summary>
        public static int WageFor(EmployeeConfig config, EmployeeRole role)
        {
            return config == null ? 0 : config.WageFor(role);
        }

        IReadOnlyList<ProductInfo> OrderableProducts()
        {
            if (orders != null) return orders.OrderableProducts;
            if (catalog == null || catalog.products == null) return null;
            return catalog.products;
        }

        ProductInfo FindOrderableProduct(string productId)
        {
            IReadOnlyList<ProductInfo> products = OrderableProducts();
            if (products == null || string.IsNullOrEmpty(productId)) return null;
            for (int i = 0; i < products.Count; i++)
            {
                ProductInfo p = products[i];
                if (p != null && p.id == productId) return p;
            }
            return null;
        }

        void RefreshOrdersPanel()
        {
            HudOrdersView view = _view.orders;
            if (view == null) return;

            PruneCart();

            Dictionary<string, int> suggested = BuildSuggestedCart();
            int suggestedTotal = CartTotal(suggested);
            int cartTotal = CartTotal(_cart);
            bool hasCustomCartItems = HasCustomCartItems();

            SetSuggestedOrderSummary(view.topTotalText, view.topSubmitButton, suggestedTotal, suggested.Count > 0, hasCustomCartItems);
            SetCartOrderSummary(view.bottomTotalText, view.bottomSubmitButton, view.clearCartButton, cartTotal);

            if (view.rows == null) return;

            IReadOnlyList<ProductInfo> products = OrderableProducts();
            for (int i = 0; i < view.rows.Length; i++)
            {
                HudOrderRowView row = view.rows[i];
                if (row == null) continue;

                ProductInfo product = products != null && i < products.Count ? products[i] : null;
                bool available = product != null && orders != null;
                if (!available)
                {
                    row.gameObject.SetActive(false);
                    continue;
                }
                row.gameObject.SetActive(true);

                bool canOrder = orders.CanOrderProduct(product) && IsSectionUnlocked(product.section);
                if (!canOrder && _cart.ContainsKey(product.id)) _cart.Remove(product.id);

                int suggestion = orders.SuggestQuantity(product.id);
                int cartCount = 0;
                _cart.TryGetValue(product.id, out cartCount);

                if (row.nameText != null)
                {
                    row.nameText.text = product.displayName + "  ($" + product.unitCost.ToString("0.00") + ")";
                    row.nameText.color = canOrder ? Light : DisabledText;
                }
                if (row.costText != null)
                {
                    row.costText.text = "Suggested: " + suggestion;
                    row.costText.color = canOrder ? Light : DisabledText;
                }
                if (row.quantityInput != null)
                {
                    // Never overwrite an in-progress edit: refreshes happen on
                    // inventory/staff changes while the player is typing.
                    string suggestedText = suggestion.ToString();
                    if (!row.quantityInput.isFocused && row.quantityInput.text != suggestedText)
                        row.quantityInput.text = suggestedText;
                    row.quantityInput.interactable = canOrder;
                }
                if (row.suggestionText != null)
                {
                    row.suggestionText.text = "In cart: " + cartCount;
                    row.suggestionText.color = canOrder ? (cartCount > 0 ? Accent : Light) : DisabledText;
                }
                if (row.background != null) row.background.color = canOrder ? Dark : Disabled;

                string id = product.id;
                InputField input = row.quantityInput;
                if (row.orderButton != null)
                {
                    row.orderButton.interactable = canOrder;
                    Image image = row.orderButton.targetGraphic as Image;
                    if (image == null) image = row.orderButton.GetComponent<Image>();
                    if (image != null) image.color = canOrder ? Accent : Disabled;
                    row.orderButton.onClick.RemoveAllListeners();
                    if (canOrder) row.orderButton.onClick.AddListener(delegate { AddToCart(id, input); });
                }

            }
        }

        void SetSuggestedOrderSummary(Text totalText, Button submitButton, int total, bool hasSuggestions, bool hasCustomCartItems)
        {
            bool affordable = economy == null || economy.CanAfford(total);
            if (totalText != null)
            {
                totalText.text = "Total Cost: $" + total;
                totalText.color = TotalCostColor(affordable && hasSuggestions);
            }
            if (submitButton != null)
            {
                bool enabled = hasSuggestions && !hasCustomCartItems && affordable;
                ConfigureButton(submitButton, ButtonLabel(submitButton), "Buy", Accent,
                    SubmitSuggestedOrder, enabled);
            }
        }

        void SetCartOrderSummary(Text totalText, Button submitButton, Button clearButton, int total)
        {
            bool affordable = economy == null || economy.CanAfford(total);
            if (totalText != null)
            {
                totalText.text = "Total Cost: $" + total;
                totalText.color = TotalCostColor(affordable);
            }
            if (submitButton != null)
            {
                ConfigureButton(submitButton, ButtonLabel(submitButton), "Buy", Accent,
                    SubmitCart, _cart.Count > 0 && affordable);
            }
            if (clearButton != null)
            {
                ConfigureButton(clearButton, ButtonLabel(clearButton), "Clear Cart", NeutralButton,
                    ClearCart, _cart.Count > 0);
            }
        }

        // Bounds keep typed quantities from overflowing cart totals/costs.
        const int MaxOrderQuantityPerProduct = 100000;
        const int MaxCartQuantityPerProduct = 1000000;

        void AddToCart(string productId, InputField field)
        {
            int quantity = 0;
            if (field != null) int.TryParse(field.text, out quantity);
            if (quantity <= 0) return;
            if (quantity > MaxOrderQuantityPerProduct) quantity = MaxOrderQuantityPerProduct;

            int current;
            _cart.TryGetValue(productId, out current);
            long total = (long)current + quantity;
            _cart[productId] = total > MaxCartQuantityPerProduct ? MaxCartQuantityPerProduct : (int)total;
            RefreshPanel();
        }

        void SubmitSuggestedOrder()
        {
            if (orders == null || HasCustomCartItems()) return;
            Dictionary<string, int> suggested = BuildSuggestedCart();
            if (suggested.Count == 0) return;

            int total = CartTotal(suggested);
            if (economy != null && !economy.CanAfford(total)) return;

            foreach (KeyValuePair<string, int> pair in suggested)
                orders.TryPlaceOrder(pair.Key, pair.Value);

            RefreshPanel();
        }

        void SubmitCart()
        {
            if (_cart.Count == 0 || orders == null) return;
            int total = CartTotal(_cart);
            if (economy != null && !economy.CanAfford(total)) return;

            Dictionary<string, int> snapshot = new Dictionary<string, int>(_cart);
            // Remove only entries that were actually ordered. Clearing the
            // whole cart (or keeping it whole) after a partial failure would
            // either lose unpaid items or double-order the paid ones.
            List<string> succeeded = new List<string>();
            foreach (KeyValuePair<string, int> pair in snapshot)
            {
                if (orders.TryPlaceOrder(pair.Key, pair.Value)) succeeded.Add(pair.Key);
            }

            for (int i = 0; i < succeeded.Count; i++) _cart.Remove(succeeded[i]);
            RefreshPanel();
        }

        void ClearCart()
        {
            if (_cart.Count == 0) return;
            _cart.Clear();
            RefreshPanel();
        }

        Dictionary<string, int> BuildSuggestedCart()
        {
            Dictionary<string, int> suggested = new Dictionary<string, int>();
            IReadOnlyList<ProductInfo> products = OrderableProducts();
            if (products == null || orders == null) return suggested;

            for (int i = 0; i < products.Count; i++)
            {
                ProductInfo product = products[i];
                if (product == null || string.IsNullOrEmpty(product.id)) continue;
                if (!orders.CanOrderProduct(product) || !IsSectionUnlocked(product.section)) continue;
                int quantity = orders.SuggestQuantity(product.id);
                if (quantity <= 0) continue;
                suggested[product.id] = quantity;
            }

            return suggested;
        }

        bool HasCustomCartItems()
        {
            return _cart.Count > 0;
        }

        int CartTotal(Dictionary<string, int> cart)
        {
            if (orders == null || cart == null) return 0;
            // Saturate instead of overflowing into a bogus affordable total.
            long total = 0;
            foreach (KeyValuePair<string, int> pair in cart)
            {
                total += orders.OrderCost(pair.Key, pair.Value);
                if (total > int.MaxValue) return int.MaxValue;
            }
            return (int)total;
        }

        void PruneCart()
        {
            if (_cart.Count == 0 || orders == null) return;
            List<string> ids = new List<string>(_cart.Keys);
            for (int i = 0; i < ids.Count; i++)
            {
                ProductInfo product = FindOrderableProduct(ids[i]);
                if (product == null || !orders.CanOrderProduct(product) || !IsSectionUnlocked(product.section))
                    _cart.Remove(ids[i]);
            }
        }

        void RefreshInventoryPanel()
        {
            HudInventoryView view = _view == null ? null : _view.inventory;
            if (view == null || catalog == null) return;
            if (inventory != null) inventory.EnsureProductSlots();
            if ((view.rows == null || view.rows.Length == 0) && view.transform != null)
            {
                // Lazy build if catalog wasn't ready during setup.
                List<HudInventoryRowView> rows = new List<HudInventoryRowView>();
                // remove old non-header rows except header
                // rebuild simply by appending missing rows
                for (int i = 0; i < catalog.products.Count; i++)
                {
                    ProductInfo p = catalog.products[i];
                    if (p == null) continue;
                    rows.Add(CreateInventoryRow(view.transform, p.displayName));
                }
                view.rows = rows.ToArray();
            }
            if (view.rows == null) return;

            for (int i = 0; i < view.rows.Length && i < catalog.products.Count; i++)
            {
                HudInventoryRowView row = view.rows[i];
                ProductInfo p = catalog.products[i];
                if (row == null || p == null) continue;
                if (row.nameText != null) row.nameText.text = p.displayName;

                int storageCount = inventory == null ? 0 : inventory.StorageCount(p.id);
                int shelfCount = p.kind == ProductKind.Finished
                    ? (inventory == null ? 0 : inventory.FinishedCount(p.id))
                    : (inventory == null ? 0 : inventory.ShelfCount(p.id));
                int total = storageCount + shelfCount;

                if (row.storageText != null) row.storageText.text = storageCount.ToString();
                if (row.shelfText != null) row.shelfText.text = shelfCount.ToString();
                if (row.totalText != null) row.totalText.text = total.ToString();

                bool unlocked = IsSectionUnlocked(p.section);
                Color c = unlocked ? Light : DisabledText;
                if (row.nameText != null) row.nameText.color = c;
                if (row.storageText != null) row.storageText.color = c;
                if (row.shelfText != null) row.shelfText.color = c;
                if (row.totalText != null) row.totalText.color = c;
            }
        }

        void RefreshStatisticsPanel()
        {
            HudStatisticsView view = _view == null ? null : _view.statistics;
            if (view == null || view.rows == null) return;

            // Rows are in this fixed order (matches CreateStatisticsPanel).
            string[] labels = {
                "Checkout", "Storage", "Butcher", "Bakery", "Deli", "Alcohol"
            };
            string[] values = {
                StatCheckout(),
                StatStorage(),
                StatSection(StoreSectionType.Butcher, EmployeeRole.Butcher),
                StatSection(StoreSectionType.Bakery, EmployeeRole.Bakery),
                StatSection(StoreSectionType.Deli, EmployeeRole.Deli),
                StatAlcohol()
            };

            for (int i = 0; i < view.rows.Length && i < labels.Length; i++)
            {
                HudRowView row = view.rows[i];
                if (row == null) continue;
                SetRowLabel(row, labels[i], true);
                if (row.priceText != null)
                {
                    row.priceText.gameObject.SetActive(true);
                    row.priceText.text = values[i];
                    row.priceText.color = Light;
                }
                HideButton(row.leftButton);
                HideButton(row.rightButton);
            }

            if (view.summaryText != null)
            {
                int totalUnits = 0;
                if (inventory != null && catalog != null)
                {
                    for (int i = 0; i < catalog.products.Count; i++)
                    {
                        ProductInfo p = catalog.products[i];
                        if (p == null) continue;
                        totalUnits += inventory.StorageCount(p.id);
                        totalUnits += p.kind == ProductKind.Finished ? inventory.FinishedCount(p.id) : inventory.ShelfCount(p.id);
                    }
                }
                view.summaryText.text = "  Total units in store: " + totalUnits;
            }
        }

        string StatCheckout()
        {
            int lanes = sections == null ? 0 : sections.CheckoutLanes;
            int staff = employees == null ? 0 : employees.Count(EmployeeRole.Checkout);
            int cap = sales == null ? 0 : sales.CheckoutCapacity();
            return "Lanes " + lanes + "   Staff " + staff + "   Capacity " + cap + "/day";
        }

        string StatStorage()
        {
            int zones = sections == null ? 0 : sections.LoadingZones;
            int stockers = employees == null ? 0 : employees.Count(EmployeeRole.Stocker);
            int unloaders = employees == null ? 0 : employees.Count(EmployeeRole.Unloader);
            return "Zones " + zones + "   Unloaders " + unloaders + "   Stockers " + stockers;
        }

        string StatSection(StoreSectionType section, EmployeeRole role)
        {
            bool unlocked = IsSectionUnlocked(section);
            if (!unlocked) return "Locked";
            int staff = employees == null ? 0 : employees.Count(role);
            int level = upgrades == null ? 1 : upgrades.GetLevel(UpgradeSystem.EquipmentKey(section));
            int used = inventory == null ? 0 : inventory.FinishedUsed(section);
            int cap = inventory == null ? 0 : inventory.FinishedCapacity(section);
            return "Staff " + staff + "   Equip Lv " + level + "   Storage " + used + " / " + cap;
        }

        string StatAlcohol()
        {
            bool unlocked = IsSectionUnlocked(StoreSectionType.Alcohol);
            string licenseStatus = LicenseStatus(license);
            if (!unlocked) return "Locked   License " + licenseStatus;
            int storage = upgrades == null ? 0 : upgrades.TotalShelfCapacity(StoreSectionType.Alcohol);
            return "License " + licenseStatus + "   Storage Cap " + storage;
        }

        void RefreshUpgradesPanel()
        {
            HudUpgradesView view = _view.upgrades;
            if (view == null) return;

            for (int i = 0; i < UpgradeSections.Length; i++)
            {
                StoreSectionType section = UpgradeSections[i];
                bool unlocked = IsSectionUnlocked(section);
                HudRowView title = view.sectionRows != null && i < view.sectionRows.Length ? view.sectionRows[i] : null;
                RefreshSectionTitle(title, section, unlocked);
            }

            RefreshStorageSection(view, IsSectionUnlocked(StoreSectionType.Storage));
            RefreshSectionPair(view.butcherRows, "Equipment Upgrade", UpgradeSystem.ButcherKey,
                upgrades == null ? null : upgrades.ButcherProfile, UpgradeSystem.ButcherStorageKey,
                upgrades == null ? null : upgrades.ButcherStorageProfile, StoreSectionType.Butcher);
            RefreshSectionPair(view.bakeryRows, "Equipment Upgrade", UpgradeSystem.BakeryKey,
                upgrades == null ? null : upgrades.BakeryProfile, UpgradeSystem.BakeryStorageKey,
                upgrades == null ? null : upgrades.BakeryStorageProfile, StoreSectionType.Bakery);
            RefreshSectionPair(view.deliRows, "Equipment Upgrade", UpgradeSystem.DeliKey,
                upgrades == null ? null : upgrades.DeliProfile, UpgradeSystem.DeliStorageKey,
                upgrades == null ? null : upgrades.DeliStorageProfile, StoreSectionType.Deli);
            RefreshAlcoholSection(view, IsSectionUnlocked(StoreSectionType.Alcohol));
        }

        void RefreshSectionTitle(HudRowView row, StoreSectionType section, bool unlocked)
        {
            if (row == null) return;

            if (row.label != null)
            {
                row.label.text = section.ToString();
                row.label.color = TitleColor(section, unlocked);
            }
            HideButton(row.leftButton);

            if (row.priceText != null)
            {
                row.priceText.gameObject.SetActive(!unlocked);
                row.priceText.text = "$" + (sections == null ? 0 : sections.UnlockCost(section));
                row.priceText.color = unlocked ? DisabledText : Light;
            }

            if (unlocked)
            {
                HideButton(row.rightButton);
                return;
            }

            ShowButton(row.rightButton);
            StoreSectionType captured = section;
            ConfigureButton(row.rightButton, row.rightLabel, "Buy", Accent, delegate
            {
                if (progression != null) progression.TryUnlockSection(captured);
                else if (sections != null) sections.TryUnlock(captured);
                RefreshPanel();
            }, true);
        }

        Color TitleColor(StoreSectionType section, bool unlocked)
        {
            if (section == StoreSectionType.Alcohol && license != null && !license.IsApproved &&
                license.Stage != LicenseStage.NotStarted)
                return Yellow;
            return unlocked ? Accent : Red;
        }

        void RefreshStorageSection(HudUpgradesView view, bool unlocked)
        {
            if (view.storageInfoText != null)
            {
                view.storageInfoText.gameObject.SetActive(true);
                view.storageInfoText.text = "Loading zones: " + (sections == null ? 1 : sections.LoadingZones) + " / " +
                    (sections == null ? 3 : sections.MaxLoadingZones);
                view.storageInfoText.color = unlocked ? Light : DisabledText;
            }

            HudRowView[] rows = view.storageRows;
            if (rows == null) return;

            int zones = sections == null ? 1 : sections.LoadingZones;
            int maxZones = sections == null ? 3 : sections.MaxLoadingZones;
            int expandCost = sectionConfig == null ? 300 : Mathf.Max(0, sectionConfig.loadingZoneCost);
            if (rows.Length > 0)
            {
                HudRowView expand = rows[0];
                RefreshPurchaseRow(expand, "Add loading zone", expandCost, unlocked && zones < maxZones,
                    Accent, delegate { if (sections != null) sections.TryExpandLoadingZone(); RefreshPanel(); });
            }

            UpgradeProfile profile = upgrades == null ? null : upgrades.LoadingZoneProfile;
            if (rows.Length > 1)
                ApplyUpgradeRow(rows[1], "Loading Zone 1 Upgrade", UpgradeSystem.LoadingZoneKeyPrefix + "0", profile, unlocked);
            if (rows.Length > 2)
                ApplyUpgradeRow(rows[2], "Loading Zone 2 Upgrade", UpgradeSystem.LoadingZoneKeyPrefix + "1", profile,
                    unlocked && zones >= 2);
            if (rows.Length > 3)
                ApplyUpgradeRow(rows[3], "Loading Zone 3 Upgrade", UpgradeSystem.LoadingZoneKeyPrefix + "2", profile,
                    unlocked && zones >= 3);
            if (rows.Length > 4)
                ApplyUpgradeRow(rows[4], "Storage Shelves Upgrade", UpgradeSystem.StorageShelfKeyPrefix + "0",
                    upgrades == null ? null : upgrades.StorageShelfProfile, unlocked);
        }

        void RefreshSectionPair(HudRowView[] rows, string equipmentLabel, string equipmentKey, UpgradeProfile equipmentProfile,
            string storageKey, UpgradeProfile storageProfile, StoreSectionType section)
        {
            if (rows == null) return;
            bool unlocked = IsSectionUnlocked(section);
            if (rows.Length > 0) ApplyUpgradeRow(rows[0], equipmentLabel, equipmentKey, equipmentProfile, unlocked);
            if (rows.Length > 1)
            {
                int capacity = upgrades == null ? -1 : upgrades.SectionStorageCapacity(section);
                ApplyUpgradeRow(rows[1], "Storage Upgrade", storageKey, storageProfile, unlocked, capacity);
            }
        }

        void ApplyUpgradeRow(HudRowView row, string label, string key, UpgradeProfile profile, bool enabled,
            int capacity = -1)
        {
            if (row == null) return;
            row.gameObject.SetActive(true);

            int level = upgrades == null ? 1 : upgrades.GetLevel(key);
            bool maxed = upgrades == null || profile == null || level >= UpgradeProfile.MaxLevel;
            bool canUpgrade = enabled && !maxed && upgrades != null && profile != null;

            string text = label + "   Lv " + level + " / " + UpgradeProfile.MaxLevel;
            if (capacity >= 0) text += "   (Cap " + capacity + ")";
            SetRowLabel(row, text, enabled);
            SetPrice(row.priceText, profile == null ? "-" : "$" + profile.CostForNextLevel(level), enabled, !maxed);
            HideButton(row.rightButton);
            ConfigureButton(row.leftButton, row.leftLabel, maxed ? "Max" : (canUpgrade ? "Buy" : "Locked"), NeutralButton,
                canUpgrade ? delegate { upgrades.TryUpgradeFixed(key, profile, label); RefreshPanel(); } : null, canUpgrade);
        }

        void RefreshPurchaseRow(HudRowView row, string label, int cost, bool enabled, Color color, Action onClick,
            string buttonText = "Buy")
        {
            if (row == null) return;
            row.gameObject.SetActive(true);
            SetRowLabel(row, label, enabled);
            SetPrice(row.priceText, "$" + Mathf.Max(0, cost), enabled, true);
            HideButton(row.rightButton);
            ConfigureButton(row.leftButton, row.leftLabel, enabled ? buttonText : "Locked", color,
                enabled ? onClick : null, enabled);
        }

        void RefreshAlcoholSection(HudUpgradesView view, bool unlocked)
        {
            int day = clock == null ? 1 : clock.BusinessDay;
            if (view.licenseStatusText != null)
            {
                view.licenseStatusText.gameObject.SetActive(true);
                view.licenseStatusText.text = "Liquor License: " + LicenseStatus(license) + " " + LicenseDayCounter(license, day);
                view.licenseStatusText.color = LicenseStatusColor(unlocked);
            }
            RefreshPurchaseRow(view.licenseStage1Row, "File Background Check", license == null ? 0 : license.Stage1Fee,
                !unlocked && license != null && license.CanFileStage1, Accent,
                delegate { if (license != null) license.TryFileStage1(economy, day); RefreshPanel(); }, "File");
            RefreshPurchaseRow(view.licenseStage2Row, "File Final Paperwork", license == null ? 0 : license.Stage2Fee,
                !unlocked && license != null && license.CanFileStage2, Accent,
                delegate { if (license != null) license.TryFileStage2(economy, day); RefreshPanel(); }, "File");

            bool canPurchase = !unlocked && (license == null || license.IsApproved);
            RefreshPurchaseRow(view.alcoholSectionPurchaseRow, "Section Purchase",
                sections == null ? 0 : sections.UnlockCost(StoreSectionType.Alcohol), canPurchase, Accent,
                delegate
                {
                    if (progression != null) progression.TryUnlockSection(StoreSectionType.Alcohol);
                    else if (sections != null) sections.TryUnlock(StoreSectionType.Alcohol);
                    RefreshPanel();
                });

            // Alcohol is a fixed section now: one shared storage upgrade replaces
            // the old per-fixture shelf rows. The license rows above are unchanged.
            if (view.alcoholEmptyText != null) view.alcoholEmptyText.gameObject.SetActive(false);

            HudRowView[] rows = view.alcoholFixtureRows;
            if (rows != null)
            {
                for (int i = 1; i < rows.Length; i++)
                {
                    if (rows[i] != null) rows[i].gameObject.SetActive(false);
                }
                if (rows.Length > 0)
                {
                    ApplyUpgradeRow(rows[0], "Storage Upgrade", UpgradeSystem.AlcoholStorageKey,
                        upgrades == null ? null : upgrades.AlcoholStorageProfile, unlocked);
                }
            }
        }

        Color LicenseStatusColor(bool unlocked)
        {
            if (unlocked || (license != null && license.IsApproved)) return Accent;
            if (license != null && license.Stage != LicenseStage.NotStarted) return Yellow;
            return Red;
        }

        /// <summary>Maps the license state machine to the three displayed statuses.</summary>
        public static string LicenseStatus(LiquorLicense license)
        {
            if (license == null || license.Stage == LicenseStage.NotStarted) return "Incomplete";
            if (license.IsApproved) return "Complete";
            return "In Progress";
        }

        static string LicenseDayCounter(LiquorLicense license, int currentBusinessDay)
        {
            if (license == null) return "(Day 0 / 0)";

            int total = license.TotalDays;
            if (license.Stage == LicenseStage.Stage1Pending || license.Stage == LicenseStage.Stage2Pending)
            {
                int current = license.ElapsedDays(currentBusinessDay);
                return "(Day " + current + " / " + total + ")";
            }

            if (license.IsApproved)
            {
                if (total > 0) return "(Day " + total + " / " + total + ")";
                return "(Day 0 / 0)";
            }

            return "(Day 0 / 0)";
        }

        /// <summary>Orders total color required by UILayout.md.</summary>
        public static Color TotalCostColor(bool affordable) { return affordable ? Accent : Red; }

        bool IsSectionUnlocked(StoreSectionType type)
        {
            return sections == null || sections.IsUnlocked(type);
        }

        static void SetRowLabel(HudRowView row, string text, bool enabled)
        {
            if (row == null || row.label == null) return;
            row.label.text = text;
            row.label.color = enabled ? Light : DisabledText;
        }

        static void SetPrice(Text price, string text, bool enabled, bool visible)
        {
            if (price == null) return;
            price.gameObject.SetActive(visible);
            price.text = text;
            price.color = enabled ? Light : DisabledText;
        }

        static Text ButtonLabel(Button button)
        {
            if (button == null) return null;
            Transform label = button.transform.Find("Label");
            return label == null ? null : label.GetComponent<Text>();
        }

        static void ShowButton(Button button)
        {
            if (button != null) button.gameObject.SetActive(true);
        }

        static void HideButton(Button button)
        {
            if (button != null) button.gameObject.SetActive(false);
        }

        static void ConfigureButton(Button button, Text label, string text, Color color, Action onClick, bool enabled)
        {
            if (button == null) return;

            button.interactable = enabled;
            Image image = button.targetGraphic as Image;
            if (image == null) image = button.GetComponent<Image>();
            if (image != null) image.color = enabled ? color : Disabled;

            if (label != null)
            {
                label.text = text;
                label.color = enabled ? Color.white : DisabledText;
            }

            button.onClick.RemoveAllListeners();
            if (onClick != null && enabled) button.onClick.AddListener(delegate { onClick(); });
        }

        void OnNotice(string message, NoticeKind kind)
        {
            if (_view == null || _view.noticesContainer == null || _view.toastTemplate == null) return;

            GameObject toast = Instantiate(_view.toastTemplate, _view.noticesContainer);
            toast.SetActive(true);
            RectTransform rect = toast.GetComponent<RectTransform>();
            if (rect != null)
            {
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(1f, 1f);
                rect.pivot = new Vector2(0.5f, 1f);
                rect.anchoredPosition = new Vector2(0f, -_toasts.Count * 76f);
                rect.sizeDelta = new Vector2(0f, 72f);
            }

            HudToastView toastView = toast.GetComponent<HudToastView>();
            if (toastView != null)
            {
                if (toastView.background != null)
                {
                    toastView.background.color = kind == NoticeKind.Warning ? new Color(0.45f, 0.18f, 0.12f, 0.96f)
                        : kind == NoticeKind.Success ? new Color(0.10f, 0.32f, 0.18f, 0.96f) : Dark;
                }
                if (toastView.message != null) toastView.message.text = message;
            }

            CanvasGroup group = toastView != null ? toastView.group : null;
            if (group == null) group = toast.AddComponent<CanvasGroup>();
            Toast t = new Toast { go = toast, group = group, expiry = Time.unscaledTime + 6f };
            _toasts.Add(t);
        }

        static void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() != null) return;
            GameObject go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            go.transform.SetAsLastSibling();
        }
    }
}
