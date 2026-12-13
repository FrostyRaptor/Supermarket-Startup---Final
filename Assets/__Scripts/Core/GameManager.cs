using System;
using System.Collections.Generic;
using UnityEngine;
using Supermarket.Building;
using Supermarket.Config;
using Supermarket.Customers;
using Supermarket.Economy;
using Supermarket.Employees;
using Supermarket.Products;
using Supermarket.Progression;
using Supermarket.Progression.Tasks;
using Supermarket.Store;
using Supermarket.Tutorial;

namespace Supermarket.Core
{
    /// <summary>
    /// Top-level orchestrator. Owns the day loop and wires the independent
    /// systems together so each one stays small and testable.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        [Header("Core")]
        public GameConfig config;
        public GameClock clock;
        public Economy.Economy economy;
        public NotificationCenter notices;
        public GameSave save;

        [Header("Simulation")]
        public SectionManager sections;
        public EmployeeManager employees;
        public UpgradeSystem upgrades;
        public Inventory inventory;
        public SalesProcessor sales;
        public OrderManager orders;
        public ProgressionManager progression;
        public TaskManager tasks;
        public LiquorLicense license;

        [Header("Build system")]
        public BuildGrid grid;
        public BuildLayoutStore layoutStore;

        [Header("Tutorial")]
        public TutorialManager tutorial;

        public static GameManager Instance { get; private set; }

        /// <summary>Shelf units seeded for each basic product in a new game.</summary>
        public const int StarterShelfUnits = 50;

        static readonly string[] StarterProductIds = { "milk", "soda", "cereal" };

        readonly List<PlacedObject> _placedBuffer = new List<PlacedObject>();
        DayReport _pendingReport;

        public event Action<DayReport> DayReportReady;
        public event Action<int> NextDayStarted;
        public event Action SaveLoaded;
        public event Action GameOver;
        public event Action NewGameStarted;

        public DayReport PendingReport { get { return _pendingReport; } }

        /// <summary>True once the wallet is in debt; simulation stays stopped until a new game.</summary>
        public bool IsGameOver { get; private set; }

        void Awake()
        {
            Instance = this;
            Resolve();
        }

        void Resolve()
        {
            if (clock == null) clock = FindFirstObjectByType<GameClock>();
            if (clock != null && clock.config == null) clock.config = config;
            if (economy == null) economy = FindFirstObjectByType<Economy.Economy>();
            if (notices == null) notices = FindFirstObjectByType<NotificationCenter>();
            if (sections == null) sections = FindFirstObjectByType<SectionManager>();
            if (employees == null) employees = FindFirstObjectByType<EmployeeManager>();
            if (upgrades == null) upgrades = FindFirstObjectByType<UpgradeSystem>();
            if (inventory == null) inventory = FindFirstObjectByType<Inventory>();
            if (sales == null) sales = FindFirstObjectByType<SalesProcessor>();
            if (orders == null) orders = FindFirstObjectByType<OrderManager>();
            if (progression == null) progression = FindFirstObjectByType<ProgressionManager>();
            if (tasks == null) tasks = FindFirstObjectByType<TaskManager>();
            if (license == null) license = FindFirstObjectByType<LiquorLicense>();
            if (grid == null) grid = FindFirstObjectByType<BuildGrid>();
            if (layoutStore == null) layoutStore = FindFirstObjectByType<BuildLayoutStore>();
            if (save == null) save = FindFirstObjectByType<GameSave>();
            if (tutorial == null) tutorial = FindFirstObjectByType<TutorialManager>();

            BindEconomy();

            // Checkout staffing and sales capacity follow the placed lanes.
            if (sections != null) sections.buildGrid = grid;
            if (employees != null) employees.BindSections(sections);
            if (tasks != null) tasks.Bind(sections, economy, notices, upgrades, clock);
        }

        // Play-mode only (never runs in EditMode fixtures): a missing core
        // system must be a loud console error, not silent free upgrades /
        // dead sales paths from null references downstream.
        void ValidateCriticalReferences()
        {
            if (clock == null) Debug.LogError("GameManager: no GameClock resolved; day loop will not run.", this);
            if (economy == null) Debug.LogError("GameManager: no Economy resolved; spending will fail closed.", this);
            if (sections == null) Debug.LogError("GameManager: no SectionManager resolved.", this);
            if (employees == null) Debug.LogError("GameManager: no EmployeeManager resolved.", this);
            if (inventory == null) Debug.LogError("GameManager: no Inventory resolved.", this);
            if (sales == null) Debug.LogError("GameManager: no SalesProcessor resolved; customers will not buy.", this);
            if (grid == null) Debug.LogError("GameManager: no BuildGrid resolved; building/layout will not work.", this);
            if (layoutStore == null) Debug.LogError("GameManager: no BuildLayoutStore resolved; layout will not persist.", this);
            if (save == null) Debug.LogError("GameManager: no GameSave resolved; progress will not persist.", this);
        }

        void BindEconomy()
        {
            if (economy == null) return;
            economy.BalanceChanged -= OnBalanceChanged;
            economy.BalanceChanged += OnBalanceChanged;
        }

        void OnBalanceChanged(int balance)
        {
            if (balance < 0) TriggerGameOver();
        }

        /// <summary>Ends the run when the wallet has gone into debt.</summary>
        public void EvaluateGameOver()
        {
            if (economy != null && economy.Balance < 0) TriggerGameOver();
        }

        void TriggerGameOver()
        {
            if (IsGameOver) return;

            IsGameOver = true;
            if (clock != null) clock.SetPaused(true);
            if (notices != null) notices.Notify("Your store is in debt. Game over.", NoticeKind.Warning);
            if (GameOver != null) GameOver();
        }

        void Start()
        {
            Resolve();
            ValidateCriticalReferences();
            EnsureLayoutForStartup();

            if (clock != null)
            {
                clock.DayChanged += OnDayChanged;
                clock.DayEnding += OnDayEnding;
            }
            if (grid != null)
            {
                grid.ObjectPlaced += OnObjectPlaced;
                grid.ObjectRemoved += OnObjectRemoved;

                // The layout store may have loaded before this component started.
                grid.GetAllPlacedObjects(_placedBuffer);
                for (int i = 0; i < _placedBuffer.Count; i++) upgrades.RegisterPlaced(_placedBuffer[i]);
                _placedBuffer.Clear();
            }
            if (sections != null) sections.Changed += OnStateChanged;
            if (employees != null) employees.CountsChanged += OnStateChanged;
            if (inventory != null) inventory.Changed += OnInventoryChanged;
            if (tutorial != null) tutorial.Changed += SaveSoon;

            if (employees != null) employees.ClampCheckoutStaff(false);

            InitializeGameState(false);
            if (SaveLoaded != null) SaveLoaded();
            EvaluateGameOver();
            if (tutorial != null) tutorial.EvaluateInitialTriggers();
        }

        /// <summary>
        /// Loads an existing game, or seeds a fresh playable store. Tests can call
        /// this with <paramref name="ensureLayout"/> false when no scene layout exists.
        /// </summary>
        public void InitializeGameState(bool ensureLayout = true)
        {
            if (ensureLayout) EnsureLayoutForStartup();

            bool hadSave = save != null && save.HasSave;
            if (save != null && save.Load())
            {
                if (employees != null) employees.EvaluateStaffing(false);
                if (tasks != null) tasks.EvaluateAll(false);
                EnsureDayPlan();
                return;
            }

            if (hadSave)
            {
                // A save existed but failed to load (already quarantined by
                // GameSave). ResetAll restores every system (day, money,
                // sections, license) so no partially-applied state leaks
                // into the fresh game the way the starter-only path would.
                ResetAll();
                return;
            }

            ApplyNewGameStarterState(false);
            if (tutorial != null)
            {
                tutorial.Initialize(new TutorialRuntimeState(), true);
            }
        }

        void EnsureLayoutForStartup()
        {
            if (layoutStore == null) layoutStore = FindFirstObjectByType<BuildLayoutStore>();
            if (layoutStore == null) return;

            // An existing game restores its saved layout. A new game or a reset
            // must re-read the shipped default instead of an old PlayerPrefs copy.
            if (save != null && save.HasSave)
            {
                layoutStore.EnsureInitialLayoutApplied();
                return;
            }

            layoutStore.ResetToDefaultLayout();
        }

        /// <summary>
        /// Applies the first-run state: one cashier/stocker/unloader and shelf
        /// stock for the three basic products. Existing saves never call this.
        /// </summary>
        public void ApplyNewGameStarterState(bool ensureLayout = true)
        {
            if (ensureLayout) EnsureLayoutForStartup();

            if (employees != null)
            {
                Dictionary<EmployeeRole, int> counts = new Dictionary<EmployeeRole, int>();
                counts[EmployeeRole.Checkout] = 1;
                counts[EmployeeRole.Butcher] = 0;
                counts[EmployeeRole.Bakery] = 0;
                counts[EmployeeRole.Deli] = 0;
                counts[EmployeeRole.Unloader] = 1;
                counts[EmployeeRole.Stocker] = 1;
                employees.Restore(counts);
                employees.EvaluateStaffing(false);
            }

            if (inventory != null)
            {
                List<StockEntry> startingShelf = new List<StockEntry>();
                for (int i = 0; i < StarterProductIds.Length; i++)
                    startingShelf.Add(new StockEntry(StarterProductIds[i], StarterShelfUnits));
                inventory.Restore(null, startingShelf, null, null);
                inventory.SyncLists();
            }

            if (tasks != null) tasks.EvaluateAll(false);
            EnsureDayPlan();
            if (save != null) save.Save();
        }

        void OnDestroy()
        {
            if (clock != null)
            {
                clock.DayChanged -= OnDayChanged;
                clock.DayEnding -= OnDayEnding;
            }
            if (grid != null)
            {
                grid.ObjectPlaced -= OnObjectPlaced;
                grid.ObjectRemoved -= OnObjectRemoved;
            }
            if (sections != null) sections.Changed -= OnStateChanged;
            if (employees != null) employees.CountsChanged -= OnStateChanged;
            if (inventory != null) inventory.Changed -= OnInventoryChanged;
            if (economy != null) economy.BalanceChanged -= OnBalanceChanged;
            if (tutorial != null) tutorial.Changed -= SaveSoon;
            if (Instance == this) Instance = null;
        }

        void OnDayChanged(int day)
        {
            _pendingReport = null;

            if (economy != null) economy.BeginNewDay();
            if (inventory != null)
            {
                // One Changed notification (and one save/plan refresh) for the
                // whole rollover instead of one per product/delivery.
                inventory.BeginBatch();
                try
                {
                    inventory.ProcessArrivals(day);
                    inventory.ProcessUnloading();
                    inventory.ProcessStocking();
                    inventory.ProcessProduction();
                }
                finally
                {
                    inventory.EndBatch();
                }
            }
            if (license != null) license.OnBusinessDay(day);
            if (employees != null) employees.EvaluateStaffing(true);
            if (sales != null) sales.BeginDay(day);
            else if (economy != null) economy.SetProjection(0f, employees == null ? 0f : employees.DailyWages);

            if (NextDayStarted != null) NextDayStarted(day);
            if (save != null) save.Save();
        }

        void OnDayEnding(int finishedDay)
        {
            if (sales != null) sales.FinishDay();
            if (employees != null)
            {
                employees.EvaluateStaffing(true);
                if (economy != null) economy.ChargeWages(employees.DailyWages);
            }

            // Payroll can push the wallet into debt. In that case the run ends
            // before the daily report, and the game-over prompt takes over.
            if (IsGameOver)
            {
                if (save != null) save.Save();
                return;
            }

            float income = economy == null ? 0f : economy.LastDayIncome;
            float wages = economy == null ? 0f : economy.LastDayWages;
            float orders = economy == null ? 0f : economy.LastDayOrders;
            _pendingReport = new DayReport(finishedDay, income, orders, wages);

            if (DayReportReady != null) DayReportReady(_pendingReport);
            if (save != null) save.Save();
        }

        /// <summary>Called by the daily report popup's Continue button.</summary>
        public void ContinueToNextDay()
        {
            if (IsGameOver || clock == null || !clock.DayEnded) return;
            clock.BeginNextDay();
        }

        void OnObjectPlaced(PlacedObject placed)
        {
            if (upgrades != null) upgrades.RegisterPlaced(placed);
            SaveSoon();
        }

        void OnObjectRemoved(PlacedObject placed)
        {
            if (upgrades != null) upgrades.ForgetPlaced(placed);
            SaveSoon();
        }

        void OnStateChanged()
        {
            RefreshDayPlan();
            SaveSoon();
        }

        void OnInventoryChanged()
        {
            OnStateChanged();
        }

        /// <summary>Recomputes the remaining sales plan after a player-state change.</summary>
        void RefreshDayPlan()
        {
            if (clock != null && clock.DayEnded) return;

            if (sales != null)
            {
                if (sales.PlanInitialized) sales.RefreshPlan(clock == null ? 1 : clock.Day);
                else sales.RefreshProjection();
                return;
            }

            if (economy != null && employees != null)
                economy.SetProjection(economy.ProjectedDailySales, employees.DailyWages);
        }

        /// <summary>Makes sure a loaded or newly seeded game has an active day plan.</summary>
        void EnsureDayPlan()
        {
            if (IsGameOver || (clock != null && clock.DayEnded)) return;

            if (sales == null)
            {
                if (economy != null && employees != null)
                    economy.SetProjection(0f, employees.DailyWages);
                return;
            }

            if (!sales.PlanInitialized) sales.BeginDay(clock == null ? 1 : clock.Day);
            else sales.RefreshProjection();
        }

        void SaveSoon()
        {
            // Debounced inside GameSave: bursts of state changes coalesce
            // into one PlayerPrefs flush; day boundaries/pause still flush now.
            if (save != null) save.SaveSoon();
        }

        public GameSaveData CollectSave()
        {
            GameSaveData data = new GameSaveData();
            data.money = economy == null ? 0 : economy.Balance;
            data.day = clock == null ? 1 : clock.Day;
            data.elapsedSeconds = clock == null ? 0f : clock.ElapsedSeconds;
            data.dayEnded = clock != null && clock.DayEnded;
            data.lastIncome = economy == null ? 0f : economy.LastDayIncome;
            data.lastWages = economy == null ? 0f : economy.LastDayWages;
            data.lastOrders = economy == null ? 0f : economy.LastDayOrders;
            data.totalIncome = economy == null ? 0f : economy.TotalIncome;
            data.totalWages = economy == null ? 0f : economy.TotalWages;
            data.totalOrders = economy == null ? 0f : economy.TotalOrders;
            data.projectedDailySales = economy == null ? 0f : economy.ProjectedDailySales;
            data.dailyWageCommitment = economy == null ? 0f : economy.DailyWageCommitment;
            data.plannedDailySales = sales == null
                ? (economy == null ? 0f : economy.PlannedDailySales)
                : sales.PlannedDailySales;
            data.salesPlanInitialized = sales != null && sales.PlanInitialized;
            data.pendingSales = sales == null ? new List<string>() : sales.SnapshotPendingSales();
            data.lastSales = sales == null ? new List<StockEntry>() : sales.SnapshotLastSales();
            if (tasks != null) data.completedTasks.AddRange(tasks.Snapshot());
            data.pendingDayReport = _pendingReport == null ? null : _pendingReport.Clone();
            data.checkoutLanes = sections == null ? 1 : sections.CheckoutLanes;
            data.loadingZones = sections == null ? 1 : sections.LoadingZones;

            if (sections != null)
            {
                foreach (KeyValuePair<StoreSectionType, bool> pair in sections.Snapshot())
                    data.sections.Add(new SectionSave(pair.Key, pair.Value));
            }
            if (employees != null)
            {
                foreach (KeyValuePair<EmployeeRole, int> pair in employees.Snapshot())
                    data.employees.Add(new EmployeeSave(pair.Key, pair.Value));
            }
            if (inventory != null)
            {
                inventory.SyncLists();
                data.storage.AddRange(inventory.storage);
                data.shelf.AddRange(inventory.shelf);
                data.finished.AddRange(inventory.finished);
                data.deliveries.AddRange(inventory.deliveries);
            }
            if (upgrades != null)
            {
                foreach (KeyValuePair<string, int> pair in upgrades.SnapshotFixed())
                    data.fixedLevels.Add(new FixedLevelSave(pair.Key, pair.Value));
                foreach (KeyValuePair<string, UpgradeableFixture> pair in upgrades.Fixtures)
                {
                    if (pair.Value != null)
                        data.fixtures.Add(new FixtureSave(pair.Key, pair.Value.level, pair.Value.stock));
                }
            }
            if (license != null)
            {
                data.license.stage = license.Stage;
                data.license.filedDay = license.FiledDay;
                data.license.dueDay = license.DueDay;
                data.license.willFail = license.WillFail;
            }
            data.tutorial = tutorial == null ? new TutorialRuntimeState() : tutorial.ExportState();
            return data;
        }

        public void ApplySave(GameSaveData data)
        {
            if (data == null) return;
            TutorialRuntimeState tutorialState = null;
            if (tutorial != null)
            {
                tutorialState = data.tutorial ?? new TutorialRuntimeState();
                tutorialState.Normalize();
                bool legacy = tutorialState.GetBool("__legacy_v5", false) || data.version < 6;
                tutorialState.SetBool("__legacy_v5", false);
                if (legacy)
                {
                    // Migration reads only saved data, so it is safe to run before
                    // live systems are restored. The final Initialize happens after
                    // restoration so baselines reflect the loaded game.
                    tutorial.Initialize(tutorialState, false, false);
                    tutorial.ApplyMigrationFromSave(data, false);
                    tutorialState = tutorial.ExportState();
                }
            }
            _pendingReport = data.pendingDayReport == null ? null : data.pendingDayReport.Clone();
            // A partial/corrupted save can say the day ended without carrying the
            // report. Rebuild it from the saved daily totals so Continue remains
            // available instead of leaving the clock paused with no popup.
            if (data.dayEnded && _pendingReport == null && data.money >= 0)
            {
                _pendingReport = new DayReport(data.day, data.lastIncome, data.lastOrders, data.lastWages);
            }
            if (clock != null) clock.Restore(data.day, data.elapsedSeconds, data.dayEnded);
            if (sections != null)
            {
                Dictionary<StoreSectionType, bool> unlocked = new Dictionary<StoreSectionType, bool>();
                if (data.sections != null)
                    for (int i = 0; i < data.sections.Count; i++)
                        if (data.sections[i] != null) unlocked[data.sections[i].type] = data.sections[i].unlocked;
                sections.Restore(unlocked, data.checkoutLanes, data.loadingZones);
            }
            if (employees != null)
            {
                Dictionary<EmployeeRole, int> counts = new Dictionary<EmployeeRole, int>();
                if (data.employees != null)
                    for (int i = 0; i < data.employees.Count; i++)
                        if (data.employees[i] != null) counts[data.employees[i].role] = data.employees[i].count;
                employees.Restore(counts);
            }
            if (inventory != null)
                inventory.Restore(data.storage, data.shelf, data.finished, data.deliveries);
            if (upgrades != null)
            {
                Dictionary<string, int> levels = new Dictionary<string, int>();
                if (data.fixedLevels != null)
                    for (int i = 0; i < data.fixedLevels.Count; i++)
                        if (data.fixedLevels[i] != null && !string.IsNullOrEmpty(data.fixedLevels[i].key))
                            levels[data.fixedLevels[i].key] = data.fixedLevels[i].level;
                upgrades.Restore(levels, data.fixtures);
            }
            if (license != null && data.license != null) license.Restore(data.license.stage, data.license.filedDay, data.license.dueDay, data.license.willFail);
            if (economy != null)
                economy.Restore(data.money, data.lastIncome, data.lastWages, data.lastOrders,
                    data.totalIncome, data.totalWages, data.totalOrders,
                    data.projectedDailySales, data.dailyWageCommitment, data.plannedDailySales);
            if (sales != null)
            {
                if (data.salesPlanInitialized)
                    sales.RestorePlan(data.pendingSales, data.lastSales, data.plannedDailySales);
                else
                    sales.ClearPlan();
                sales.RefreshProjection();
            }
            if (tasks != null)
            {
                tasks.Restore(data.completedTasks ?? new List<string>());
                tasks.EvaluateAll(false);
            }
            if (tutorial != null)
            {
                tutorial.Initialize(tutorialState ?? new TutorialRuntimeState(), false, false);
            }
            // v3/v4 saves have no sales plan. Rebuild one from current state so a
            // mid-day load can still sell to customers instead of stalling.
            EnsureDayPlan();
            EvaluateGameOver();
        }

        /// <summary>
        /// Restores a clean first-run state and clears the game-over flag. The
        /// game-over prompt uses this to start over after the store goes bankrupt.
        /// </summary>
        public void ResetAll()
        {
            IsGameOver = false;
            _pendingReport = null;
            if (clock != null) clock.Restore(1, 0f);
            if (economy != null)
            {
                if (economy.config == null && config != null) economy.config = config;
                int startingMoney = Application.isEditor ? 10000 : 1000;
                if (economy.config != null)
                    startingMoney = Application.isEditor ? economy.config.editorStartingMoney : economy.config.startingMoney;
                if (startingMoney <= 0) startingMoney = Application.isEditor ? 10000 : 1000;
                economy.Restore(startingMoney, 0f, 0f, 0f, 0f);
            }
            if (sections != null) sections.ResetToDefaults();
            if (employees != null) employees.Restore(new Dictionary<EmployeeRole, int>());
            if (upgrades != null) upgrades.Restore(new Dictionary<string, int>(), new List<FixtureSave>());
            if (inventory != null) inventory.Restore(null, null, null, null);
            if (license != null) license.Restore(LicenseStage.NotStarted, 0, 0, false);
            if (sales != null) sales.ClearPlan();
            if (tasks != null) tasks.ResetProgress();
            if (notices != null) notices.Clear();
            if (grid != null) grid.ClearAll();

            // A new game re-reads the shipped default and clears any stale saved copy.
            if (layoutStore == null) layoutStore = FindFirstObjectByType<BuildLayoutStore>();
            if (layoutStore != null) layoutStore.ResetToDefaultLayout();

            ApplyNewGameStarterState(false);
            if (tutorial != null)
            {
                tutorial.Initialize(new TutorialRuntimeState(), true, false);
                tutorial.EvaluateInitialTriggers();
            }
            if (NewGameStarted != null) NewGameStarted();
        }
    }
}
