using System;
using System.Collections.Generic;
using UnityEngine;
using Supermarket.Config;
using Supermarket.Economy;
using Supermarket.Employees;
using Supermarket.Products;
using Supermarket.Progression;
using Supermarket.Store;

namespace Supermarket.Customers
{
    /// <summary>
    /// Plans a day's sales from demand, stock, staffing and checkout capacity,
    /// then consumes that plan one unit at a time as customers reach checkout.
    /// Each checkout credits the wallet immediately through Economy.RecordSale.
    /// </summary>
    public class SalesProcessor : MonoBehaviour
    {
        const float ProjectionProgressFloor = 0.02f;
        const float ProjectionRampStart = 0.08f;
        const float ProjectionRampEnd = 0.35f;

        public GameConfig config;
        public ProductCatalog catalog;
        public Inventory inventory;
        public Economy.Economy economy;
        public EmployeeManager employees;
        public SectionManager sections;
        public ProgressionManager progression;
        public UpgradeSystem upgrades;
        public Core.GameClock clock;

        public Dictionary<string, int> LastSales = new Dictionary<string, int>();
        public List<string> PendingSales = new List<string>();

        public int LastUnitsSold { get; private set; }
        public float LastRevenue { get; private set; }
        public float PlannedDailySales { get; private set; }
        public bool PlanInitialized { get; private set; }

        int _businessDay = 1;

        /// <summary>Unlock/license availability only; demand exists before staffing is hired.</summary>
        public bool IsProductAvailable(ProductInfo product)
        {
            if (product == null || catalog == null) return false;
            if (sections != null && !sections.IsUnlocked(product.section)) return false;
            if (product.requiresLicense && progression != null && !progression.CanSellAlcohol) return false;
            return true;
        }

        public bool CanSell(ProductInfo product)
        {
            if (!IsProductAvailable(product)) return false;
            return employees != null && employees.CanSell(product.section);
        }

        public int EstimateDemand(string productId, int businessDay)
        {
            if (catalog == null || config == null) return 0;
            ProductInfo p = catalog.Get(productId);
            if (!IsProductAvailable(p)) return 0;
            if (p.baseDailyDemand <= 0f) return 0;
            float growth = 1f + Mathf.Min(2f, Mathf.Max(0, businessDay - 1) * config.demandGrowthPerDay / 10f);
            float demand = p.baseDailyDemand * growth;
            return Mathf.Max(1, Mathf.RoundToInt(demand));
        }

        public int CheckoutCapacity()
        {
            if (config == null || employees == null || sections == null) return 0;
            int staff = employees.Count(EmployeeRole.Checkout);
            int lanes = sections.CheckoutLanes;
            if (staff <= 0 || lanes <= 0) return 0;
            float efficiency = 0f;
            for (int i = 0; i < lanes; i++) efficiency += upgrades == null ? 1f : upgrades.CheckoutEfficiency(i);
            // Average (not sum) lane efficiency: capacity must scale with
            // staff count, not staff × lanes (which was quadratic in lanes).
            efficiency /= lanes;
            float perLane = Mathf.Max(1, config.checkoutCustomersPerEmployee);
            return Mathf.Max(0, Mathf.RoundToInt(staff * perLane * efficiency));
        }

        /// <summary>Starts a new day's plan. Existing stats and pending sales are cleared.</summary>
        public void BeginDay(int businessDay)
        {
            _businessDay = Mathf.Max(1, businessDay);
            LastSales.Clear();
            LastUnitsSold = 0;
            LastRevenue = 0f;
            PlanInitialized = true;
            RebuildPlan(false);
        }

        /// <summary>
        /// Rebuilds the remaining plan after staffing, section or stock changes.
        /// Already-sold units are preserved in LastSales and are not planned twice.
        /// </summary>
        public void RefreshPlan(int businessDay)
        {
            if (businessDay > 0) _businessDay = businessDay;
            if (!PlanInitialized) return;
            RebuildPlan(true);
        }

        /// <summary>Recomputes and publishes the projected HUD value without touching the plan.</summary>
        public void RefreshProjection()
        {
            PushProjection();
        }

        void RebuildPlan(bool preserveSold)
        {
            PendingSales = new List<string>();
            PlannedDailySales = 0f;

            if (catalog == null || inventory == null) { PushProjection(); return; }

            int capacity = CheckoutCapacity();
            if (preserveSold) capacity -= LastUnitsSold;
            if (capacity <= 0) { PushProjection(); return; }

            List<ProductInfo> products = new List<ProductInfo>();
            List<int> remaining = new List<int>();
            int totalDemand = 0;

            for (int i = 0; i < catalog.products.Count; i++)
            {
                ProductInfo p = catalog.products[i];
                if (!CanSell(p) || p.baseDailyDemand <= 0f) continue;

                int demand = EstimateDemand(p.id, _businessDay);
                if (preserveSold)
                {
                    int sold;
                    if (LastSales.TryGetValue(p.id, out sold)) demand -= sold;
                }
                if (demand <= 0) continue;

                int onShelf = p.kind == ProductKind.Finished
                    ? inventory.FinishedCount(p.id)
                    : inventory.ShelfCount(p.id);
                if (onShelf <= 0) continue;

                products.Add(p);
                remaining.Add(Mathf.Min(demand, onShelf));
                totalDemand += remaining[remaining.Count - 1];
            }

            if (totalDemand <= 0) { PushProjection(); return; }

            float factor = Mathf.Min(1f, (float)capacity / totalDemand);
            int plannedUnits = 0;
            for (int i = 0; i < products.Count; i++)
            {
                int wanted = Mathf.FloorToInt(remaining[i] * factor);
                if (wanted <= 0) continue;
                wanted = Mathf.Min(wanted, capacity - plannedUnits);
                if (wanted <= 0) break;
                remaining[i] = wanted;
                plannedUnits += wanted;
            }

            // Round-robin so a single product cannot consume the whole queue.
            bool anyLeft = true;
            while (anyLeft && PendingSales.Count < plannedUnits)
            {
                anyLeft = false;
                for (int i = 0; i < products.Count && PendingSales.Count < plannedUnits; i++)
                {
                    if (remaining[i] <= 0) continue;
                    PendingSales.Add(products[i].id);
                    remaining[i]--;
                    anyLeft = true;
                }
            }

            for (int i = 0; i < PendingSales.Count; i++)
            {
                ProductInfo p = catalog.Get(PendingSales[i]);
                if (p != null) PlannedDailySales += Mathf.Max(0f, p.salePrice);
            }
            if (preserveSold) PlannedDailySales += LastRevenue;

            PushProjection();
        }

        /// <summary>Sells one planned unit when a customer reaches checkout.</summary>
        public bool TrySellNextCustomer()
        {
            if (PendingSales.Count <= 0 || inventory == null || economy == null || catalog == null)
            {
                PushProjection();
                return false;
            }

            int guard = PendingSales.Count;
            while (guard-- > 0 && PendingSales.Count > 0)
            {
                string id = PendingSales[0];
                PendingSales.RemoveAt(0);

                ProductInfo p = catalog.Get(id);
                if (p == null) continue;

                int sold = p.kind == ProductKind.Finished
                    ? inventory.TakeFromFinished(id, 1)
                    : inventory.TakeFromShelf(id, 1);
                if (sold <= 0) continue;

                float revenue = Mathf.Max(0f, p.salePrice);
                economy.RecordSale(revenue);

                int previous;
                LastSales.TryGetValue(id, out previous);
                LastSales[id] = previous + sold;
                LastUnitsSold += sold;
                LastRevenue += revenue * sold;

                PushProjection();
                return true;
            }

            PushProjection();
            return false;
        }

        /// <summary>Ends the plan. Sales already recorded during the day are kept.</summary>
        public void FinishDay()
        {
            PendingSales.Clear();
            PlanInitialized = false;
            PushProjection();
        }

        /// <summary>Legacy one-shot helper used by tests and editor tooling.</summary>
        public void ProcessDay(int businessDay)
        {
            BeginDay(businessDay);
            while (TrySellNextCustomer()) { }
        }

        public void ClearPlan()
        {
            PendingSales.Clear();
            LastSales.Clear();
            LastUnitsSold = 0;
            LastRevenue = 0f;
            PlannedDailySales = 0f;
            PlanInitialized = false;
            PushProjection();
        }

        /// <summary>Restores a mid-day plan and the sales already made that day.</summary>
        public void RestorePlan(List<string> pendingSales, List<StockEntry> lastSales, float plannedDailySales)
        {
            PendingSales = new List<string>();
            if (pendingSales != null)
            {
                for (int i = 0; i < pendingSales.Count; i++)
                    if (!string.IsNullOrEmpty(pendingSales[i])) PendingSales.Add(pendingSales[i]);
            }

            LastSales.Clear();
            LastUnitsSold = 0;
            LastRevenue = 0f;
            if (lastSales != null)
            {
                for (int i = 0; i < lastSales.Count; i++)
                {
                    StockEntry entry = lastSales[i];
                    if (entry == null || string.IsNullOrEmpty(entry.id) || entry.amount <= 0) continue;
                    LastSales[entry.id] = entry.amount;
                    LastUnitsSold += entry.amount;
                    ProductInfo p = catalog == null ? null : catalog.Get(entry.id);
                    if (p != null) LastRevenue += entry.amount * Mathf.Max(0f, p.salePrice);
                }
            }

            PlannedDailySales = Mathf.Max(0f, plannedDailySales);
            PlanInitialized = true;
            PushProjection();
        }

        public List<string> SnapshotPendingSales()
        {
            return new List<string>(PendingSales);
        }

        public List<StockEntry> SnapshotLastSales()
        {
            List<StockEntry> snapshot = new List<StockEntry>();
            foreach (KeyValuePair<string, int> pair in LastSales)
                if (!string.IsNullOrEmpty(pair.Key) && pair.Value > 0)
                    snapshot.Add(new StockEntry(pair.Key, pair.Value));
            return snapshot;
        }

        /// <summary>
        /// Projects the full-day sales from the sales already made and the
        /// elapsed fraction of the business day, capped by the feasible plan.
        /// </summary>
        public float ProjectedDailySales()
        {
            float sold = economy == null ? 0f : Mathf.Max(0f, economy.LastDayIncome);
            if (sold <= 0f) return PlannedDailySales;
            if (PlannedDailySales <= 0f) return sold;

            float progress = clock == null ? 0f : Mathf.Clamp01(clock.DayProgress);
            float sampled = sold / Mathf.Max(ProjectionProgressFloor, progress);

            // Early in the day a single checkout would otherwise imply an
            // unrealistically low full-day rate. Ramp from the stable plan to
            // the sampled pace so the HUD moves gradually and deterministically.
            float ramp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ProjectionRampStart, ProjectionRampEnd, progress));
            float projected = Mathf.Lerp(PlannedDailySales, sampled, ramp);
            return Mathf.Min(PlannedDailySales, projected);
        }

        void PushProjection()
        {
            if (economy == null) return;
            float wages = employees == null ? 0f : (float)employees.DailyWages;
            economy.SetProjection(ProjectedDailySales(), wages, PlannedDailySales);
        }
    }
}
