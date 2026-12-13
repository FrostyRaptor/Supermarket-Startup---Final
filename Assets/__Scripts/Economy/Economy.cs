using System;
using UnityEngine;
using Supermarket.Building;
using Supermarket.Config;

namespace Supermarket.Economy
{
    /// <summary>
    /// Real wallet for the tycoon game. Extends SimpleWallet so all existing
    /// build-system plumbing keeps working, and adds sales/wage tracking plus
    /// the projected net hourly rate shown beneath the balance in the HUD.
    /// </summary>
    public class Economy : SimpleWallet
    {
        public GameConfig config;

        public float LastDayIncome { get; private set; }
        public float LastDayWages { get; private set; }
        public float LastDayOrders { get; private set; }
        public float TotalIncome { get; private set; }
        public float TotalWages { get; private set; }
        public float TotalOrders { get; private set; }

        /// <summary>Sales expected across the whole business day.</summary>
        public float ProjectedDailySales { get; private set; }

        /// <summary>Payroll owed for the current business day.</summary>
        public float DailyWageCommitment { get; private set; }

        /// <summary>Full demand/stock/checkout projection before actual sales are extrapolated.</summary>
        public float PlannedDailySales { get; private set; }

        public event Action StatsChanged;

        protected override void Awake()
        {
            base.Awake();
            Initialize(GetStartingMoney());
            RaiseStats();
        }

        public int GetStartingMoney()
        {
            if (config == null) return Application.isEditor ? 10000 : 1000;
            int amount = Application.isEditor ? config.editorStartingMoney : config.startingMoney;
            if (amount <= 0) amount = Application.isEditor ? 10000 : 1000;
            return amount;
        }

        /// <summary>
        /// Credits a customer sale immediately. This is the only sales path used
        /// during play, so the wallet and the net counter move together.
        /// </summary>
        public void RecordSale(float amount)
        {
            int value = Mathf.Max(0, Mathf.RoundToInt(amount));
            if (value <= 0) return;
            Add(value);
            LastDayIncome += value;
            TotalIncome += value;
            RaiseStats();
        }

        /// <summary>
        /// Debits the wallet for a placed product order. Orders are tracked for the
        /// daily report but are intentionally not part of net profit.
        /// </summary>
        public void RecordOrderSpend(float amount)
        {
            int value = Mathf.Max(0, Mathf.RoundToInt(amount));
            if (value <= 0 || !TrySpend(value)) return;
            LastDayOrders += value;
            TotalOrders += value;
            RaiseStats();
        }

        /// <summary>
        /// Debits daily wages. Wages are mandatory, so the full bill is paid even
        /// when it pushes the balance below zero; the debt ends the game.
        /// </summary>
        public void ChargeWages(int amount)
        {
            int due = Mathf.Max(0, amount);
            Charge(due);
            LastDayWages += due;
            TotalWages += due;
            DailyWageCommitment = LastDayWages;
            RaiseStats();
        }

        public void BeginNewDay()
        {
            LastDayIncome = 0f;
            LastDayWages = 0f;
            LastDayOrders = 0f;
            ProjectedDailySales = 0f;
            DailyWageCommitment = 0f;
            PlannedDailySales = 0f;
            RaiseStats();
        }

        /// <summary>Sets the fixed demand/stock/checkout projection for the day.</summary>
        public void SetPlannedDailySales(float amount)
        {
            PlannedDailySales = Mathf.Max(0f, amount);
            RaiseStats();
        }

        /// <summary>
        /// Updates the projected daily sales and payroll used by the HUD counter.
        /// It does not change the wallet or the daily report totals.
        /// </summary>
        public void SetProjection(float projectedDailySales, float dailyWages)
        {
            SetProjection(projectedDailySales, dailyWages, PlannedDailySales);
        }

        /// <summary>
        /// Updates the plan, projection and payroll together so a mid-day save
        /// carries the full sales plan instead of only the projected value.
        /// </summary>
        public void SetProjection(float projectedDailySales, float dailyWages, float plannedDailySales)
        {
            ProjectedDailySales = Mathf.Max(0f, projectedDailySales);
            DailyWageCommitment = Mathf.Max(0f, dailyWages);
            PlannedDailySales = Mathf.Max(0f, plannedDailySales);
            RaiseStats();
        }

        /// <summary>Legacy rate based on completed daily totals.</summary>
        public float NetPerRealMinute
        {
            get
            {
                float minutes = config == null ? 10f : Mathf.Max(1f, config.realMinutesPerDay);
                return (LastDayIncome - LastDayWages) / minutes;
            }
        }

        /// <summary>Legacy real-hour rate kept for existing tests and tooling.</summary>
        public float NetPerRealHour { get { return NetPerRealMinute * 60f; } }

        /// <summary>
        /// Projected net profit per in-game business hour, as shown beneath the
        /// balance in the HUD. A day runs 6 AM-10 PM by default (16 hours).
        /// </summary>
        public float NetPerHour
        {
            get
            {
                float hours = config == null ? 16f : Mathf.Max(1f, config.businessHoursPerDay);
                return (ProjectedDailySales - DailyWageCommitment) / hours;
            }
        }

        public void Restore(int money, float income, float wages, float totalIncome, float totalWages)
        {
            Restore(money, income, wages, 0f, totalIncome, totalWages, 0f, 0f, 0f, 0f);
        }

        public void Restore(int money, float income, float wages, float orders,
            float totalIncome, float totalWages, float totalOrders)
        {
            Restore(money, income, wages, orders, totalIncome, totalWages, totalOrders, 0f, 0f, 0f);
        }

        public void Restore(int money, float income, float wages, float orders,
            float totalIncome, float totalWages, float totalOrders,
            float projectedDailySales, float dailyWageCommitment, float plannedDailySales)
        {
            AssignBalance(money);
            LastDayIncome = Mathf.Max(0f, income);
            LastDayWages = Mathf.Max(0f, wages);
            LastDayOrders = Mathf.Max(0f, orders);
            TotalIncome = Mathf.Max(0f, totalIncome);
            TotalWages = Mathf.Max(0f, totalWages);
            TotalOrders = Mathf.Max(0f, totalOrders);
            ProjectedDailySales = Mathf.Max(0f, projectedDailySales);
            DailyWageCommitment = Mathf.Max(0f, dailyWageCommitment);
            PlannedDailySales = Mathf.Max(0f, plannedDailySales);
            RaiseStats();
        }

        void RaiseStats()
        {
            if (StatsChanged != null) StatsChanged();
        }
    }
}
