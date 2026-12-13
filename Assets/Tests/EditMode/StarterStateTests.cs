using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Supermarket.Config;
using Supermarket.Core;
using Supermarket.Customers;
using GameWallet = Supermarket.Economy.Economy;
using Supermarket.Employees;
using Supermarket.Products;
using Supermarket.Store;

namespace Supermarket.Tests
{
    public class StarterStateTests
    {
        GameObject _host;
        readonly List<Object> _cleanup = new List<Object>();

        class Fixture
        {
            public GameManager Manager;
            public GameClock Clock;
            public EmployeeManager Employees;
            public Inventory Inventory;
            public SalesProcessor Sales;
            public GameWallet Economy;
        }

        [SetUp]
        public void SetUp()
        {
            _host = new GameObject("Starter State Host");
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _cleanup.Count; i++)
            {
                if (_cleanup[i] != null) Object.DestroyImmediate(_cleanup[i]);
            }
            _cleanup.Clear();
            Object.DestroyImmediate(_host);
        }

        static GameConfig Config()
        {
            GameConfig config = ScriptableObject.CreateInstance<GameConfig>();
            config.checkoutCustomersPerEmployee = 14;
            return config;
        }

        ProductCatalog Catalog()
        {
            ProductCatalog catalog = ScriptableObject.CreateInstance<ProductCatalog>();
            catalog.products.Add(new ProductInfo
            {
                id = "milk", displayName = "Milk", section = StoreSectionType.General,
                kind = ProductKind.Shelf, salePrice = 22f, baseDailyDemand = 16f
            });
            catalog.products.Add(new ProductInfo
            {
                id = "soda", displayName = "Soda", section = StoreSectionType.General,
                kind = ProductKind.Shelf, salePrice = 16f, baseDailyDemand = 14f
            });
            catalog.products.Add(new ProductInfo
            {
                id = "cereal", displayName = "Cereal", section = StoreSectionType.General,
                kind = ProductKind.Shelf, salePrice = 26f, baseDailyDemand = 10f
            });
            _cleanup.Add(catalog);
            return catalog;
        }

        Fixture CreateFixture()
        {
            GameConfig config = Config();
            _cleanup.Add(config);
            ProductCatalog catalog = Catalog();

            SectionManager sections = _host.AddComponent<SectionManager>();
            sections.Restore(null, 1, 1);

            EmployeeConfig employeeConfig = ScriptableObject.CreateInstance<EmployeeConfig>();
            _cleanup.Add(employeeConfig);
            EmployeeManager employees = _host.AddComponent<EmployeeManager>();
            employees.config = employeeConfig;
            employees.sections = sections;

            Inventory inventory = _host.AddComponent<Inventory>();
            inventory.catalog = catalog;
            inventory.sections = sections;
            inventory.employees = employees;

            GameWallet economy = _host.AddComponent<GameWallet>();
            economy.Restore(1000, 0f, 0f, 0f, 0f, 0f, 0f);

            GameClock clock = _host.AddComponent<GameClock>();
            clock.config = config;
            clock.Restore(1, 0f);

            SalesProcessor sales = _host.AddComponent<SalesProcessor>();
            sales.config = config;
            sales.clock = clock;
            sales.catalog = catalog;
            sales.inventory = inventory;
            sales.economy = economy;
            sales.employees = employees;
            sales.sections = sections;

            GameManager manager = _host.AddComponent<GameManager>();
            manager.config = config;
            manager.clock = clock;
            manager.economy = economy;
            manager.sections = sections;
            manager.employees = employees;
            manager.inventory = inventory;
            manager.sales = sales;
            manager.save = null;

            return new Fixture
            {
                Manager = manager,
                Clock = clock,
                Employees = employees,
                Inventory = inventory,
                Sales = sales,
                Economy = economy
            };
        }

        [Test]
        public void NewGameStarterState_SeedsEmployeesAndBasicShelfStock()
        {
            Fixture fixture = CreateFixture();

            fixture.Manager.InitializeGameState(false);

            Assert.AreEqual(1, fixture.Employees.Count(EmployeeRole.Checkout), "New game needs a cashier.");
            Assert.AreEqual(1, fixture.Employees.Count(EmployeeRole.Stocker), "New game needs a stocker.");
            Assert.AreEqual(1, fixture.Employees.Count(EmployeeRole.Unloader), "New game needs an unloader.");
            Assert.AreEqual(0, fixture.Employees.Count(EmployeeRole.Butcher));
            Assert.AreEqual(0, fixture.Employees.Count(EmployeeRole.Bakery));
            Assert.AreEqual(0, fixture.Employees.Count(EmployeeRole.Deli));
            Assert.AreEqual(255, fixture.Employees.DailyWages);

            Assert.AreEqual(GameManager.StarterShelfUnits, fixture.Inventory.ShelfCount("milk"));
            Assert.AreEqual(GameManager.StarterShelfUnits, fixture.Inventory.ShelfCount("soda"));
            Assert.AreEqual(GameManager.StarterShelfUnits, fixture.Inventory.ShelfCount("cereal"));
            Assert.AreEqual(0, fixture.Inventory.StorageUsed, "Starter stock is on shelves, not in storage.");
            Assert.AreEqual(0, fixture.Inventory.deliveries.Count, "New game should not have trucks waiting.");
        }

        [Test]
        public void SeededStarterState_ProducesSalesAtCustomerCheckouts()
        {
            Fixture fixture = CreateFixture();

            fixture.Manager.InitializeGameState(false);
            fixture.Sales.BeginDay(1);

            Assert.IsTrue(fixture.Sales.TrySellNextCustomer());
            Assert.AreEqual(1, fixture.Sales.LastUnitsSold, "Each checkout should sell exactly one unit.");
            Assert.Greater(fixture.Economy.LastDayIncome, 0f, "A checkout should record revenue immediately.");
        }

        [Test]
        public void CheckoutSale_CreditsWalletImmediatelyAndUpdatesNetCounter()
        {
            Fixture fixture = CreateFixture();

            fixture.Manager.InitializeGameState(false);
            fixture.Clock.Restore(1, 300f);
            fixture.Sales.BeginDay(1);

            int balanceBefore = fixture.Economy.Balance;
            float incomeBefore = fixture.Economy.LastDayIncome;
            float rateBefore = fixture.Economy.NetPerHour;

            Assert.IsTrue(fixture.Sales.TrySellNextCustomer());

            Assert.Greater(fixture.Economy.Balance, balanceBefore, "The wallet must move at checkout, not at closing.");
            Assert.Greater(fixture.Economy.LastDayIncome, incomeBefore);
            Assert.Greater(Mathf.Abs(fixture.Economy.NetPerHour - rateBefore), 0.01f);
            Assert.AreEqual(
                (fixture.Economy.ProjectedDailySales - fixture.Economy.DailyWageCommitment) / 16f,
                fixture.Economy.NetPerHour, 0.01f);
        }

        [Test]
        public void CheckoutSales_StopAtPlannedCapacityAndDoNotRepeatAtClosing()
        {
            Fixture fixture = CreateFixture();

            fixture.Manager.InitializeGameState(false);
            fixture.Sales.BeginDay(1);
            int planned = fixture.Sales.PendingSales.Count;
            Assert.Greater(planned, 0);

            int sold = 0;
            while (fixture.Sales.TrySellNextCustomer()) sold++;

            Assert.AreEqual(planned, sold, "Only one sale per planned customer should be possible.");
            Assert.AreEqual(planned, fixture.Sales.LastUnitsSold);

            int balance = fixture.Economy.Balance;
            float income = fixture.Economy.LastDayIncome;
            fixture.Sales.FinishDay();

            Assert.IsFalse(fixture.Sales.PlanInitialized);
            Assert.AreEqual(balance, fixture.Economy.Balance);
            Assert.AreEqual(income, fixture.Economy.LastDayIncome, 0.01f);
            Assert.IsFalse(fixture.Sales.TrySellNextCustomer());
        }

        [Test]
        public void SalesProcessor_PublishesPlannedDailySalesToEconomy()
        {
            Fixture fixture = CreateFixture();

            fixture.Manager.InitializeGameState(false);
            fixture.Sales.BeginDay(1);

            Assert.Greater(fixture.Sales.PlannedDailySales, 0f);
            Assert.AreEqual(fixture.Sales.PlannedDailySales, fixture.Economy.PlannedDailySales, 0.01f);
        }

        [Test]
        public void Projection_RampsFromPlanAndNeverExceedsPlan()
        {
            Fixture fixture = CreateFixture();

            fixture.Manager.InitializeGameState(false);
            fixture.Sales.BeginDay(1);

            float planned = fixture.Sales.PlannedDailySales;
            Assert.Greater(planned, 0f);

            Assert.IsTrue(fixture.Sales.TrySellNextCustomer());
            float income = fixture.Economy.LastDayIncome;
            Assert.AreEqual(planned, fixture.Sales.ProjectedDailySales(), 0.01f,
                "At opening the counter should still use the full-day plan.");

            fixture.Clock.Restore(1, fixture.Clock.config.DayLengthSeconds * 0.2f);
            float ramped = fixture.Sales.ProjectedDailySales();
            float sampled = income / 0.2f;
            Assert.Less(ramped, planned, "Mid-day projection should react to observed sales.");
            Assert.Greater(ramped, sampled, "The ramp should avoid a sudden early-day collapse.");

            fixture.Clock.Restore(1, fixture.Clock.config.DayLengthSeconds);
            Assert.AreEqual(income, fixture.Sales.ProjectedDailySales(), 0.01f,
                "At closing the projection should match the day's actual sales.");
        }

        [Test]
        public void MidDaySaveLoad_PreservesSalesPendingCheckoutsAndProjection()
        {
            Fixture fixture = CreateFixture();

            fixture.Manager.InitializeGameState(false);
            fixture.Sales.BeginDay(1);
            Assert.IsTrue(fixture.Sales.TrySellNextCustomer());
            Assert.IsTrue(fixture.Sales.TrySellNextCustomer());

            float planned = fixture.Sales.PlannedDailySales;
            float projected = fixture.Economy.ProjectedDailySales;
            float rate = fixture.Economy.NetPerHour;

            GameSaveData data = fixture.Manager.CollectSave();
            GameSaveData restored = JsonUtility.FromJson<GameSaveData>(JsonUtility.ToJson(data));

            int balance = restored.money;
            float income = restored.lastIncome;
            int pending = restored.pendingSales.Count;

            Assert.Greater(data.plannedDailySales, 0f,
                "A mid-day save must store the full sales plan.");
            Assert.AreEqual(planned, data.plannedDailySales, 0.01f);

            fixture.Manager.ApplySave(restored);

            Assert.AreEqual(balance, fixture.Economy.Balance);
            Assert.AreEqual(income, fixture.Economy.LastDayIncome, 0.01f);
            Assert.AreEqual(pending, fixture.Sales.PendingSales.Count);
            Assert.AreEqual(2, fixture.Sales.LastUnitsSold);
            Assert.IsTrue(fixture.Sales.PlanInitialized);
            Assert.AreEqual(planned, fixture.Economy.PlannedDailySales, 0.01f);
            Assert.AreEqual(projected, fixture.Economy.ProjectedDailySales, 0.01f);
            Assert.AreEqual(rate, fixture.Economy.NetPerHour, 0.01f);
            Assert.IsTrue(fixture.Sales.TrySellNextCustomer());
            Assert.Greater(fixture.Economy.LastDayIncome, income);
        }

        [Test]
        public void CustomerCheckout_TriggersExactlyOneBackendSale()
        {
            Fixture fixture = CreateFixture();

            GameObject spawnerHost = new GameObject("TestSpawner");
            _cleanup.Add(spawnerHost);

            CustomerSpawner spawner = spawnerHost.AddComponent<CustomerSpawner>();
            spawner.clock = fixture.Clock;
            spawner.sales = fixture.Sales;
            spawner.maxActiveCustomers = 1;
            spawner.spawnIntervalSeconds = 0.1f;
            spawner.Initialize();

            fixture.Manager.InitializeGameState(false);
            fixture.Sales.BeginDay(1);

            spawner.Tick(0.2f);
            Assert.AreEqual(1, fixture.Sales.LastUnitsSold);
            Assert.Greater(fixture.Economy.LastDayIncome, 0f);

            spawner.Tick(0.2f);
            Assert.AreEqual(1, fixture.Sales.LastUnitsSold, "One simulated checkout must not sell twice.");
        }

        [Test]
        public void ExistingSave_DoesNotReceiveStarterSeed()
        {
            Fixture fixture = CreateFixture();
            bool hadSave = PlayerPrefs.HasKey(GameSave.SaveKey);
            string previous = hadSave ? PlayerPrefs.GetString(GameSave.SaveKey) : null;

            try
            {
                GameSaveData data = new GameSaveData
                {
                    version = 4,
                    money = 250,
                    day = 2,
                    elapsedSeconds = 0f,
                    checkoutLanes = 1,
                    loadingZones = 1
                };
                PlayerPrefs.SetString(GameSave.SaveKey, JsonUtility.ToJson(data));
                PlayerPrefs.Save();

                GameSave save = _host.AddComponent<GameSave>();
                save.game = fixture.Manager;
                fixture.Manager.save = save;

                fixture.Manager.InitializeGameState(false);

                Assert.AreEqual(0, fixture.Employees.Count(EmployeeRole.Checkout));
                Assert.AreEqual(0, fixture.Employees.Count(EmployeeRole.Stocker));
                Assert.AreEqual(0, fixture.Employees.Count(EmployeeRole.Unloader));
                Assert.AreEqual(0, fixture.Inventory.ShelfCount("milk"));
                Assert.AreEqual(0, fixture.Inventory.ShelfCount("soda"));
                Assert.AreEqual(0, fixture.Inventory.ShelfCount("cereal"));
            }
            finally
            {
                if (hadSave) PlayerPrefs.SetString(GameSave.SaveKey, previous);
                else PlayerPrefs.DeleteKey(GameSave.SaveKey);
                PlayerPrefs.Save();
            }
        }
    }
}
