using System;
using System.Collections.Generic;
using UnityEngine;
using Supermarket.Employees;
using Supermarket.Products;
using Supermarket.Progression;
using Supermarket.Store;
using Supermarket.Tutorial;
using ConfigSection = Supermarket.Config.StoreSectionType;

namespace Supermarket.Core
{
    [Serializable]
    public class SectionSave
    {
        public ConfigSection type;
        public bool unlocked;
        public SectionSave() { }
        public SectionSave(ConfigSection type, bool unlocked) { this.type = type; this.unlocked = unlocked; }
    }

    [Serializable]
    public class EmployeeSave
    {
        public EmployeeRole role;
        public int count;
        public EmployeeSave() { }
        public EmployeeSave(EmployeeRole role, int count) { this.role = role; this.count = count; }
    }

    [Serializable]
    public class FixedLevelSave
    {
        public string key;
        public int level;
        public FixedLevelSave() { }
        public FixedLevelSave(string key, int level) { this.key = key; this.level = level; }
    }

    [Serializable]
    public class LicenseSaveData
    {
        public LicenseStage stage;
        public int filedDay;
        public int dueDay;
        public bool willFail;
    }

    [Serializable]
    public class GameSaveData
    {
        public int version = 6;
        public int money;
        public int day;
        public float elapsedSeconds;
        public bool dayEnded;
        public float lastIncome;
        public float lastWages;
        public float lastOrders;
        public float totalIncome;
        public float totalWages;
        public float totalOrders;
        public float projectedDailySales;
        public float dailyWageCommitment;
        public float plannedDailySales;
        public bool salesPlanInitialized;
        public int checkoutLanes;
        public int loadingZones;

        public List<SectionSave> sections = new List<SectionSave>();
        public List<EmployeeSave> employees = new List<EmployeeSave>();
        public List<StockEntry> storage = new List<StockEntry>();
        public List<StockEntry> shelf = new List<StockEntry>();
        public List<StockEntry> finished = new List<StockEntry>();
        public List<Delivery> deliveries = new List<Delivery>();
        public List<FixedLevelSave> fixedLevels = new List<FixedLevelSave>();
        public List<FixtureSave> fixtures = new List<FixtureSave>();
        public List<string> pendingSales = new List<string>();
        public List<StockEntry> lastSales = new List<StockEntry>();
        public List<string> completedTasks = new List<string>();
        public LicenseSaveData license = new LicenseSaveData();
        public DayReport pendingDayReport;
        public TutorialRuntimeState tutorial = new TutorialRuntimeState();
    }

    /// <summary>Full-game persistence through PlayerPrefs (WebGL-safe, no file I/O).</summary>
    public class GameSave : MonoBehaviour
    {
        public const string SaveKey = "supermarket.game-state.v3";

        // SaveSoon() coalesces bursts of state changes (e.g. day-rollover
        // inventory processing) into one PlayerPrefs flush. Explicit Save()
        // calls (day boundaries, pause/focus/quit) still flush immediately.
        public const float SaveDebounceSeconds = 4f;
        const string CorruptSaveKey = SaveKey + ".corrupt";

        public GameManager game;

        bool _dirty;
        float _flushAt;

        public bool HasSave { get { return PlayerPrefs.HasKey(SaveKey); } }

        public void Save()
        {
            _dirty = false;
            if (game == null) return;
            string json = JsonUtility.ToJson(game.CollectSave());
            PlayerPrefs.SetString(SaveKey, json);
            PlayerPrefs.Save();
        }

        /// <summary>Marks the game dirty and flushes once the debounce window elapses.</summary>
        public void SaveSoon()
        {
            if (game == null) return;
            // EditMode tests never tick Update; keep saves synchronous there.
            if (Application.isEditor && !Application.isPlaying)
            {
                Save();
                return;
            }
            _dirty = true;
            _flushAt = Time.unscaledTime + SaveDebounceSeconds;
        }

        void Update()
        {
            if (_dirty && Time.unscaledTime >= _flushAt) Save();
        }

        public bool Load()
        {
            if (game == null || !PlayerPrefs.HasKey(SaveKey)) return false;
            string raw = PlayerPrefs.GetString(SaveKey);
            try
            {
                GameSaveData data = JsonUtility.FromJson<GameSaveData>(raw);
                if (data == null || (data.version != 3 && data.version != 4 && data.version != 5 && data.version != 6))
                {
                    Quarantine(raw, "unsupported or empty save payload");
                    return false;
                }
                bool legacyTutorial = data.version < 6;
                if (data.version < 4) data.version = 4;
                if (data.version < 5) data.version = 5;
                if (data.version < 6) data.version = 6;
                Normalize(data);
                if (legacyTutorial) data.tutorial.SetBool("__legacy_v5", true);
                game.ApplySave(data);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("Could not load game save: " + e.Message);
                Quarantine(raw, "could not parse saved game: " + e.Message);
                return false;
            }
        }

        // Guarantees ApplySave can trust list/license shapes even for legacy,
        // partial or hand-edited payloads (missing fields, null entries).
        static void Normalize(GameSaveData data)
        {
            if (data.sections == null) data.sections = new List<SectionSave>();
            if (data.employees == null) data.employees = new List<EmployeeSave>();
            if (data.storage == null) data.storage = new List<StockEntry>();
            if (data.shelf == null) data.shelf = new List<StockEntry>();
            if (data.finished == null) data.finished = new List<StockEntry>();
            if (data.deliveries == null) data.deliveries = new List<Delivery>();
            if (data.fixedLevels == null) data.fixedLevels = new List<FixedLevelSave>();
            if (data.fixtures == null) data.fixtures = new List<FixtureSave>();
            data.sections.RemoveAll(e => e == null);
            data.employees.RemoveAll(e => e == null);
            data.storage.RemoveAll(e => e == null);
            data.shelf.RemoveAll(e => e == null);
            data.finished.RemoveAll(e => e == null);
            data.deliveries.RemoveAll(e => e == null);
            data.fixedLevels.RemoveAll(e => e == null);
            data.fixtures.RemoveAll(e => e == null);
            if (data.pendingSales == null) data.pendingSales = new List<string>();
            if (data.lastSales == null) data.lastSales = new List<StockEntry>();
            if (data.completedTasks == null) data.completedTasks = new List<string>();
            if (data.license == null) data.license = new LicenseSaveData();
            if (data.tutorial == null) data.tutorial = new TutorialRuntimeState();
            data.tutorial.Normalize();
            // JsonUtility materializes a zeroed DayReport even when the JSON
            // field is missing or explicitly null. That would show a bogus
            // "Day 0 Complete" popup after loading older saves.
            if (data.pendingDayReport != null && data.pendingDayReport.day <= 0)
                data.pendingDayReport = null;
        }

        // Keeps the bad payload recoverable instead of letting the next
        // starter-state save silently destroy it.
        static void Quarantine(string raw, string reason)
        {
            try
            {
                Debug.LogWarning("GameSave: " + reason + ". Payload kept under '" + CorruptSaveKey + "'.");
                if (!string.IsNullOrEmpty(raw))
                {
                    PlayerPrefs.SetString(CorruptSaveKey, raw);
                    PlayerPrefs.Save();
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("GameSave: could not quarantine saved game: " + e.Message);
            }
        }

        public void ResetGame()
        {
            PlayerPrefs.DeleteKey(SaveKey);
            PlayerPrefs.Save();
            if (game != null) game.ResetAll();
        }

        void OnApplicationPause(bool paused) { if (paused) Save(); }
        void OnApplicationFocus(bool focused) { if (!focused) Save(); }
        void OnApplicationQuit() { Save(); }
    }
}
