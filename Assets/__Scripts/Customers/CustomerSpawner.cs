using System.Collections.Generic;
using UnityEngine;
using Supermarket.Building;
using Supermarket.Core;

namespace Supermarket.Customers
{
    /// <summary>
    /// Non-visual customer checkout simulator. It keeps the same sales timing role
    /// as the former visual shopper spawner: when the store is open, simulated
    /// customers periodically reach checkout and trigger SalesProcessor sales.
    /// No customer GameObjects, prefabs, or route transforms are created.
    /// </summary>
    public class CustomerSpawner : MonoBehaviour
    {
        public GameClock clock;
        public BuildController buildController;
        public SalesProcessor sales;

        [Header("Simulation")]
        public int maxActiveCustomers = 8;
        public float spawnIntervalSeconds = 2.5f;
        public float walkSpeed = 2.5f;
        public float pauseAtStops = 0.6f;

        struct SimCustomer
        {
            public float timeToCheckout;
            public float timeToExit;
            public bool checkedOut;
        }

        readonly List<SimCustomer> _active = new List<SimCustomer>();
        float _spawnTimer;

        public int ActiveCount { get { return _active.Count; } }

        void Start()
        {
            Initialize();
        }

        /// <summary>Resolves references and subscribes to the clock; safe in edit mode tests.</summary>
        public void Initialize()
        {
            if (clock == null) clock = FindFirstObjectByType<GameClock>();
            if (buildController == null) buildController = FindFirstObjectByType<BuildController>();
            if (sales == null) sales = FindFirstObjectByType<SalesProcessor>();
            if (clock != null)
            {
                clock.DayEnding -= OnDayEnding;
                clock.DayEnding += OnDayEnding;
            }
            _spawnTimer = Mathf.Max(0f, spawnIntervalSeconds);
        }

        void OnDestroy()
        {
            if (clock != null) clock.DayEnding -= OnDayEnding;
            ClearAll();
        }

        void Update()
        {
            Tick(Time.deltaTime);
        }

        public void Tick(float deltaTime)
        {
            if (!CanSimulate) return;
            if (deltaTime <= 0f) return;

            _spawnTimer += deltaTime;
            float interval = Mathf.Max(0.1f, spawnIntervalSeconds);
            while (_spawnTimer >= interval)
            {
                _spawnTimer -= interval;
                Spawn();
            }

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                SimCustomer customer = _active[i];
                if (!customer.checkedOut)
                {
                    customer.timeToCheckout -= deltaTime;
                    if (customer.timeToCheckout <= 0f)
                    {
                        customer.checkedOut = true;
                        if (sales != null) sales.TrySellNextCustomer();
                    }
                    _active[i] = customer;
                    continue;
                }

                customer.timeToExit -= deltaTime;
                if (customer.timeToExit <= 0f)
                {
                    _active.RemoveAt(i);
                    continue;
                }

                _active[i] = customer;
            }
        }

        bool CanSimulate
        {
            get
            {
                if (clock != null && (clock.DayEnded || clock.IsPaused)) return false;
                if (buildController != null && buildController.IsInBuildMode) return false;
                return true;
            }
        }

        void Spawn()
        {
            if (_active.Count >= Mathf.Max(0, maxActiveCustomers)) return;
            if (sales != null && sales.PendingSales != null && sales.PendingSales.Count == 0 && sales.PlanInitialized)
                return;

            _active.Add(new SimCustomer
            {
                timeToCheckout = Mathf.Max(0.1f, spawnIntervalSeconds),
                timeToExit = Mathf.Max(0.1f, spawnIntervalSeconds),
                checkedOut = false
            });
        }

        void OnDayEnding(int finishedDay)
        {
            // Only clear simulated customers here. SalesProcessor.FinishDay is
            // owned solely by GameManager.OnDayEnding (single caller).
            ClearAll();
        }

        public void ClearAll()
        {
            _active.Clear();
            _spawnTimer = Mathf.Max(0f, spawnIntervalSeconds);
        }
    }
}
