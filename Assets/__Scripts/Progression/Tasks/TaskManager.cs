using System;
using System.Collections.Generic;
using UnityEngine;
using Supermarket.Config;
using Supermarket.Core;
using Supermarket.Store;
using GameWallet = Supermarket.Economy.Economy;

namespace Supermarket.Progression.Tasks
{
    public enum TaskCondition
    {
        Unknown = 0,
        UnlockSection = 1,
        FixedUpgradeLevel = 2,
        DayReached = 3,
        Never = 4
    }

    [Serializable]
    public class TaskDefinition
    {
        public string id;
        public string type;
        public string target;
        public int level = 1;
        public string title;
        public string description;
        public int reward;

        public TaskCondition Condition
        {
            get
            {
                if (string.Equals(type, "UnlockSection", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(type, "BuySection", StringComparison.OrdinalIgnoreCase))
                    return TaskCondition.UnlockSection;
                if (string.Equals(type, "FixedUpgradeLevel", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(type, "UpgradeLevel", StringComparison.OrdinalIgnoreCase))
                    return TaskCondition.FixedUpgradeLevel;
                if (string.Equals(type, "DayReached", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(type, "ReachDay", StringComparison.OrdinalIgnoreCase))
                    return TaskCondition.DayReached;
                if (string.Equals(type, "Never", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(type, "Manual", StringComparison.OrdinalIgnoreCase))
                    return TaskCondition.Never;
                return TaskCondition.Unknown;
            }
        }
    }

    [Serializable]
    public class TaskSetDefinition
    {
        public string id;
        public string title;
        public List<TaskDefinition> tasks = new List<TaskDefinition>();
    }

    [Serializable]
    public class TaskDatabase
    {
        public string title;
        public List<TaskSetDefinition> sets = new List<TaskSetDefinition>();
        // Legacy flat format: { "tasks": [ ... ] }
        public List<TaskDefinition> tasks = new List<TaskDefinition>();
    }

    /// <summary>
    /// JSON-driven task progression. Evaluates completion when game state changes,
    /// grants one-time rewards, and exposes completion state for UI/save.
    /// </summary>
    public class TaskManager : MonoBehaviour
    {
        [Header("Data")]
        public TextAsset taskFile;

        [Header("Dependencies")]
        public SectionManager sections;
        public GameWallet economy;
        public NotificationCenter notices;
        public UpgradeSystem upgrades;
        public GameClock clock;

        readonly List<TaskSetDefinition> _sets = new List<TaskSetDefinition>();
        readonly List<TaskDefinition> _definitions = new List<TaskDefinition>();
        readonly HashSet<string> _completed = new HashSet<string>();
        string _defaultTitle = "Tasks";

        public event Action TasksChanged;
        public event Action<TaskDefinition> TaskCompleted;

        /// <summary>Tasks in the currently active set.</summary>
        public IReadOnlyList<TaskDefinition> Definitions { get { return _definitions; } }
        public IReadOnlyList<TaskSetDefinition> Sets { get { return _sets; } }
        public string CurrentSetTitle
        {
            get
            {
                TaskSetDefinition set = ActiveSet;
                if (set != null && !string.IsNullOrWhiteSpace(set.title)) return set.title;
                return string.IsNullOrWhiteSpace(_defaultTitle) ? "Tasks" : _defaultTitle;
            }
        }

        void Awake()
        {
            if (taskFile == null)
            {
#if UNITY_EDITOR
                taskFile = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Tasks/StarterTasks.json");
#endif
            }
            LoadDefinitions(taskFile == null ? DefaultTasksJson : taskFile.text);
            Bind(sections, economy, notices, upgrades, clock);
        }

        // Fallback keeps the system working when scene wiring is missing.
        // The canonical editable source is Assets/Tasks/StarterTasks.json.
        const string DefaultTasksJson = "{\"sets\":[{\"id\":\"starter_sections\",\"title\":\"Starter Tasks\",\"tasks\":[{\"id\":\"buy_butcher\",\"type\":\"UnlockSection\",\"target\":\"Butcher\",\"title\":\"Open the Butcher\",\"description\":\"Purchase the butcher section to sell meat and fish.\",\"reward\":150},{\"id\":\"buy_bakery\",\"type\":\"UnlockSection\",\"target\":\"Bakery\",\"title\":\"Open the Bakery\",\"description\":\"Purchase the bakery section to bake and sell goods.\",\"reward\":150},{\"id\":\"buy_deli\",\"type\":\"UnlockSection\",\"target\":\"Deli\",\"title\":\"Open the Deli\",\"description\":\"Purchase the deli section to prepare and sell meals.\",\"reward\":150},{\"id\":\"buy_alcohol\",\"type\":\"UnlockSection\",\"target\":\"Alcohol\",\"title\":\"Open Alcohol\",\"description\":\"Purchase the alcohol section to sell beer and wine.\",\"reward\":250}]},{\"id\":\"free_play\",\"title\":\"Free Play\",\"tasks\":[{\"id\":\"last_as_long_as_you_can\",\"type\":\"Never\",\"target\":\"\",\"title\":\"Last as long as you can\",\"description\":\"Keep your supermarket running as long as possible.\",\"reward\":0}]}]}";

        void OnDestroy()
        {
            Unbind();
        }

        public void Bind(SectionManager sectionManager, GameWallet wallet, NotificationCenter notificationCenter)
        {
            Bind(sectionManager, wallet, notificationCenter, upgrades, clock);
        }

        public void Bind(SectionManager sectionManager, GameWallet wallet, NotificationCenter notificationCenter,
            UpgradeSystem upgradeSystem, GameClock gameClock)
        {
            Unbind();
            sections = sectionManager;
            economy = wallet;
            notices = notificationCenter;
            upgrades = upgradeSystem;
            clock = gameClock;

            if (sections != null) sections.Changed += OnStateChanged;
            if (upgrades != null) upgrades.Changed += OnStateChanged;
            if (clock != null) clock.DayChanged += OnDayChanged;
        }

        void Unbind()
        {
            if (sections != null) sections.Changed -= OnStateChanged;
            if (upgrades != null) upgrades.Changed -= OnStateChanged;
            if (clock != null) clock.DayChanged -= OnDayChanged;
        }

        void OnDayChanged(int day)
        {
            OnStateChanged();
        }

        public void LoadDefinitions(string json, bool logWarnings = true)
        {
            _sets.Clear();
            _definitions.Clear();
            _defaultTitle = "Tasks";

            if (string.IsNullOrWhiteSpace(json))
            {
                RefreshActiveDefinitions();
                RaiseTasksChanged();
                return;
            }

            TaskDatabase db = null;
            try
            {
                db = JsonUtility.FromJson<TaskDatabase>(json);
            }
            catch (Exception e)
            {
                Debug.LogWarning("TaskManager: could not parse task JSON: " + e.Message);
            }

            if (db == null)
            {
                RefreshActiveDefinitions();
                RaiseTasksChanged();
                return;
            }

            if (!string.IsNullOrWhiteSpace(db.title)) _defaultTitle = db.title;

            HashSet<string> seen = new HashSet<string>();
            if (db.sets != null && db.sets.Count > 0)
            {
                for (int i = 0; i < db.sets.Count; i++)
                {
                    TaskSetDefinition set = db.sets[i];
                    if (set == null) continue;
                    TaskSetDefinition copy = new TaskSetDefinition();
                    copy.id = set.id;
                    copy.title = set.title;
                    copy.tasks = new List<TaskDefinition>();

                    if (set.tasks != null)
                    {
                        for (int t = 0; t < set.tasks.Count; t++)
                        {
                            TaskDefinition task = ValidateTask(set.tasks[t], seen, logWarnings);
                            if (task != null) copy.tasks.Add(task);
                        }
                    }

                    if (copy.tasks.Count > 0 || !string.IsNullOrWhiteSpace(copy.title) || !string.IsNullOrWhiteSpace(copy.id))
                        _sets.Add(copy);
                }
            }
            else if (db.tasks != null)
            {
                TaskSetDefinition legacy = new TaskSetDefinition();
                legacy.id = "default";
                legacy.title = _defaultTitle;
                legacy.tasks = new List<TaskDefinition>();
                for (int i = 0; i < db.tasks.Count; i++)
                {
                    TaskDefinition task = ValidateTask(db.tasks[i], seen, logWarnings);
                    if (task != null) legacy.tasks.Add(task);
                }
                if (legacy.tasks.Count > 0) _sets.Add(legacy);
            }

            RefreshActiveDefinitions();
            RaiseTasksChanged();
        }

        TaskDefinition ValidateTask(TaskDefinition task, HashSet<string> seen, bool logWarnings)
        {
            if (task == null || string.IsNullOrWhiteSpace(task.id))
            {
                if (logWarnings) Debug.LogWarning("TaskManager: skipping task with missing id.");
                return null;
            }
            if (task.Condition == TaskCondition.Unknown)
            {
                if (logWarnings) Debug.LogWarning("TaskManager: skipping task '" + task.id + "' with unknown type '" + task.type + "'.");
                return null;
            }
            if (!seen.Add(task.id))
            {
                if (logWarnings) Debug.LogWarning("TaskManager: skipping duplicate task id '" + task.id + "'.");
                return null;
            }
            return task;
        }

        public bool IsComplete(string id)
        {
            return !string.IsNullOrEmpty(id) && _completed.Contains(id);
        }

        public int CompletedCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _definitions.Count; i++)
                {
                    TaskDefinition task = _definitions[i];
                    if (task != null && _completed.Contains(task.id)) count++;
                }
                return count;
            }
        }

        TaskSetDefinition ActiveSet
        {
            get
            {
                for (int i = 0; i < _sets.Count; i++)
                {
                    TaskSetDefinition set = _sets[i];
                    if (set == null) continue;
                    if (!IsSetComplete(set)) return set;
                }
                return _sets.Count > 0 ? _sets[_sets.Count - 1] : null;
            }
        }

        bool IsSetComplete(TaskSetDefinition set)
        {
            if (set == null || set.tasks == null || set.tasks.Count == 0) return true;
            for (int i = 0; i < set.tasks.Count; i++)
            {
                TaskDefinition task = set.tasks[i];
                if (task == null || string.IsNullOrWhiteSpace(task.id)) continue;
                if (!_completed.Contains(task.id)) return false;
            }
            return true;
        }

        void RefreshActiveDefinitions()
        {
            _definitions.Clear();
            TaskSetDefinition set = ActiveSet;
            if (set == null || set.tasks == null) return;
            for (int i = 0; i < set.tasks.Count; i++)
            {
                TaskDefinition task = set.tasks[i];
                if (task != null) _definitions.Add(task);
            }
        }

        public void Restore(IEnumerable<string> completedIds)
        {
            _completed.Clear();
            if (completedIds == null) return;
            foreach (string id in completedIds)
            {
                if (!string.IsNullOrWhiteSpace(id)) _completed.Add(id);
            }
        }

        public List<string> Snapshot()
        {
            List<string> ids = new List<string>();
            foreach (string id in _completed) ids.Add(id);
            ids.Sort(StringComparer.Ordinal);
            return ids;
        }

        public void ResetProgress()
        {
            _completed.Clear();
            RefreshActiveDefinitions();
            // Baseline (already-satisfied) tasks are marked complete silently:
            // resetting must never re-grant rewards paid in a previous run.
            EvaluateAll(false, false);
            RaiseTasksChanged();
        }

        public void EvaluateAll(bool allowNotice)
        {
            EvaluateAll(allowNotice, true);
        }

        void EvaluateAll(bool allowNotice, bool grantRewards)
        {
            bool changed = false;
            bool progressed;
            do
            {
                progressed = false;
                RefreshActiveDefinitions();
                for (int i = 0; i < _definitions.Count; i++)
                {
                    TaskDefinition task = _definitions[i];
                    if (task == null || _completed.Contains(task.id)) continue;
                    if (!IsSatisfied(task)) continue;

                    _completed.Add(task.id);
                    changed = true;
                    progressed = true;
                    if (grantRewards && task.reward > 0 && economy != null) economy.Add(task.reward);
                    if (allowNotice && notices != null)
                    {
                        string title = string.IsNullOrWhiteSpace(task.title) ? task.id : task.title;
                        string reward = task.reward > 0 ? " +$" + task.reward : string.Empty;
                        notices.Notify("Task complete: " + title + reward, NoticeKind.Success);
                    }
                    if (TaskCompleted != null) TaskCompleted(task);
                }

                if (progressed) RefreshActiveDefinitions();
            } while (progressed && IsSetComplete(ActiveSet));

            if (changed)
            {
                RefreshActiveDefinitions();
                RaiseTasksChanged();
            }
        }

        bool IsSatisfied(TaskDefinition task)
        {
            if (task == null) return false;
            switch (task.Condition)
            {
                case TaskCondition.UnlockSection:
                    return IsSectionUnlocked(task.target);
                case TaskCondition.FixedUpgradeLevel:
                    return IsFixedUpgradeAtLeast(task.target, task.level);
                case TaskCondition.DayReached:
                    return clock != null && clock.Day >= Mathf.Max(1, task.level);
                case TaskCondition.Never:
                    return false;
                default:
                    return false;
            }
        }

        bool IsSectionUnlocked(string target)
        {
            if (sections == null || string.IsNullOrWhiteSpace(target)) return false;
            if (!Enum.TryParse(target, true, out StoreSectionType section)) return false;
            return sections.IsUnlocked(section);
        }

        bool IsFixedUpgradeAtLeast(string key, int requiredLevel)
        {
            if (upgrades == null || string.IsNullOrWhiteSpace(key)) return false;
            int level = Mathf.Max(1, requiredLevel);
            return upgrades.GetLevel(key) >= level;
        }

        void OnStateChanged()
        {
            EvaluateAll(true);
        }

        void RaiseTasksChanged()
        {
            if (TasksChanged != null) TasksChanged();
        }
    }
}
