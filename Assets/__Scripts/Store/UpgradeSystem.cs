using System;
using System.Collections.Generic;
using UnityEngine;
using Supermarket.Config;
using Supermarket.Core;
using GameWallet = Supermarket.Economy.Economy;
using Supermarket.Building;

namespace Supermarket.Store
{
    /// <summary>
    /// Tracks upgrade levels for fixed equipment (checkout lanes, loading zones,
    /// storage shelves and the butcher/bakery/deli equipment) and for placed
    /// furniture fixtures.
    /// </summary>
    public class UpgradeSystem : MonoBehaviour
    {
        public GameWallet economy;
        public NotificationCenter notices;
        public BuildGrid grid;

        readonly Dictionary<string, int> _fixedLevels = new Dictionary<string, int>();
        readonly Dictionary<string, UpgradeableFixture> _fixtures = new Dictionary<string, UpgradeableFixture>();
        readonly Dictionary<string, FixtureSave> _pendingFixtures = new Dictionary<string, FixtureSave>();
        FixedSectionLayoutSpawner _alcoholSpawner;

        public event Action Changed;
        public event Action<string, int> FixedUpgradePurchased;

        public const string CheckoutKeyPrefix = "checkout_lane_";
        public const string LoadingZoneKeyPrefix = "loading_zone_";
        public const string StorageShelfKeyPrefix = "storage_shelf_";
        public const string ButcherKey = "butcher_equipment";
        public const string BakeryKey = "bakery_equipment";
        public const string DeliKey = "deli_equipment";
        public const string ButcherStorageKey = "butcher_storage";
        public const string BakeryStorageKey = "bakery_storage";
        public const string DeliStorageKey = "deli_storage";
        public const string AlcoholStorageKey = "alcohol_storage";

        public static string EquipmentKey(StoreSectionType type)
        {
            switch (type)
            {
                case StoreSectionType.Butcher: return ButcherKey;
                case StoreSectionType.Bakery: return BakeryKey;
                case StoreSectionType.Deli: return DeliKey;
                default: return type.ToString().ToLowerInvariant();
            }
        }

        void Awake()
        {
            if (grid == null) grid = FindFirstObjectByType<BuildGrid>();
        }

        public int GetLevel(string key)
        {
            int value;
            return _fixedLevels.TryGetValue(key, out value) ? UpgradeProfile.ClampLevel(value) : 1;
        }

        public float CheckoutEfficiency(int laneIndex)
        {
            string key = CheckoutKeyPrefix + laneIndex;
            return LaneProfile != null ? LaneProfile.Efficiency(GetLevel(key)) : 1f;
        }

        public UpgradeProfile LaneProfile;
        public UpgradeProfile LoadingZoneProfile;
        public UpgradeProfile StorageShelfProfile;
        public UpgradeProfile ButcherProfile;
        public UpgradeProfile BakeryProfile;
        public UpgradeProfile DeliProfile;
        public UpgradeProfile ButcherStorageProfile;
        public UpgradeProfile BakeryStorageProfile;
        public UpgradeProfile DeliStorageProfile;
        public UpgradeProfile AlcoholStorageProfile;

        public UpgradeProfile ProfileFor(StoreSectionType type)
        {
            switch (type)
            {
                case StoreSectionType.Butcher: return ButcherProfile;
                case StoreSectionType.Bakery: return BakeryProfile;
                case StoreSectionType.Deli: return DeliProfile;
                case StoreSectionType.Checkout: return LaneProfile;
                case StoreSectionType.Storage: return StorageShelfProfile;
                default: return null;
            }
        }

        /// <summary>Storage upgrade curve for a staffed production section.</summary>
        public UpgradeProfile StorageProfileFor(StoreSectionType type)
        {
            switch (type)
            {
                case StoreSectionType.Butcher: return ButcherStorageProfile;
                case StoreSectionType.Bakery: return BakeryStorageProfile;
                case StoreSectionType.Deli: return DeliStorageProfile;
                default: return null;
            }
        }

        public static string StorageKeyFor(StoreSectionType type)
        {
            switch (type)
            {
                case StoreSectionType.Butcher: return ButcherStorageKey;
                case StoreSectionType.Bakery: return BakeryStorageKey;
                case StoreSectionType.Deli: return DeliStorageKey;
                default: return type.ToString().ToLowerInvariant() + "_storage";
            }
        }

        /// <summary>
        /// Finished-goods capacity for a production section, driven by that
        /// section's storage upgrade level. Returns 0 when unconfigured.
        /// </summary>
        public int SectionStorageCapacity(StoreSectionType type)
        {
            UpgradeProfile profile = StorageProfileFor(type);
            if (profile == null) return 0;
            return profile.Capacity(GetLevel(StorageKeyFor(type)));
        }

        public bool TryUpgradeFixed(string key, UpgradeProfile profile, string label)
        {
            if (profile == null) return false;
            int level = GetLevel(key);
            if (level >= UpgradeProfile.MaxLevel) return false;
            int cost = profile.CostForNextLevel(level);
            // Fail closed: no wallet means no upgrade (never free).
            if (economy == null || !economy.CanAfford(cost))
            {
                if (notices != null) notices.Notify("Not enough money to upgrade " + label + ".", NoticeKind.Warning);
                return false;
            }
            if (!economy.TrySpend(cost)) return false;
            _fixedLevels[key] = level + 1;
            if (notices != null) notices.Notify(label + " upgraded to level " + (level + 1) + ".", NoticeKind.Success);
            if (FixedUpgradePurchased != null) FixedUpgradePurchased(key, level + 1);
            RaiseChanged();
            return true;
        }

        /// <summary>Called by GameManager whenever the build grid spawns an object.</summary>
        public void RegisterPlaced(PlacedObject placed)
        {
            if (placed == null || placed.Definition == null || placed.Definition.upgradeProfile == null) return;
            UpgradeableFixture fixture = placed.GetComponent<UpgradeableFixture>();
            if (fixture == null) fixture = placed.gameObject.AddComponent<UpgradeableFixture>();
            fixture.Initialize(placed, placed.Definition.upgradeProfile);
            _fixtures[fixture.key] = fixture;

            FixtureSave saved;
            if (_pendingFixtures.TryGetValue(fixture.key, out saved))
            {
                fixture.Restore(saved.key, saved.level, saved.stock);
                _pendingFixtures.Remove(fixture.key);
            }
            RaiseChanged();
        }

        public void ForgetPlaced(PlacedObject placed)
        {
            if (placed == null) return;
            string key = UpgradeableFixture.MakeKey(placed);
            _fixtures.Remove(key);
            RaiseChanged();
        }

        public IReadOnlyDictionary<string, UpgradeableFixture> Fixtures { get { return _fixtures; } }

        /// <summary>
        /// Alcohol shelves are authored fixed equipment, so their capacity comes
        /// from the single shared storage upgrade instead of per-fixture levels.
        /// </summary>
        public int AlcoholShelfCapacity
        {
            get
            {
                int shelves = 34;
                // Resolve once and cache; this getter is hit during stocking
                // and HUD statistics refreshes.
                if (_alcoholSpawner == null) _alcoholSpawner = FindFirstObjectByType<FixedSectionLayoutSpawner>();
                if (_alcoholSpawner != null && _alcoholSpawner.layout != null)
                    shelves = Math.Max(1, _alcoholSpawner.layout.CountFor(StoreSectionType.Alcohol));

                int perShelf = AlcoholStorageProfile == null
                    ? 8
                    : AlcoholStorageProfile.Capacity(GetLevel(AlcoholStorageKey));
                return shelves * perShelf;
            }
        }

        public int TotalShelfCapacity(StoreSectionType section)
        {
            if (section == StoreSectionType.Alcohol) return AlcoholShelfCapacity;

            int total = 0;
            foreach (KeyValuePair<string, UpgradeableFixture> pair in _fixtures)
            {
                UpgradeableFixture f = pair.Value;
                if (f == null || f.Placed == null || f.Placed.Definition == null) continue;
                if (f.Placed.Definition.category == PlaceableCategory.Decor) continue;
                if (section == StoreSectionType.General) total += f.Capacity;
            }
            return total;
        }

        public void Restore(Dictionary<string, int> fixedLevels, List<FixtureSave> fixtures)
        {
            _fixedLevels.Clear();
            if (fixedLevels != null)
                foreach (KeyValuePair<string, int> pair in fixedLevels) _fixedLevels[pair.Key] = pair.Value;

            _pendingFixtures.Clear();
            if (fixtures != null)
            {
                for (int i = 0; i < fixtures.Count; i++)
                {
                    FixtureSave saved = fixtures[i];
                    if (saved == null || string.IsNullOrEmpty(saved.key)) continue;
                    UpgradeableFixture fixture;
                    if (_fixtures.TryGetValue(saved.key, out fixture)) fixture.Restore(saved.key, saved.level, saved.stock);
                    else _pendingFixtures[saved.key] = saved;
                }
            }
            RaiseChanged();
        }

        public Dictionary<string, int> SnapshotFixed()
        {
            return new Dictionary<string, int>(_fixedLevels);
        }

        void RaiseChanged()
        {
            if (Changed != null) Changed();
        }
    }

    [Serializable]
    public class FixtureSave
    {
        public string key;
        public int level;
        public int stock;

        public FixtureSave() { }

        public FixtureSave(string key, int level, int stock)
        {
            this.key = key;
            this.level = level;
            this.stock = stock;
        }
    }
}
