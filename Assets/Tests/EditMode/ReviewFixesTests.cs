using System.Collections.Generic;
using NUnit.Framework;
using Supermarket.Building;
using Supermarket.Config;
using Supermarket.Core;
using Supermarket.Customers;
using GameWallet = Supermarket.Economy.Economy;
using Supermarket.Employees;
using Supermarket.Progression;
using Supermarket.Progression.Tasks;
using Supermarket.Store;
using UnityEngine;

namespace Supermarket.Tests
{
    /// <summary>Regression tests for the project-review fixes:
    /// fail-closed spending, replace-semantics restore, linear checkout
    /// capacity, corrupt-save quarantine, and selection-independent removal.</summary>
    public class ReviewFixesTests
    {
        readonly List<Object> _cleanup = new List<Object>();
        readonly List<GameObject> _hosts = new List<GameObject>();

        GameObject Host(string name)
        {
            GameObject go = new GameObject(name);
            _hosts.Add(go);
            return go;
        }

        T Track<T>(T obj) where T : Object
        {
            _cleanup.Add(obj);
            return obj;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _hosts.Count - 1; i >= 0; i--)
                if (_hosts[i] != null) Object.DestroyImmediate(_hosts[i]);
            _hosts.Clear();
            for (int i = 0; i < _cleanup.Count; i++)
                if (_cleanup[i] != null) Object.DestroyImmediate(_cleanup[i]);
            _cleanup.Clear();
        }

        [Test]
        public void CheckoutCapacity_ScalesWithStaffNotQuadraticallyWithLanes()
        {
            GameConfig config = Track(ScriptableObject.CreateInstance<GameConfig>());
            config.checkoutCustomersPerEmployee = 10;

            GameObject host = Host("CapacityHost");
            SectionManager sections = host.AddComponent<SectionManager>();
            sections.Restore(null, 2, 1); // legacy mode: 2 lanes, no grid

            EmployeeManager employees = host.AddComponent<EmployeeManager>();
            employees.config = Track(ScriptableObject.CreateInstance<EmployeeConfig>());
            employees.sections = sections;
            employees.Restore(new Dictionary<EmployeeRole, int>
            {
                { EmployeeRole.Checkout, 2 },
                { EmployeeRole.Stocker, 1 }
            });

            SalesProcessor sales = host.AddComponent<SalesProcessor>();
            sales.config = config;
            sales.employees = employees;
            sales.sections = sections;

            // 2 staff x 10 customers x avg efficiency 1.0 = 20 (not 40).
            Assert.AreEqual(20, sales.CheckoutCapacity());
        }

        [Test]
        public void Spending_FailsClosedWithoutWallet()
        {
            GameObject host = Host("FailClosedHost");
            SectionManager sections = host.AddComponent<SectionManager>();
            sections.config = Track(ScriptableObject.CreateInstance<SectionConfig>());
            Assert.IsFalse(sections.TryUnlock(StoreSectionType.Butcher), "Unlock without a wallet must not be free.");
            Assert.IsFalse(sections.IsUnlocked(StoreSectionType.Butcher));

            UpgradeSystem upgrades = host.AddComponent<UpgradeSystem>();
            UpgradeProfile profile = Track(ScriptableObject.CreateInstance<UpgradeProfile>());
            Assert.IsFalse(upgrades.TryUpgradeFixed(UpgradeSystem.ButcherKey, profile, "Butcher"));
            Assert.AreEqual(1, upgrades.GetLevel(UpgradeSystem.ButcherKey));

            UpgradeableFixture fixture = host.AddComponent<UpgradeableFixture>();
            fixture.Initialize(null, profile);
            Assert.IsFalse(fixture.TryUpgrade(null));
            Assert.AreEqual(1, fixture.level);
        }

        [Test]
        public void Restore_ReplacesStaleEmployeeAndSectionState()
        {
            GameObject host = Host("RestoreHost");
            EmployeeManager employees = host.AddComponent<EmployeeManager>();
            employees.config = Track(ScriptableObject.CreateInstance<EmployeeConfig>());
            employees.Restore(new Dictionary<EmployeeRole, int> { { EmployeeRole.Stocker, 3 } });
            Assert.AreEqual(3, employees.Count(EmployeeRole.Stocker));
            employees.Restore(new Dictionary<EmployeeRole, int>());
            Assert.AreEqual(0, employees.Count(EmployeeRole.Stocker), "Roles absent from the save must reset to zero.");

            SectionManager sections = host.AddComponent<SectionManager>();
            sections.config = Track(ScriptableObject.CreateInstance<SectionConfig>());
            GameWallet wallet = host.AddComponent<GameWallet>();
            wallet.Initialize(10000);
            sections.economy = wallet;
            Assert.IsTrue(sections.TryUnlock(StoreSectionType.Butcher));
            sections.Restore(new Dictionary<StoreSectionType, bool>(), 1, 1);
            Assert.IsFalse(sections.IsUnlocked(StoreSectionType.Butcher), "Unlocks absent from the save must reset to defaults.");
            Assert.IsTrue(sections.IsUnlocked(StoreSectionType.General));
        }

        [Test]
        public void CorruptSave_IsQuarantinedAndRejected()
        {
            const string corruptKey = GameSave.SaveKey + ".corrupt";
            bool hadSave = PlayerPrefs.HasKey(GameSave.SaveKey);
            bool hadCorrupt = PlayerPrefs.HasKey(corruptKey);
            string prevSave = hadSave ? PlayerPrefs.GetString(GameSave.SaveKey) : null;
            string prevCorrupt = hadCorrupt ? PlayerPrefs.GetString(corruptKey) : null;
            try
            {
                PlayerPrefs.SetString(GameSave.SaveKey, "{ this is not valid json");
                PlayerPrefs.Save();

                GameObject host = Host("CorruptSaveHost");
                GameManager manager = host.AddComponent<GameManager>();
                GameSave save = host.AddComponent<GameSave>();
                save.game = manager;

                Assert.IsFalse(save.Load());
                Assert.IsTrue(PlayerPrefs.HasKey(corruptKey), "Corrupt payload must be quarantined, not silently dropped.");
                Assert.AreEqual("{ this is not valid json", PlayerPrefs.GetString(corruptKey));
            }
            finally
            {
                if (hadSave) PlayerPrefs.SetString(GameSave.SaveKey, prevSave); else PlayerPrefs.DeleteKey(GameSave.SaveKey);
                if (hadCorrupt) PlayerPrefs.SetString(corruptKey, prevCorrupt); else PlayerPrefs.DeleteKey(corruptKey);
                PlayerPrefs.Save();
            }
        }

        [Test]
        public void ApplySave_ToleratesNullEntriesAndMissingLicense()
        {
            GameObject host = Host("ApplySaveHost");
            GameManager manager = host.AddComponent<GameManager>();
            SectionManager sections = host.AddComponent<SectionManager>();
            manager.sections = sections;
            manager.economy = host.AddComponent<GameWallet>();

            GameSaveData data = new GameSaveData
            {
                version = 6,
                money = 500,
                day = 2,
                sections = new List<SectionSave> { null, new SectionSave(StoreSectionType.General, true) },
                employees = new List<EmployeeSave> { null },
                fixedLevels = new List<FixedLevelSave> { null },
                license = null
            };

            Assert.DoesNotThrow(() => manager.ApplySave(data));
            Assert.IsTrue(sections.IsUnlocked(StoreSectionType.General));
        }

        [Test]
        public void TaskReset_DoesNotRegrantRewards()
        {
            GameObject host = Host("TaskResetHost");
            SectionManager sections = host.AddComponent<SectionManager>();
            GameWallet wallet = host.AddComponent<GameWallet>();
            wallet.Initialize(10000);
            sections.economy = wallet;
            TaskManager tasks = host.AddComponent<TaskManager>();
            tasks.Bind(sections, wallet, null);
            tasks.LoadDefinitions("{\"tasks\":[{\"id\":\"buy_butcher\",\"type\":\"UnlockSection\",\"target\":\"Butcher\",\"title\":\"B\",\"description\":\"d\",\"reward\":150}]}");

            Assert.IsTrue(sections.TryUnlock(StoreSectionType.Butcher));
            tasks.EvaluateAll(false);
            Assert.IsTrue(tasks.IsComplete("buy_butcher"));

            int balanceAfterReward = wallet.Balance;
            tasks.ResetProgress();
            Assert.IsTrue(tasks.IsComplete("buy_butcher"), "Already-satisfied tasks stay complete after reset.");
            Assert.AreEqual(balanceAfterReward, wallet.Balance, "Reset must not pay the reward a second time.");
        }

        [Test]
        public void Remove_WithClearedSelection_StillRemovesAndRefunds()
        {
            GameObject gridHost = Host("RemoveGrid");
            BuildGrid grid = gridHost.AddComponent<BuildGrid>();
            grid.size = new Vector2Int(16, 16);

            GameObject prefab = Host("RemovePrefab");
            prefab.AddComponent<PlacedObject>();
            PlaceableDefinition definition = Track(ScriptableObject.CreateInstance<PlaceableDefinition>());
            definition.id = "review_remove_1x1";
            definition.displayName = "Test";
            definition.prefab = prefab;
            definition.footprint = Vector2Int.one;
            definition.cost = 100;

            PlaceableCatalog catalog = Track(ScriptableObject.CreateInstance<PlaceableCatalog>());
            catalog.definitions.Add(definition);
            catalog.RebuildLookup();

            GameObject walletHost = Host("RemoveWallet");
            SimpleWallet wallet = walletHost.AddComponent<SimpleWallet>();
            wallet.Initialize(1000);

            GameObject controllerHost = Host("RemoveController");
            BuildController controller = controllerHost.AddComponent<BuildController>();
            controller.grid = grid;
            controller.catalog = catalog;
            controller.economySource = wallet;
            controller.SelectDefinition(0);

            Assert.IsTrue(controller.TryPlaceSelected(new GridCoord(1, 1)));
            Assert.AreEqual(900, wallet.Balance);

            controller.ClearSelection();
            Assert.IsNull(controller.SelectedDefinition);

            Assert.IsTrue(controller.TryRemoveAt(new GridCoord(1, 1)));
            Assert.AreEqual(1000, wallet.Balance);
            Assert.IsNull(grid.GetOccupant(new GridCoord(1, 1)));
        }

        [Test]
        public void BuildGrid_PlacedListTracksPlaceRemoveAndClear()
        {
            GameObject gridHost = Host("PlacedListGrid");
            BuildGrid grid = gridHost.AddComponent<BuildGrid>();
            grid.size = new Vector2Int(16, 16);

            GameObject prefab = Host("PlacedListPrefab");
            prefab.AddComponent<PlacedObject>();
            PlaceableDefinition definition = Track(ScriptableObject.CreateInstance<PlaceableDefinition>());
            definition.id = "review_list_1x1";
            definition.displayName = "Test";
            definition.prefab = prefab;
            definition.footprint = Vector2Int.one;

            PlacedObject a = grid.Place(definition, new GridCoord(0, 0), 0);
            PlacedObject b = grid.Place(definition, new GridCoord(2, 0), 0);
            Assert.IsNotNull(a);
            Assert.IsNotNull(b);

            List<PlacedObject> placed = new List<PlacedObject>();
            grid.GetAllPlacedObjects(placed);
            Assert.AreEqual(2, placed.Count);

            Assert.IsTrue(grid.Remove(a));
            grid.GetAllPlacedObjects(placed);
            Assert.AreEqual(1, placed.Count);
            Assert.AreSame(b, placed[0]);

            grid.ClearAll();
            grid.GetAllPlacedObjects(placed);
            Assert.AreEqual(0, placed.Count);
        }

        [Test]
        public void SectionStaff_CannotBeHiredUntilSectionUnlocked()
        {
            GameObject host = Host("SectionHireHost");
            SectionManager sections = host.AddComponent<SectionManager>();
            sections.config = Track(ScriptableObject.CreateInstance<SectionConfig>());
            sections.Restore(null, 1, 1); // butcher/bakery/deli locked by default

            GameWallet wallet = host.AddComponent<GameWallet>();
            wallet.Initialize(100000);
            sections.economy = wallet;

            EmployeeManager employees = host.AddComponent<EmployeeManager>();
            employees.config = Track(ScriptableObject.CreateInstance<EmployeeConfig>());
            employees.sections = sections;
            employees.Restore(null);

            Assert.IsFalse(employees.TryHire(EmployeeRole.Butcher));
            Assert.IsFalse(employees.TryHire(EmployeeRole.Bakery));
            Assert.IsFalse(employees.TryHire(EmployeeRole.Deli));
            Assert.AreEqual(0, employees.Count(EmployeeRole.Butcher));
            Assert.IsFalse(employees.IsRoleUnlocked(EmployeeRole.Butcher));
            Assert.IsTrue(employees.IsRoleUnlocked(EmployeeRole.Stocker), "Non-section roles are never gated.");

            Assert.IsTrue(employees.TryHire(EmployeeRole.Stocker), "Ungated roles hire normally while sections are locked.");

            Assert.IsTrue(sections.TryUnlock(StoreSectionType.Butcher));
            Assert.IsTrue(employees.IsRoleUnlocked(EmployeeRole.Butcher));
            Assert.IsTrue(employees.TryHire(EmployeeRole.Butcher));
            Assert.AreEqual(1, employees.Count(EmployeeRole.Butcher));
            Assert.IsFalse(employees.TryHire(EmployeeRole.Bakery), "Bakery is still locked.");
        }

        [Test]
        public void Restore_DropsStaffForLockedSections()
        {
            GameObject host = Host("LockedStaffRestoreHost");
            SectionManager sections = host.AddComponent<SectionManager>();
            sections.config = Track(ScriptableObject.CreateInstance<SectionConfig>());
            sections.Restore(null, 1, 1);

            EmployeeManager employees = host.AddComponent<EmployeeManager>();
            employees.config = Track(ScriptableObject.CreateInstance<EmployeeConfig>());
            employees.sections = sections;

            employees.Restore(new Dictionary<EmployeeRole, int> { { EmployeeRole.Butcher, 2 } });
            Assert.AreEqual(0, employees.Count(EmployeeRole.Butcher), "Staff for a locked section must not survive a restore.");

            GameWallet wallet = host.AddComponent<GameWallet>();
            wallet.Initialize(100000);
            sections.economy = wallet;
            Assert.IsTrue(sections.TryUnlock(StoreSectionType.Butcher));

            employees.Restore(new Dictionary<EmployeeRole, int> { { EmployeeRole.Butcher, 2 } });
            Assert.AreEqual(2, employees.Count(EmployeeRole.Butcher), "Staff restore normally once the section is unlocked.");
        }
    }
}
