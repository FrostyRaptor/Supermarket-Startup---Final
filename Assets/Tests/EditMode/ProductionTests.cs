using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Supermarket.Config;
using Supermarket.Employees;
using Supermarket.Products;
using Supermarket.Store;

namespace Supermarket.Tests
{
    public class ProductionTests
    {
        GameObject _host;
        readonly List<Object> _cleanup = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            _host = new GameObject("Test Host");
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

        class Fixture
        {
            public ProductCatalog Catalog;
            public SectionManager Sections;
            public EmployeeManager Employees;
            public UpgradeSystem Upgrades;
            public Inventory Inventory;
        }

        static ProductInfo Product(string id, StoreSectionType section, ProductKind kind, float demand,
            string input = null, int inputUnits = 1)
        {
            return new ProductInfo
            {
                id = id,
                displayName = id,
                section = section,
                kind = kind,
                baseDailyDemand = demand,
                inputProductId = input,
                inputUnits = inputUnits,
                salePrice = kind == ProductKind.Finished ? 10f : 0f
            };
        }

        UpgradeProfile Curve(int[] capacity)
        {
            UpgradeProfile profile = ScriptableObject.CreateInstance<UpgradeProfile>();
            profile.capacityByLevel = capacity;
            profile.yieldByLevel = new[] { 1, 2, 3, 4, 5 };
            profile.efficiencyByLevel = new[] { 1f, 1.3f, 1.7f, 2.2f, 3f };
            _cleanup.Add(profile);
            return profile;
        }

        Fixture Build(params ProductInfo[] products)
        {
            Fixture fixture = new Fixture();

            fixture.Catalog = ScriptableObject.CreateInstance<ProductCatalog>();
            fixture.Catalog.products = new List<ProductInfo>(products);
            _cleanup.Add(fixture.Catalog);

            fixture.Sections = _host.AddComponent<SectionManager>();
            fixture.Sections.Restore(new Dictionary<StoreSectionType, bool>
            {
                { StoreSectionType.General, true },
                { StoreSectionType.Storage, true },
                { StoreSectionType.Checkout, true },
                { StoreSectionType.Butcher, true },
                { StoreSectionType.Bakery, true },
                { StoreSectionType.Deli, true },
                { StoreSectionType.Alcohol, false }
            }, 1, 1);

            EmployeeConfig wages = ScriptableObject.CreateInstance<EmployeeConfig>();
            _cleanup.Add(wages);
            fixture.Employees = _host.AddComponent<EmployeeManager>();
            fixture.Employees.config = wages;
            fixture.Employees.sections = fixture.Sections;
            fixture.Employees.Restore(null);

            fixture.Upgrades = _host.AddComponent<UpgradeSystem>();
            int[] storage = { 20, 30, 45, 65, 90 };
            fixture.Upgrades.ButcherProfile = Curve(storage);
            fixture.Upgrades.BakeryProfile = Curve(storage);
            fixture.Upgrades.DeliProfile = Curve(storage);
            fixture.Upgrades.ButcherStorageProfile = Curve(storage);
            fixture.Upgrades.BakeryStorageProfile = Curve(storage);
            fixture.Upgrades.DeliStorageProfile = Curve(storage);

            fixture.Inventory = _host.AddComponent<Inventory>();
            fixture.Inventory.catalog = fixture.Catalog;
            fixture.Inventory.sections = fixture.Sections;
            fixture.Inventory.employees = fixture.Employees;
            fixture.Inventory.upgrades = fixture.Upgrades;
            fixture.Inventory.Restore(null, null, null, null);
            return fixture;
        }

        [Test]
        public void Catalog_IdentifiesIngredientsFromFinishedRecipes()
        {
            Fixture f = Build(
                Product("raw_meat", StoreSectionType.Butcher, ProductKind.Shelf, 0f),
                Product("steak", StoreSectionType.Butcher, ProductKind.Finished, 12f, "raw_meat", 2),
                Product("milk", StoreSectionType.General, ProductKind.Shelf, 16f));

            Assert.IsTrue(f.Catalog.IsIngredient("raw_meat"));
            Assert.IsFalse(f.Catalog.IsIngredient("steak"));
            Assert.IsFalse(f.Catalog.IsIngredient("milk"));
            Assert.IsFalse(f.Catalog.IsIngredient(null));
        }

        [Test]
        public void Stocking_LeavesIngredientsInStorage()
        {
            Fixture f = Build(
                Product("milk", StoreSectionType.General, ProductKind.Shelf, 16f),
                Product("raw_meat", StoreSectionType.Butcher, ProductKind.Shelf, 0f),
                Product("steak", StoreSectionType.Butcher, ProductKind.Finished, 12f, "raw_meat", 2));

            f.Inventory.AddStorage("milk", 10);
            f.Inventory.AddStorage("raw_meat", 10);
            Assert.IsTrue(f.Employees.TryHire(EmployeeRole.Stocker));

            f.Inventory.ProcessStocking();

            Assert.AreEqual(10, f.Inventory.ShelfCount("milk"), "Retail goods still stock onto shelves.");
            Assert.AreEqual(0, f.Inventory.ShelfCount("raw_meat"), "Ingredients must never reach retail shelves.");
            Assert.AreEqual(10, f.Inventory.StorageCount("raw_meat"), "Ingredients stay in the storage section.");
        }

        [Test]
        public void Production_ConsumesStorageAndAddsFinished()
        {
            Fixture f = Build(
                Product("raw_meat", StoreSectionType.Butcher, ProductKind.Shelf, 0f),
                Product("steak", StoreSectionType.Butcher, ProductKind.Finished, 12f, "raw_meat", 2));

            f.Inventory.AddStorage("raw_meat", 10);
            Assert.IsTrue(f.Employees.TryHire(EmployeeRole.Butcher));

            f.Inventory.ProcessProduction();

            Assert.AreEqual(1, f.Inventory.FinishedCount("steak"), "Level 1 with one butcher makes one unit.");
            Assert.AreEqual(8, f.Inventory.StorageCount("raw_meat"), "Production consumes inputUnits per unit.");
            Assert.AreEqual(0, f.Inventory.ShelfCount("raw_meat"), "Ingredients are not shelved.");
        }

        [Test]
        public void Production_StopsWhenSectionStorageIsFull()
        {
            Fixture f = Build(
                Product("raw_meat", StoreSectionType.Butcher, ProductKind.Shelf, 0f),
                Product("steak", StoreSectionType.Butcher, ProductKind.Finished, 12f, "raw_meat", 2));

            f.Inventory.AddFinished("steak", 25);
            Assert.AreEqual(20, f.Inventory.FinishedCount("steak"), "AddFinished clamps to the section capacity.");

            f.Inventory.AddStorage("raw_meat", 10);
            Assert.IsTrue(f.Employees.TryHire(EmployeeRole.Butcher));

            f.Inventory.ProcessProduction();

            Assert.AreEqual(20, f.Inventory.FinishedCount("steak"));
            Assert.AreEqual(10, f.Inventory.StorageCount("raw_meat"), "Full storage must not consume raw stock.");
        }

        [Test]
        public void Production_ClampsToRemainingRoom()
        {
            Fixture f = Build(
                Product("raw_meat", StoreSectionType.Butcher, ProductKind.Shelf, 0f),
                Product("steak", StoreSectionType.Butcher, ProductKind.Finished, 12f, "raw_meat", 2));

            f.Inventory.AddFinished("steak", 19);
            f.Inventory.AddStorage("raw_meat", 10);
            Assert.IsTrue(f.Employees.TryHire(EmployeeRole.Butcher));

            f.Inventory.ProcessProduction();
            Assert.AreEqual(20, f.Inventory.FinishedCount("steak"));
            Assert.AreEqual(8, f.Inventory.StorageCount("raw_meat"), "Only one unit fits in the remaining room.");

            f.Inventory.ProcessProduction();
            Assert.AreEqual(20, f.Inventory.FinishedCount("steak"));
            Assert.AreEqual(8, f.Inventory.StorageCount("raw_meat"), "No production once the section is full.");
        }

        [Test]
        public void FinishedCapacity_TracksStorageUpgradeLevel()
        {
            Fixture f = Build(
                Product("raw_meat", StoreSectionType.Butcher, ProductKind.Shelf, 0f),
                Product("steak", StoreSectionType.Butcher, ProductKind.Finished, 12f, "raw_meat", 2));

            Assert.AreEqual(20, f.Inventory.FinishedCapacity(StoreSectionType.Butcher));

            f.Upgrades.Restore(new Dictionary<string, int>
            {
                { UpgradeSystem.ButcherStorageKey, 3 }
            }, null);

            Assert.AreEqual(45, f.Inventory.FinishedCapacity(StoreSectionType.Butcher));
        }

        [Test]
        public void Production_SharesRoomAcrossRecipes()
        {
            Fixture f = Build(
                Product("flour", StoreSectionType.Bakery, ProductKind.Shelf, 0f),
                Product("bread", StoreSectionType.Bakery, ProductKind.Finished, 18f, "flour", 1),
                Product("cake", StoreSectionType.Bakery, ProductKind.Finished, 8f, "flour", 3));

            f.Inventory.AddFinished("bread", 9);
            f.Inventory.AddFinished("cake", 9);
            f.Inventory.AddStorage("flour", 10);
            Assert.IsTrue(f.Employees.TryHire(EmployeeRole.Bakery));
            Assert.IsTrue(f.Employees.TryHire(EmployeeRole.Bakery));

            f.Inventory.ProcessProduction();

            Assert.AreEqual(10, f.Inventory.FinishedCount("bread"), "Round-robin gives each recipe a turn.");
            Assert.AreEqual(10, f.Inventory.FinishedCount("cake"), "Round-robin gives each recipe a turn.");
            Assert.AreEqual(6, f.Inventory.StorageCount("flour"), "1 bread + 3 cake consume four flour.");
        }

        [Test]
        public void SuggestQuantity_DerivesIngredientDemandFromFinishedGoods()
        {
            Fixture f = Build(
                Product("raw_meat", StoreSectionType.Butcher, ProductKind.Shelf, 0f),
                Product("steak", StoreSectionType.Butcher, ProductKind.Finished, 12f, "raw_meat", 2));

            TextAsset json = new TextAsset(
                "{\"products\":[{\"id\":\"raw_meat\",\"name\":\"Raw Meat\",\"section\":\"Butcher\"," +
                "\"orderPrice\":20.0,\"sellPrice\":0.0,\"baseDailyDemand\":0.0}]}");
            _cleanup.Add(json);

            GameConfig config = ScriptableObject.CreateInstance<GameConfig>();
            _cleanup.Add(config);

            OrderManager orders = _host.AddComponent<OrderManager>();
            orders.catalog = f.Catalog;
            orders.inventory = f.Inventory;
            orders.config = config;
            orders.orderProductsJson = json;
            orders.ReloadOrderProducts();

            // 12 steak/day x 2 raw meat, x1.12 suggestion factor = 27.
            Assert.AreEqual(27, orders.SuggestQuantity("raw_meat"));

            f.Inventory.AddStorage("raw_meat", 10);
            Assert.AreEqual(17, orders.SuggestQuantity("raw_meat"), "On-hand ingredients reduce the suggestion.");

            f.Inventory.AddFinished("steak", 12);
            Assert.AreEqual(0, orders.SuggestQuantity("raw_meat"), "Finished stock removes the shortfall.");
        }
    }
}
