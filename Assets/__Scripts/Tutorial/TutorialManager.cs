using System;
using System.Collections.Generic;
using UnityEngine;
using Supermarket.Core;
using Supermarket.Employees;
using Supermarket.Products;
using Supermarket.Progression;
using Supermarket.Store;
using Supermarket.Config;
using Supermarket.UI;

namespace Supermarket.Tutorial
{
  public class TutorialManager : MonoBehaviour
  {
    [Header("Definitions")]
    public List<TutorialDefinition> definitions = new List<TutorialDefinition>();

    [Header("UI")]
    public TutorialUIController ui;
    public TutorialTargetRegistry targets;

    [Header("Systems")]
    public GameManager game;
    public GameClock clock;
    public CameraMovement cameraMovement;
    public HUDController hud;
    public EmployeeManager employees;
    public UpgradeSystem upgrades;
    public Inventory inventory;
    public SectionManager sections;
    public LiquorLicense license;
    public GameConfig config;

    readonly Queue<TutorialDefinition> _queue = new Queue<TutorialDefinition>();
    readonly HashSet<string> _queued = new HashSet<string>();

    TutorialRuntimeState _state = new TutorialRuntimeState();
    TutorialDefinition _active;
    int _activeStepIndex;
    bool _initialized;
    bool _cameraHooks;
    bool _employeeHooks;
    bool _upgradeHooks;
    bool _sectionHooks;
    bool _licenseHooks;
    int _lastKnownStorageLevel = 1;
    int _lastKnownEmployeeTotal;
    bool _storeOpened;
    bool _upgradesOpened;
    bool _employeesOpened;
    bool _alcoholOpened;
    bool _wasBlocked;
    bool _productionSeen;
    LicenseStage _lastLicenseStage = LicenseStage.NotStarted;

    public event Action Changed;
    public TutorialRuntimeState State { get { return _state; } }
    public TutorialDefinition Active { get { return _active; } }
    public TutorialStep ActiveStep { get { return _active != null && _activeStepIndex >= 0 && _activeStepIndex < _active.steps.Count ? _active.steps[_activeStepIndex] : null; } }
    public int ActiveStepIndex { get { return _activeStepIndex; } }
    public bool IsActive { get { return _active != null; } }

    void Awake()
    {
      Resolve();
    }

    void OnEnable()
    {
      Resolve();
      Hook();
    }

    void OnDisable() { Unhook(); }
    void OnDestroy() { Unhook(); }

    void Update()
    {
      if (!_initialized || _state == null) return;

      bool blocked = IsBlocked();
      if (blocked != _wasBlocked)
      {
        _wasBlocked = blocked;
        if (!blocked) TryStartNext();
        RefreshUI();
      }

      if (!_state.tutorialsEnabled || blocked) return;

      PollCamera();
      PollStorageUpgrade();
      PollEmployeeState();
      PollProductionState();
      PollAlcoholState();
    }

    public void Initialize(TutorialRuntimeState state, bool isNewGame, bool notify = true)
    {
      _state = state ?? new TutorialRuntimeState();
      _state.Normalize();
      _initialized = true;
      Resolve();
      Hook();
      BuildFallbackDefinitionsIfNeeded();
      CacheBaseline();
      if (isNewGame) ApplyNewGameDefaults();
      RestoreActiveFromState();
      RefreshUI();
      if (notify) RaiseChanged();
    }

    public void EvaluateInitialTriggers()
    {
      if (!_initialized || _state == null || !_state.tutorialsEnabled) return;
      TryQueue(TutorialIds.Camera);
      if (_storeOpened) TryQueue(TutorialIds.Storage);
      if (_employeesOpened) TryQueue(TutorialIds.Employees);
      if (HasProductionContext()) TryQueue(TutorialIds.Production);
      if (_alcoholOpened || HasAlcoholContext()) TryQueue(TutorialIds.AlcoholLicense);
      TryStartNext();
      RefreshUI();
    }

    public void Notify(string key)
    {
      if (!_initialized || string.IsNullOrEmpty(key) || _state == null || !_state.tutorialsEnabled) return;

      switch (key)
      {
        case TutorialIds.StoreOpened: _storeOpened = true; TryQueue(TutorialIds.Storage); break;
        case TutorialIds.UpgradesOpened: _upgradesOpened = true; TryQueue(TutorialIds.Storage); if (HasAlcoholContext()) TryQueue(TutorialIds.AlcoholLicense); if (HasProductionContext()) TryQueue(TutorialIds.Production); break;
        case TutorialIds.EmployeesOpened: _employeesOpened = true; TryQueue(TutorialIds.Employees); break;
        case TutorialIds.AlcoholOpened: _alcoholOpened = true; TryQueue(TutorialIds.AlcoholLicense); break;
        case TutorialIds.ProductionUnlocked: TryQueue(TutorialIds.Production); break;
      }

      if (_active == null) { TryStartNext(); RefreshUI(); return; }

      TutorialStep step = ActiveStep;
      if (step == null) { CompleteActive(); return; }
      if (step.completionMode == TutorialCompletionMode.EventKey && step.completionKey == key)
      {
        // Only advance when the underlying game state actually satisfies the
        // step. This keeps spurious/duplicate notifications idempotent.
        if (!IsCompletionSatisfied(step.completionKey)) { RefreshUI(); return; }
        if (step.autoAdvanceOnComplete) AdvanceStep();
        else RefreshUI();
        return;
      }

      // Some keys satisfy future steps in same active tutorial (resumable alcohol/camera).
      if (step.completionMode == TutorialCompletionMode.EventKey && IsKeySatisfiedForActive(step.completionKey, key))
      {
        AdvanceStep();
      }
    }

    public void ContinueActive()
    {
      if (_active == null) return;
      TutorialStep step = ActiveStep;
      if (step == null) { CompleteActive(); return; }
      if (step.completionMode == TutorialCompletionMode.ManualContinue) AdvanceStep();
    }

    public void SkipActive()
    {
      if (_active == null || !_active.canSkip) return;
      string id = _active.tutorialId;
      _state.MarkSkipped(id);
      _active = null;
      _activeStepIndex = 0;
      RaiseChanged();
      TryStartNext();
      RefreshUI();
    }

    public void SetTutorialsEnabled(bool enabled)
    {
      if (_state == null) _state = new TutorialRuntimeState();
      _state.tutorialsEnabled = enabled;
      if (!enabled)
      {
        _queue.Clear();
        _queued.Clear();
        _active = null;
        _activeStepIndex = 0;
        _state.activeId = string.Empty;
        _state.activeStepIndex = 0;
      }
      RaiseChanged();
      RefreshUI();
    }

    public TutorialRuntimeState ExportState()
    {
      if (_state == null) _state = new TutorialRuntimeState();
      _state.Normalize();
      _state.activeId = _active == null ? string.Empty : _active.tutorialId;
      _state.activeStepIndex = _active == null ? 0 : Mathf.Max(0, _activeStepIndex);
      return _state;
    }

    public void ApplyMigrationFromSave(GameSaveData data, bool isNewGame)
    {
      if (_state == null) _state = new TutorialRuntimeState();
      _state.Normalize();
      if (isNewGame) return;
      if (data == null) return;
      bool hasTutorialState = data.tutorial != null && (data.tutorial.completedIds.Count > 0 || data.tutorial.skippedIds.Count > 0 || !string.IsNullOrEmpty(data.tutorial.activeId) || data.tutorial.activeStepIndex > 0 || !data.tutorial.tutorialsEnabled);
      if (data.version >= 6 && hasTutorialState)
        return; // already has tutorial state

      bool veteran = data.day > 1 || data.totalIncome > 0f || data.totalWages > 0f || (data.fixedLevels != null && data.fixedLevels.Count > 0);
      if (veteran) _state.MarkCompleted(TutorialIds.Camera);

      int storageLevel = GetFixedLevel(data.fixedLevels, UpgradeSystem.StorageShelfKeyPrefix + "0");
      if (storageLevel > 1) _state.MarkCompleted(TutorialIds.Storage);

      if (HasAnyEmployees(data.employees)) _state.MarkCompleted(TutorialIds.Employees);
      if (HasAnySectionUnlocked(data.sections, StoreSectionType.Butcher) || HasAnySectionUnlocked(data.sections, StoreSectionType.Bakery) || HasAnySectionUnlocked(data.sections, StoreSectionType.Deli))
        _state.MarkCompleted(TutorialIds.Production);
      if (data.license != null && data.license.stage != LicenseStage.NotStarted) _state.MarkCompleted(TutorialIds.AlcoholLicense);
      if (HasAnySectionUnlocked(data.sections, StoreSectionType.Alcohol)) _state.MarkCompleted(TutorialIds.AlcoholLicense);
    }

    void ApplyNewGameDefaults()
    {
      // Fresh game: leave tutorials eligible.
    }

    void RestoreActiveFromState()
    {
      _active = null;
      _activeStepIndex = 0;
      if (_state == null || string.IsNullOrEmpty(_state.activeId)) return;
      TutorialDefinition def = FindDefinition(_state.activeId);
      if (def == null || _state.IsDone(def.tutorialId)) { _state.activeId = string.Empty; _state.activeStepIndex = 0; return; }
      _active = def;
      _activeStepIndex = Mathf.Clamp(_state.activeStepIndex, 0, Mathf.Max(0, def.steps.Count - 1));
      // A save taken after a failed application can point past the restart step.
      // Keep step 0 (intro) intact, but never resume on paperwork steps while the
      // license is back at NotStarted.
      if (license != null && license.Stage == LicenseStage.NotStarted &&
          def.tutorialId == TutorialIds.AlcoholLicense && _activeStepIndex > 1)
      {
        _activeStepIndex = 1;
      }
      SyncActiveStepToState();
    }

    void TryQueue(string tutorialId)
    {
      if (_state == null || !_state.tutorialsEnabled || string.IsNullOrEmpty(tutorialId)) return;
      if (_state.IsDone(tutorialId)) return;
      if (_active != null && _active.tutorialId == tutorialId) return;
      if (_queued.Contains(tutorialId)) return;
      TutorialDefinition def = FindDefinition(tutorialId);
      if (def == null) return;
      if (!IsTriggerSatisfied(def)) return;
      Enqueue(def);
    }

    void Enqueue(TutorialDefinition def)
    {
      // simple priority insertion by rebuilding queue
      List<TutorialDefinition> list = new List<TutorialDefinition>(_queue);
      list.Add(def);
      list.Sort((a, b) => a.priority.CompareTo(b.priority));
      _queue.Clear();
      _queued.Clear();
      for (int i = 0; i < list.Count; i++)
      {
        if (list[i] == null || _queued.Contains(list[i].tutorialId)) continue;
        _queue.Enqueue(list[i]);
        _queued.Add(list[i].tutorialId);
      }
    }

    void TryStartNext()
    {
      if (_active != null || _state == null || !_state.tutorialsEnabled || IsBlocked()) return;
      while (_queue.Count > 0)
      {
        TutorialDefinition def = _queue.Dequeue();
        if (def == null) continue;
        _queued.Remove(def.tutorialId);
        if (_state.IsDone(def.tutorialId)) continue;
        _active = def;
        _activeStepIndex = 0;
        SyncActiveStepToState();
        RaiseChanged();
        return;
      }
    }

    void AdvanceStep()
    {
      if (_active == null) return;
      _activeStepIndex++;
      if (_activeStepIndex >= _active.steps.Count)
      {
        CompleteActive();
        return;
      }
      SyncActiveStepToState();
      RaiseChanged();
      RefreshUI();
    }

    void CompleteActive()
    {
      if (_active == null) return;
      string id = _active.tutorialId;
      _state.MarkCompleted(id);
      _active = null;
      _activeStepIndex = 0;
      RaiseChanged();
      TryStartNext();
      RefreshUI();
    }

    void SyncActiveStepToState()
    {
      if (_active == null)
      {
        if (_state != null) { _state.activeId = string.Empty; _state.activeStepIndex = 0; }
        return;
      }
      _state.activeId = _active.tutorialId;
      _state.activeStepIndex = Mathf.Max(0, _activeStepIndex);
      SkipSatisfiedSteps();
    }

    void SkipSatisfiedSteps()
    {
      if (_active == null) return;
      while (_active != null && _activeStepIndex < _active.steps.Count)
      {
        TutorialStep step = _active.steps[_activeStepIndex];
        if (step == null) { _activeStepIndex++; continue; }
        if (step.completionMode == TutorialCompletionMode.EventKey && IsCompletionSatisfied(step.completionKey))
        {
          _activeStepIndex++;
          continue;
        }
        break;
      }
      if (_active != null && _activeStepIndex >= _active.steps.Count)
      {
        string id = _active.tutorialId;
        _state.MarkCompleted(id);
        _active = null;
        _activeStepIndex = 0;
      }
      if (_state != null)
      {
        _state.activeId = _active == null ? string.Empty : _active.tutorialId;
        _state.activeStepIndex = _active == null ? 0 : _activeStepIndex;
      }
    }

    bool IsTriggerSatisfied(TutorialDefinition def)
    {
      if (def == null) return false;
      switch (def.tutorialId)
      {
        case TutorialIds.Camera: return true;
        case TutorialIds.Storage: return _storeOpened || _upgradesOpened;
        case TutorialIds.Employees: return _employeesOpened;
        case TutorialIds.Production: return HasProductionContext() || _upgradesOpened;
        case TutorialIds.AlcoholLicense: return _alcoholOpened || _upgradesOpened || HasAlcoholContext();
        default: return true;
      }
    }

    bool IsCompletionSatisfied(string key)
    {
      if (string.IsNullOrEmpty(key)) return false;
      switch (key)
      {
        case TutorialIds.CameraMoved: return _state.GetBool(TutorialIds.CameraMoved) || (cameraMovement != null && cameraMovement.HasMovedMeaningfully);
        case TutorialIds.CameraZoomed: return _state.GetBool(TutorialIds.CameraZoomed) || (cameraMovement != null && cameraMovement.HasZoomedMeaningfully);
        case TutorialIds.StoreOpened: return _storeOpened;
        case TutorialIds.UpgradesOpened: return _upgradesOpened;
        case TutorialIds.EmployeesOpened: return _employeesOpened;
        case TutorialIds.StorageUpgradePurchased: return CurrentStorageLevel() > 1;
        case TutorialIds.EmployeeViewed: return _employeesOpened;
        case TutorialIds.EmployeeHired: return TotalEmployees() > 0;
        case TutorialIds.ProductionUnlocked: return HasProductionContext();
        case TutorialIds.ProductionViewed: return _upgradesOpened && HasProductionContext();
        case TutorialIds.AlcoholOpened: return _alcoholOpened || HasAlcoholContext();
        case TutorialIds.AlcoholStage1Filed: return license != null && (license.Stage == LicenseStage.Stage1Pending || license.Stage == LicenseStage.Stage1Approved || license.Stage == LicenseStage.Stage2Pending || license.Stage == LicenseStage.Approved);
        case TutorialIds.AlcoholStage1Approved: return license != null && (license.Stage == LicenseStage.Stage1Approved || license.Stage == LicenseStage.Stage2Pending || license.Stage == LicenseStage.Approved);
        case TutorialIds.AlcoholStage2Filed: return license != null && (license.Stage == LicenseStage.Stage2Pending || license.Stage == LicenseStage.Approved);
        case TutorialIds.AlcoholApproved: return license != null && license.IsApproved;
        default: return false;
      }
    }

    bool IsKeySatisfiedForActive(string waitingFor, string received)
    {
      // allow out-of-order alcohol progression to satisfy earlier waiting states
      if (waitingFor == TutorialIds.AlcoholStage1Filed)
        return received == TutorialIds.AlcoholStage1Approved || received == TutorialIds.AlcoholStage2Filed || received == TutorialIds.AlcoholApproved;
      if (waitingFor == TutorialIds.AlcoholStage1Approved)
        return received == TutorialIds.AlcoholStage2Filed || received == TutorialIds.AlcoholApproved;
      if (waitingFor == TutorialIds.AlcoholStage2Filed)
        return received == TutorialIds.AlcoholApproved;
      return false;
    }

    void PollCamera()
    {
      if (cameraMovement == null) return;
      if (cameraMovement.HasMovedMeaningfully && !_state.GetBool(TutorialIds.CameraMoved)) { _state.SetBool(TutorialIds.CameraMoved, true); Notify(TutorialIds.CameraMoved); RaiseChanged(); }
      if (cameraMovement.HasZoomedMeaningfully && !_state.GetBool(TutorialIds.CameraZoomed)) { _state.SetBool(TutorialIds.CameraZoomed, true); Notify(TutorialIds.CameraZoomed); RaiseChanged(); }
    }

    void PollStorageUpgrade()
    {
      int level = CurrentStorageLevel();
      if (level > _lastKnownStorageLevel)
      {
        _lastKnownStorageLevel = level;
        Notify(TutorialIds.StorageUpgradePurchased);
        RaiseChanged();
      }
      else _lastKnownStorageLevel = level;
    }

    void PollEmployeeState()
    {
      int total = TotalEmployees();
      if (total > _lastKnownEmployeeTotal)
      {
        _lastKnownEmployeeTotal = total;
        Notify(TutorialIds.EmployeeHired);
        RaiseChanged();
      }
      else _lastKnownEmployeeTotal = total;
    }

    void PollProductionState()
    {
      bool hasContext = HasProductionContext();
      if (hasContext && !_productionSeen)
      {
        _productionSeen = true;
        Notify(TutorialIds.ProductionUnlocked);
      }
      else if (!hasContext)
      {
        _productionSeen = false;
      }
    }

    void PollAlcoholState()
    {
      if (license == null) return;
      if (license.Stage == _lastLicenseStage) return;
      _lastLicenseStage = license.Stage;

      // A failed stage-2 application resets the license to NotStarted. Keep the
      // resumable tutorial aligned with the real state instead of leaving it on
      // a later "file the paperwork" checkpoint.
      if (license.Stage == LicenseStage.NotStarted)
      {
        if (AlignAlcoholStepToStage()) SyncActiveStepToState();
        RefreshUI();
        return;
      }

      switch (license.Stage)
      {
        case LicenseStage.Stage1Pending:
          Notify(TutorialIds.AlcoholStage1Filed);
          break;
        case LicenseStage.Stage1Approved:
          Notify(TutorialIds.AlcoholStage1Filed);
          Notify(TutorialIds.AlcoholStage1Approved);
          break;
        case LicenseStage.Stage2Pending:
          Notify(TutorialIds.AlcoholStage1Filed);
          Notify(TutorialIds.AlcoholStage1Approved);
          Notify(TutorialIds.AlcoholStage2Filed);
          break;
        case LicenseStage.Approved:
          Notify(TutorialIds.AlcoholStage1Filed);
          Notify(TutorialIds.AlcoholStage1Approved);
          Notify(TutorialIds.AlcoholStage2Filed);
          Notify(TutorialIds.AlcoholApproved);
          break;
      }
    }

    /// <summary>
    /// Rewinds the active alcohol tutorial to the step that matches the live
    /// license stage. Used when a failed application resets to NotStarted.
    /// </summary>
    bool AlignAlcoholStepToStage()
    {
      if (_active == null || _active.tutorialId != TutorialIds.AlcoholLicense || license == null) return false;
      if (_active.steps == null || _active.steps.Count == 0) return false;

      int target;
      switch (license.Stage)
      {
        case LicenseStage.NotStarted: target = 1; break;
        case LicenseStage.Stage1Pending: target = 2; break;
        case LicenseStage.Stage1Approved: target = 3; break;
        case LicenseStage.Stage2Pending: target = 3; break;
        case LicenseStage.Approved: target = 4; break;
        default: return false;
      }

      target = Mathf.Clamp(target, 0, _active.steps.Count - 1);
      if (target == _activeStepIndex) return false;
      _activeStepIndex = target;
      return true;
    }

    void Hook()
    {
      if (sections != null && !_sectionHooks) { sections.Changed += OnSectionsChanged; _sectionHooks = true; }
      if (employees != null && !_employeeHooks) { employees.CountsChanged += OnEmployeesChanged; employees.EmployeeHired += OnEmployeeHired; _employeeHooks = true; }
      if (upgrades != null && !_upgradeHooks) { upgrades.Changed += OnUpgradesChanged; upgrades.FixedUpgradePurchased += OnFixedUpgradePurchased; _upgradeHooks = true; }
      if (license != null && !_licenseHooks) { license.StageChanged += OnLicenseChanged; _licenseHooks = true; }
    }

    void Unhook()
    {
      if (sections != null && _sectionHooks) sections.Changed -= OnSectionsChanged;
      if (employees != null && _employeeHooks) { employees.CountsChanged -= OnEmployeesChanged; employees.EmployeeHired -= OnEmployeeHired; }
      if (upgrades != null && _upgradeHooks) { upgrades.Changed -= OnUpgradesChanged; upgrades.FixedUpgradePurchased -= OnFixedUpgradePurchased; }
      if (license != null && _licenseHooks) license.StageChanged -= OnLicenseChanged;
      _sectionHooks = _employeeHooks = _upgradeHooks = _licenseHooks = false;
    }

    void OnSectionsChanged() { PollProductionState(); PollAlcoholState(); RefreshUI(); }
    void OnEmployeesChanged() { PollEmployeeState(); RefreshUI(); }
    void OnEmployeeHired(EmployeeRole role) { PollEmployeeState(); RefreshUI(); }
    void OnUpgradesChanged() { PollStorageUpgrade(); RefreshUI(); }
    void OnFixedUpgradePurchased(string key, int level)
    {
      if (key != null && key.StartsWith(UpgradeSystem.StorageShelfKeyPrefix)) Notify(TutorialIds.StorageUpgradePurchased);
      PollStorageUpgrade();
      RefreshUI();
    }
    void OnLicenseChanged(LicenseStage stage) { PollAlcoholState(); RefreshUI(); RaiseChanged(); }

    void CacheBaseline()
    {
      _lastKnownStorageLevel = CurrentStorageLevel();
      _lastKnownEmployeeTotal = TotalEmployees();
      _productionSeen = HasProductionContext();
      _lastLicenseStage = license == null ? LicenseStage.NotStarted : license.Stage;
      _wasBlocked = IsBlocked();
    }

    int CurrentStorageLevel() { return upgrades == null ? 1 : upgrades.GetLevel(UpgradeSystem.StorageShelfKeyPrefix + "0"); }
    int TotalEmployees()
    {
      if (employees == null) return 0;
      return employees.Count(EmployeeRole.Checkout) + employees.Count(EmployeeRole.Unloader) + employees.Count(EmployeeRole.Stocker) + employees.Count(EmployeeRole.Butcher) + employees.Count(EmployeeRole.Bakery) + employees.Count(EmployeeRole.Deli);
    }

    bool HasProductionContext()
    {
      if (sections == null) return false;
      return sections.IsUnlocked(StoreSectionType.Butcher) || sections.IsUnlocked(StoreSectionType.Bakery) || sections.IsUnlocked(StoreSectionType.Deli);
    }

    bool HasAlcoholContext()
    {
      if (license != null && license.Stage != LicenseStage.NotStarted) return true;
      return sections != null && sections.IsUnlocked(StoreSectionType.Alcohol);
    }

    bool IsBlocked()
    {
      if (game == null) return false;
      if (game.IsGameOver) return true;
      return game.PendingReport != null;
    }

    void Resolve()
    {
      if (targets == null) targets = GetComponent<TutorialTargetRegistry>();
      // Include inactive objects: the default search would miss a authored
      // but disabled registry/controller and then AddComponent a duplicate.
      if (targets == null) targets = FindFirstObjectByType<TutorialTargetRegistry>(FindObjectsInactive.Include);
      if (targets == null) targets = gameObject.AddComponent<TutorialTargetRegistry>();
      if (ui == null) ui = GetComponent<TutorialUIController>();
      if (ui == null) ui = FindFirstObjectByType<TutorialUIController>(FindObjectsInactive.Include);
      if (ui == null) ui = gameObject.AddComponent<TutorialUIController>();

      if (game == null) game = FindFirstObjectByType<GameManager>();
      if (clock == null) clock = FindFirstObjectByType<GameClock>();
      if (cameraMovement == null) cameraMovement = FindFirstObjectByType<CameraMovement>();
      if (hud == null) hud = FindFirstObjectByType<HUDController>();
      if (employees == null) employees = FindFirstObjectByType<EmployeeManager>();
      if (upgrades == null) upgrades = FindFirstObjectByType<UpgradeSystem>();
      if (inventory == null) inventory = FindFirstObjectByType<Inventory>();
      if (sections == null) sections = FindFirstObjectByType<SectionManager>();
      if (license == null) license = FindFirstObjectByType<LiquorLicense>();
      if (config == null && game != null) config = game.config;
    }

    TutorialDefinition FindDefinition(string id)
    {
      if (definitions == null) return null;
      for (int i = 0; i < definitions.Count; i++)
      {
        TutorialDefinition def = definitions[i];
        if (def != null && def.tutorialId == id) return def;
      }
      return null;
    }

    void BuildFallbackDefinitionsIfNeeded()
    {
      if (definitions == null) definitions = new List<TutorialDefinition>();
      if (FindDefinition(TutorialIds.Camera) == null) definitions.Add(BuildCameraDef());
      if (FindDefinition(TutorialIds.Storage) == null) definitions.Add(BuildStorageDef());
      if (FindDefinition(TutorialIds.Employees) == null) definitions.Add(BuildEmployeesDef());
      if (FindDefinition(TutorialIds.Production) == null) definitions.Add(BuildProductionDef());
      if (FindDefinition(TutorialIds.AlcoholLicense) == null) definitions.Add(BuildAlcoholDef());
    }

    /// <summary>
    /// Builds the default tutorial definitions used when no authored assets are
    /// assigned. Editor tooling uses this to generate the ScriptableObject assets.
    /// </summary>
    public static List<TutorialDefinition> CreateDefaultDefinitions()
    {
      return new List<TutorialDefinition>
      {
        BuildCameraDef(),
        BuildStorageDef(),
        BuildEmployeesDef(),
        BuildProductionDef(),
        BuildAlcoholDef()
      };
    }

    static TutorialDefinition BuildCameraDef()
    {
      TutorialDefinition def = ScriptableObject.CreateInstance<TutorialDefinition>();
      def.tutorialId = TutorialIds.Camera; def.displayName = "Camera Controls"; def.trigger = TutorialTriggerType.SessionStart; def.priority = 10; def.canSkip = true;
      def.steps = new List<TutorialStep> {
        Step("camera.intro","Camera Controls","You can control the camera to view different areas of your store. Use movement and zoom to inspect the floor.", TutorialCompletionMode.ManualContinue, ""),
        Step("camera.move","Move the Camera","Move the camera using W/A/S/D, arrow keys, or the gamepad left stick.", TutorialCompletionMode.EventKey, TutorialIds.CameraMoved),
        Step("camera.zoom","Zoom the Camera","Zoom in or out using the mouse wheel.", TutorialCompletionMode.EventKey, TutorialIds.CameraZoomed),
        Step("camera.done","Camera Ready","You can freely inspect your store at any time.", TutorialCompletionMode.ManualContinue, "")
      };
      return def;
    }

    static TutorialDefinition BuildStorageDef()
    {
      TutorialDefinition def = ScriptableObject.CreateInstance<TutorialDefinition>();
      def.tutorialId = TutorialIds.Storage; def.displayName = "General Storage"; def.trigger = TutorialTriggerType.StoreOpened; def.priority = 20; def.canSkip = true;
      def.steps = new List<TutorialStep> {
        Step("storage.open","Open Store","Open the Store menu to manage upgrades.", TutorialCompletionMode.EventKey, TutorialIds.StoreOpened),
        Step("storage.upgrades","Storage Upgrade","Open Upgrades and find Storage. The Storage Shelves Upgrade increases your General storage capacity (backroom storage used by deliveries and stocking).", TutorialCompletionMode.EventKey, TutorialIds.UpgradesOpened, "ui.upgrades.storage"),
        Step("storage.buy","Increase Capacity","Purchase a Storage Shelves Upgrade to increase General storage capacity.", TutorialCompletionMode.EventKey, TutorialIds.StorageUpgradePurchased, "ui.upgrades.storage"),
        Step("storage.done","Storage Increased","Your General storage capacity increased. Bigger backroom storage lets you hold more delivered products.", TutorialCompletionMode.ManualContinue, "")
      };
      return def;
    }

    static TutorialDefinition BuildEmployeesDef()
    {
      TutorialDefinition def = ScriptableObject.CreateInstance<TutorialDefinition>();
      def.tutorialId = TutorialIds.Employees; def.displayName = "Employees"; def.trigger = TutorialTriggerType.EmployeesOpened; def.priority = 30; def.canSkip = true;
      def.steps = new List<TutorialStep> {
        Step("employees.open","Employees","Open Store > Employees to manage your staff.", TutorialCompletionMode.EventKey, TutorialIds.EmployeesOpened),
        Step("employees.roles","Hiring and Roles","Hire employees for checkout, unloading, stocking, and production sections. Each role affects store operations.", TutorialCompletionMode.ManualContinue, "", "ui.employees.rows"),
        Step("employees.wages","Daily Wages","Each employee has a daily wage. Wages are automatically deducted from your money at the end of each day, not when you hire.", TutorialCompletionMode.ManualContinue, "", "ui.employees.wages"),
        Step("employees.done","Payroll Planning","Keep enough cash to cover daily payroll when the day ends.", TutorialCompletionMode.ManualContinue, "")
      };
      return def;
    }

    static TutorialDefinition BuildProductionDef()
    {
      TutorialDefinition def = ScriptableObject.CreateInstance<TutorialDefinition>();
      def.tutorialId = TutorialIds.Production; def.displayName = "Production Sections"; def.trigger = TutorialTriggerType.SectionUnlocked; def.priority = 40; def.canSkip = true;
      def.steps = new List<TutorialStep> {
        Step("production.intro","Production Sections","Butcher, Bakery, and Deli sections produce finished goods for customers.", TutorialCompletionMode.EventKey, TutorialIds.ProductionUnlocked),
        Step("production.materials","Raw Materials","Production needs raw ingredients. Ingredients are kept in Storage/backroom and are used by staff, not sold on retail shelves.", TutorialCompletionMode.ManualContinue, ""),
        Step("production.capacity","Staff and Capacity","Staffed sections consume available ingredients and produce finished goods up to the section's storage capacity. Upgrade section storage to hold more finished goods.", TutorialCompletionMode.ManualContinue, ""),
        Step("production.done","Keep Producing","Keep ingredients stocked and sections staffed so production can continue.", TutorialCompletionMode.ManualContinue, "")
      };
      return def;
    }

    static TutorialDefinition BuildAlcoholDef()
    {
      TutorialDefinition def = ScriptableObject.CreateInstance<TutorialDefinition>();
      def.tutorialId = TutorialIds.AlcoholLicense; def.displayName = "Alcohol License"; def.trigger = TutorialTriggerType.AlcoholRelevant; def.priority = 50; def.canSkip = true;
      def.steps = new List<TutorialStep> {
        Step("alcohol.intro","Alcohol License","Selling alcohol requires a license. Open the Alcohol section in Store > Upgrades to manage it.", TutorialCompletionMode.EventKey, TutorialIds.AlcoholOpened, "ui.upgrades.alcohol"),
        Step("alcohol.stage1","Background Check","File the background check first. It has a fee and takes in-game days to process.", TutorialCompletionMode.EventKey, TutorialIds.AlcoholStage1Filed, "ui.upgrades.license1"),
        Step("alcohol.stage1wait","Processing","The background check is processing. In-game days advance the application; check remaining time in the Alcohol License status.", TutorialCompletionMode.EventKey, TutorialIds.AlcoholStage1Approved, "ui.upgrades.license1"),
        Step("alcohol.stage2","Final Paperwork","Background check approved. File the final paperwork. It has another fee and can fail, so keep enough cash.", TutorialCompletionMode.EventKey, TutorialIds.AlcoholStage2Filed, "ui.upgrades.license2"),
        Step("alcohol.approved","License Approved","When approved, you can purchase/open the Alcohol section and sell alcohol products.", TutorialCompletionMode.EventKey, TutorialIds.AlcoholApproved, "ui.upgrades.alcohol")
      };
      return def;
    }

    static TutorialStep Step(string id, string title, string body, TutorialCompletionMode mode, string key, string targetKey = null)
    {
      return new TutorialStep
      {
        stepId = id,
        title = title,
        body = body,
        completionMode = mode,
        completionKey = key,
        targetKey = targetKey,
        targetKind = string.IsNullOrEmpty(targetKey) ? TutorialTargetKind.None : TutorialTargetKind.UI,
        showContinue = mode == TutorialCompletionMode.ManualContinue,
        autoAdvanceOnComplete = true
      };
    }

    void RefreshUI()
    {
      if (ui == null) return;
      if (_active == null || IsBlocked() || _state == null || !_state.tutorialsEnabled)
      {
        ui.Hide();
        return;
      }
      TutorialStep step = ActiveStep;
      if (step == null) { ui.Hide(); return; }
      ui.Show(_active, step, _activeStepIndex, _active.steps.Count, _active.canSkip);
      if (targets != null) ui.SetTarget(targets, step);
    }

    void RaiseChanged() { if (Changed != null) Changed(); }

    static int GetFixedLevel(List<FixedLevelSave> levels, string key)
    {
      if (levels == null || string.IsNullOrEmpty(key)) return 1;
      for (int i = 0; i < levels.Count; i++) if (levels[i] != null && levels[i].key == key) return Mathf.Max(1, levels[i].level);
      return 1;
    }

    static bool HasAnyEmployees(List<EmployeeSave> employees)
    {
      if (employees == null) return false;
      for (int i = 0; i < employees.Count; i++) if (employees[i] != null && employees[i].count > 0) return true;
      return false;
    }

    static bool HasAnySectionUnlocked(List<SectionSave> sections, StoreSectionType type)
    {
      if (sections == null) return false;
      for (int i = 0; i < sections.Count; i++) if (sections[i] != null && sections[i].type == type && sections[i].unlocked) return true;
      return false;
    }
  }
}
