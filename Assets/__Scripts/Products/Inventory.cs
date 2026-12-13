using System;
using System.Collections.Generic;
using UnityEngine;
using Supermarket.Config;
using Supermarket.Core;
using Supermarket.Employees;
using Supermarket.Store;

namespace Supermarket.Products
{
    [Serializable]
    public class StockEntry
    {
        public string id;
        public int amount;

        public StockEntry() { }
        public StockEntry(string id, int amount) { this.id = id; this.amount = amount; }
    }

    [Serializable]
    public class Delivery
    {
        public string productId;
        public int quantity;
        public int arrivalDay;
        public int stall = -1;
    }

    /// <summary>
    /// All product stock: storage racks, general/alcohol shelves, and finished
    /// goods from the staffed sections. Trucks queue when there are no unloaders.
    /// </summary>
    public class Inventory : MonoBehaviour
    {
        public ProductCatalog catalog;
        public SectionManager sections;
        public EmployeeManager employees;
        public UpgradeSystem upgrades;
        public NotificationCenter notices;

        public List<StockEntry> storage = new List<StockEntry>();
        public List<StockEntry> shelf = new List<StockEntry>();
        public List<StockEntry> finished = new List<StockEntry>();
        public List<Delivery> deliveries = new List<Delivery>();

        readonly Dictionary<string, int> _storage = new Dictionary<string, int>();
        readonly Dictionary<string, int> _shelf = new Dictionary<string, int>();
        readonly Dictionary<string, int> _finished = new Dictionary<string, int>();

        public event Action Changed;

        // While >0, Raise() only records dirtiness; EndBatch raises once.
        // Day-rollover processing (arrivals/unloading/stocking/production)
        // batches so subscribers don't rebuild plans/panels/saves per product.
        int _batchDepth;
        bool _batchDirty;

        public void BeginBatch()
        {
            _batchDepth++;
        }

        public void EndBatch()
        {
            if (_batchDepth > 0) _batchDepth--;
            if (_batchDepth == 0 && _batchDirty)
            {
                _batchDirty = false;
                Raise();
            }
        }

        const int StorageShelves = 3;
        const int DefaultSectionStorageCapacity = 20;

        static readonly StoreSectionType[] ProductionSections =
        {
            StoreSectionType.Butcher,
            StoreSectionType.Bakery,
            StoreSectionType.Deli
        };

        void Awake()
        {
            RebuildCaches();
            NormalizeIngredients();
        }

        /// <summary>
        /// Ensures every catalog product has a known stock key (0 by default).
        /// Inventory remains store-state driven; this just makes newly-added products visible.
        /// </summary>
        public void EnsureProductSlots()
        {
            if (catalog == null || catalog.products == null) return;
            bool changed = false;
            for (int i = 0; i < catalog.products.Count; i++)
            {
                ProductInfo p = catalog.products[i];
                if (p == null || string.IsNullOrEmpty(p.id)) continue;
                if (p.kind == ProductKind.Finished)
                {
                    if (!_finished.ContainsKey(p.id)) { _finished[p.id] = 0; changed = true; }
                }
                else
                {
                    if (!_storage.ContainsKey(p.id)) { _storage[p.id] = 0; changed = true; }
                    if (!_shelf.ContainsKey(p.id)) { _shelf[p.id] = 0; changed = true; }
                }
            }
            if (changed) Raise();
        }

        void RebuildCaches()
        {
            _storage.Clear();
            _shelf.Clear();
            _finished.Clear();
            CopyTo(storage, _storage);
            CopyTo(shelf, _shelf);
            CopyTo(finished, _finished);
        }

        static void CopyTo(List<StockEntry> source, Dictionary<string, int> target)
        {
            if (source == null) return;
            for (int i = 0; i < source.Count; i++)
            {
                StockEntry e = source[i];
                if (e == null || string.IsNullOrEmpty(e.id)) continue;
                target[e.id] = Mathf.Max(0, e.amount);
            }
        }

        public int StorageCount(string id) { return Get(_storage, id); }
        public int ShelfCount(string id) { return Get(_shelf, id); }
        public int FinishedCount(string id) { return Get(_finished, id); }

        static int Get(Dictionary<string, int> source, string id)
        {
            int value;
            return string.IsNullOrEmpty(id) ? 0 : (source.TryGetValue(id, out value) ? value : 0);
        }

        static void Set(Dictionary<string, int> source, string id, int value)
        {
            if (string.IsNullOrEmpty(id)) return;
            source[id] = Mathf.Max(0, value);
        }

        public void AddStorage(string id, int amount) { Set(_storage, id, StorageCount(id) + amount); Raise(); }
        public void AddShelf(string id, int amount) { Set(_shelf, id, ShelfCount(id) + amount); Raise(); }

        /// <summary>Adds finished goods, clamped to the section's storage capacity.</summary>
        public void AddFinished(string id, int amount)
        {
            if (amount <= 0) return;

            ProductInfo p = catalog == null ? null : catalog.Get(id);
            if (p != null)
            {
                int room = Mathf.Max(0, FinishedCapacity(p.section) - FinishedUsed(p.section));
                amount = Mathf.Min(amount, room);
            }
            if (amount <= 0) return;

            Set(_finished, id, FinishedCount(id) + amount);
            Raise();
        }

        public int TakeFromStorage(string id, int amount)
        {
            int taken = Mathf.Min(Mathf.Max(0, amount), StorageCount(id));
            if (taken > 0) Set(_storage, id, StorageCount(id) - taken);
            return taken;
        }

        public int TakeFromShelf(string id, int amount)
        {
            int taken = Mathf.Min(Mathf.Max(0, amount), ShelfCount(id));
            if (taken > 0) Set(_shelf, id, ShelfCount(id) - taken);
            return taken;
        }

        public int TakeFromFinished(string id, int amount)
        {
            int taken = Mathf.Min(Mathf.Max(0, amount), FinishedCount(id));
            if (taken > 0) Set(_finished, id, FinishedCount(id) - taken);
            return taken;
        }

        /// <summary>Finished-goods room for a production section (storage upgrade level).</summary>
        public int FinishedCapacity(StoreSectionType section)
        {
            int capacity = upgrades == null ? 0 : upgrades.SectionStorageCapacity(section);
            return capacity > 0 ? capacity : DefaultSectionStorageCapacity;
        }

        /// <summary>Finished goods currently on a production section's shelves.</summary>
        public int FinishedUsed(StoreSectionType section)
        {
            if (catalog == null || catalog.products == null) return 0;
            int total = 0;
            for (int i = 0; i < catalog.products.Count; i++)
            {
                ProductInfo p = catalog.products[i];
                if (p == null || p.kind != ProductKind.Finished || p.section != section) continue;
                total += FinishedCount(p.id);
            }
            return total;
        }

        public int TotalOnHand(string id)
        {
            return StorageCount(id) + ShelfCount(id) + FinishedCount(id) + IncomingQuantity(id);
        }

        public int IncomingQuantity(string id)
        {
            int total = 0;
            for (int i = 0; i < deliveries.Count; i++)
            {
                Delivery d = deliveries[i];
                if (d != null && d.productId == id && d.stall < 0) total += d.quantity;
            }
            return total;
        }

        public int StorageCapacity
        {
            get
            {
                if (upgrades == null || upgrades.StorageShelfProfile == null) return StorageShelves * 40;
                int total = 0;
                for (int i = 0; i < StorageShelves; i++)
                    total += upgrades.StorageShelfProfile.Capacity(upgrades.GetLevel(UpgradeSystem.StorageShelfKeyPrefix + i));
                return total;
            }
        }

        public int StorageUsed
        {
            get
            {
                int total = 0;
                foreach (KeyValuePair<string, int> pair in _storage) total += pair.Value;
                return total;
            }
        }

        public void ScheduleDelivery(string productId, int quantity, int arrivalDay)
        {
            if (string.IsNullOrEmpty(productId) || quantity <= 0) return;
            deliveries.Add(new Delivery { productId = productId, quantity = quantity, arrivalDay = arrivalDay, stall = -1 });
            Raise();
        }

        public int ActiveTrucks
        {
            get
            {
                int count = 0;
                for (int i = 0; i < deliveries.Count; i++)
                    if (deliveries[i] != null && deliveries[i].stall >= 0) count++;
                return count;
            }
        }

        /// <summary>Trucks take a stall when they arrive; extra deliveries wait outside.</summary>
        public void ProcessArrivals(int businessDay)
        {
            int stalls = sections == null ? 1 : sections.LoadingZones;
            for (int i = 0; i < deliveries.Count; i++)
            {
                Delivery d = deliveries[i];
                if (d == null || d.stall >= 0 || d.arrivalDay > businessDay) continue;
                if (ActiveTrucks >= stalls) break;
                d.stall = FreeStall(stalls);
                if (notices != null)
                    notices.Notify("A delivery of " + ProductName(d.productId) + " has arrived.", NoticeKind.Info);
            }
            Raise();
        }

        int FreeStall(int stalls)
        {
            bool[] used = new bool[stalls];
            for (int i = 0; i < deliveries.Count; i++)
            {
                Delivery d = deliveries[i];
                if (d != null && d.stall >= 0 && d.stall < stalls) used[d.stall] = true;
            }
            for (int i = 0; i < stalls; i++) if (!used[i]) return i;
            return 0;
        }

        /// <summary>Unloaders move goods from stalled trucks into storage racks.</summary>
        public void ProcessUnloading()
        {
            if (employees == null) return;
            int unloaders = employees.Count(EmployeeRole.Unloader);
            if (unloaders <= 0) return;

            float efficiency = 1f;
            if (upgrades != null && upgrades.LoadingZoneProfile != null)
            {
                int zoneLevel = upgrades.GetLevel(UpgradeSystem.LoadingZoneKeyPrefix + "0");
                efficiency = upgrades.LoadingZoneProfile.Efficiency(zoneLevel);
            }

            int budget = Mathf.RoundToInt(unloaders * 8f * efficiency);
            for (int i = 0; i < deliveries.Count && budget > 0; i++)
            {
                Delivery d = deliveries[i];
                if (d == null || d.stall < 0) continue;
                int room = Mathf.Max(0, StorageCapacity - StorageUsed);
                int moved = Mathf.Min(Mathf.Min(d.quantity, budget), room);
                if (moved < d.quantity && room <= 0)
                {
                    if (notices != null) notices.Notify("Storage racks are full.", NoticeKind.Warning);
                    break;
                }
                if (moved > 0)
                {
                    AddStorage(d.productId, moved);
                    d.quantity -= moved;
                    budget -= moved;
                }
            }

            for (int i = deliveries.Count - 1; i >= 0; i--)
                if (deliveries[i] != null && deliveries[i].stall >= 0 && deliveries[i].quantity <= 0) deliveries.RemoveAt(i);
            Raise();
        }

        /// <summary>Stockers move storage goods onto general/alcohol shelves.</summary>
        public void ProcessStocking()
        {
            if (employees == null || catalog == null) return;
            int stockers = employees.Count(EmployeeRole.Stocker);
            if (stockers <= 0) return;

            int budget = stockers * 12;
            for (int i = 0; i < catalog.products.Count && budget > 0; i++)
            {
                ProductInfo p = catalog.products[i];
                if (p == null || p.kind != ProductKind.Shelf) continue;
                if (catalog.IsIngredient(p.id)) continue;
                if (sections != null && !sections.IsUnlocked(p.section)) continue;

                int cap = PerProductShelfCap(p.section);
                int need = Mathf.Max(0, cap - ShelfCount(p.id));
                if (need <= 0) continue;
                int moved = TakeFromStorage(p.id, Mathf.Min(need, budget));
                if (moved > 0)
                {
                    AddShelf(p.id, moved);
                    budget -= moved;
                }
            }
        }

        int PerProductShelfCap(StoreSectionType section)
        {
            int total = upgrades == null ? 20 : upgrades.TotalShelfCapacity(section);
            if (total <= 0) return 20;
            int products = 0;
            if (catalog != null)
            {
                for (int i = 0; i < catalog.products.Count; i++)
                {
                    ProductInfo p = catalog.products[i];
                    if (p != null && p.kind == ProductKind.Shelf && p.section == section) products++;
                }
            }
            return Mathf.Max(4, total / Mathf.Max(1, products));
        }

        /// <summary>
        /// Butcher/bakery/deli staff turn raw storage goods into finished stock on
        /// their section's shelves. Ingredients stay in storage; each section is
        /// capped by its storage upgrade level and the room is shared round-robin
        /// across that section's recipes.
        /// </summary>
        public void ProcessProduction()
        {
            if (employees == null || catalog == null || catalog.products == null) return;

            bool changed = false;
            List<ProductInfo> recipes = new List<ProductInfo>();
            List<int> budgets = new List<int>();

            for (int s = 0; s < ProductionSections.Length; s++)
            {
                StoreSectionType section = ProductionSections[s];
                if (sections != null && !sections.IsUnlocked(section)) continue;
                if (!employees.IsSectionStaffed(section)) continue;

                recipes.Clear();
                budgets.Clear();
                for (int i = 0; i < catalog.products.Count; i++)
                {
                    ProductInfo p = catalog.products[i];
                    if (p == null || p.kind != ProductKind.Finished || p.section != section) continue;
                    if (string.IsNullOrEmpty(p.inputProductId)) continue;
                    recipes.Add(p);
                }
                if (recipes.Count == 0) continue;

                int room = Mathf.Max(0, FinishedCapacity(section) - FinishedUsed(section));
                if (room <= 0)
                {
                    NotifySectionFull(section);
                    continue;
                }

                EmployeeRole role = RoleFor(section);
                int staff = employees.Count(role);
                if (staff <= 0) continue;

                float efficiency = 1f;
                int yieldPer = 1;
                if (upgrades != null)
                {
                    UpgradeProfile profile = upgrades.ProfileFor(section);
                    if (profile != null)
                    {
                        int level = upgrades.GetLevel(UpgradeSystem.EquipmentKey(section));
                        efficiency = profile.Efficiency(level);
                        yieldPer = profile.Yield(level);
                    }
                }

                int throughput = staff * yieldPer * Mathf.Max(1, Mathf.RoundToInt(efficiency));
                if (throughput <= 0) continue;
                for (int i = 0; i < recipes.Count; i++) budgets.Add(throughput);

                // Round-robin so one recipe cannot consume the whole section capacity.
                bool progressed = true;
                while (progressed && room > 0)
                {
                    progressed = false;
                    for (int i = 0; i < recipes.Count && room > 0; i++)
                    {
                        if (budgets[i] <= 0) continue;
                        ProductInfo recipe = recipes[i];
                        int inputUnits = Mathf.Max(1, recipe.inputUnits);
                        if (StorageCount(recipe.inputProductId) < inputUnits) continue;

                        TakeFromStorage(recipe.inputProductId, inputUnits);
                        Set(_finished, recipe.id, FinishedCount(recipe.id) + 1);
                        budgets[i]--;
                        room--;
                        changed = true;
                        progressed = true;
                    }
                }

                if (room <= 0) NotifySectionFull(section);
            }

            if (changed) Raise();
        }

        void NotifySectionFull(StoreSectionType section)
        {
            if (notices == null) return;
            notices.Notify(section + " storage is full; production stopped.", NoticeKind.Warning);
        }

        static EmployeeRole RoleFor(StoreSectionType section)
        {
            switch (section)
            {
                case StoreSectionType.Butcher: return EmployeeRole.Butcher;
                case StoreSectionType.Bakery: return EmployeeRole.Bakery;
                case StoreSectionType.Deli: return EmployeeRole.Deli;
                default: return EmployeeRole.Stocker;
            }
        }

        string ProductName(string id)
        {
            ProductInfo p = catalog == null ? null : catalog.Get(id);
            return p == null ? id : p.displayName;
        }

        public void SyncLists()
        {
            WriteList(storage, _storage);
            WriteList(shelf, _shelf);
            WriteList(finished, _finished);
        }

        static void WriteList(List<StockEntry> list, Dictionary<string, int> source)
        {
            list.Clear();
            foreach (KeyValuePair<string, int> pair in source)
                if (pair.Value > 0) list.Add(new StockEntry(pair.Key, pair.Value));
        }

        public void Restore(List<StockEntry> stored, List<StockEntry> shelved, List<StockEntry> made, List<Delivery> pending)
        {
            storage = stored ?? new List<StockEntry>();
            shelf = shelved ?? new List<StockEntry>();
            finished = made ?? new List<StockEntry>();
            deliveries = pending ?? new List<Delivery>();
            RebuildCaches();
            NormalizeIngredients();
            Raise();
        }

        /// <summary>
        /// Older saves could stock ingredients onto retail shelves, where they were
        /// stranded. Move that stock back into storage so section staff can use it.
        /// Does not raise; callers own the change notification.
        /// </summary>
        void NormalizeIngredients()
        {
            if (catalog == null || catalog.products == null) return;
            for (int i = 0; i < catalog.products.Count; i++)
            {
                ProductInfo p = catalog.products[i];
                if (p == null || !catalog.IsIngredient(p.id)) continue;

                int shelved = ShelfCount(p.id);
                if (shelved <= 0) continue;
                TakeFromShelf(p.id, shelved);
                Set(_storage, p.id, StorageCount(p.id) + shelved);
            }
        }

        void Raise()
        {
            if (_batchDepth > 0)
            {
                _batchDirty = true;
                return;
            }
            if (Changed != null) Changed();
        }
    }
}
