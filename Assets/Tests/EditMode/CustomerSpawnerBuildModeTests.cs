using System.Collections.Generic;
using NUnit.Framework;
using Supermarket.Building;
using Supermarket.Config;
using Supermarket.Core;
using Supermarket.Customers;
using GameWallet = Supermarket.Economy.Economy;
using Supermarket.Employees;
using Supermarket.Products;
using Supermarket.Store;
using UnityEngine;

namespace Supermarket.Tests
{
  public class CustomerSpawnerBuildModeTests
  {
    GameObject _clockObject;
    GameClock _clock;
    GameObject _economyObject;
    GameWallet _economy;
    GameObject _sectionsObject;
    SectionManager _sections;
    GameObject _employeesObject;
    EmployeeManager _employees;
    GameObject _inventoryObject;
    Inventory _inventory;
    GameObject _salesObject;
    SalesProcessor _sales;
    GameObject _spawnerObject;
    CustomerSpawner _spawner;
    GameObject _controllerObject;
    BuildController _controller;
    GameConfig _config;
    ProductCatalog _catalog;
    EmployeeConfig _employeeConfig;

    [SetUp]
    public void SetUp()
    {
      _config = ScriptableObject.CreateInstance<GameConfig>();
      _config.realMinutesPerDay = 1f;
      _config.businessHoursPerDay = 16f;
      _config.checkoutCustomersPerEmployee = 10;

      _catalog = ScriptableObject.CreateInstance<ProductCatalog>();
      _catalog.products = new List<ProductInfo>
      {
        new ProductInfo
        {
          id = "milk",
          displayName = "Milk",
          section = StoreSectionType.General,
          kind = ProductKind.Shelf,
          unitCost = 1f,
          salePrice = 5f,
          baseDailyDemand = 10f
        }
      };

      _employeeConfig = ScriptableObject.CreateInstance<EmployeeConfig>();
      _employeeConfig.checkoutWage = 0;
      _employeeConfig.unloaderMax = 10;
      _employeeConfig.stockerMax = 10;

      _clockObject = new GameObject("Clock");
      _clock = _clockObject.AddComponent<GameClock>();
      _clock.config = _config;

      _economyObject = new GameObject("Economy");
      _economy = _economyObject.AddComponent<GameWallet>();
      _economy.config = _config;
      _economy.Initialize(0);

      _sectionsObject = new GameObject("Sections");
      _sections = _sectionsObject.AddComponent<SectionManager>();
      _sections.ResetToDefaults();

      _employeesObject = new GameObject("Employees");
      _employees = _employeesObject.AddComponent<EmployeeManager>();
      _employees.config = _employeeConfig;
      _employees.BindSections(_sections);
      // General-section sales also require a stocker (EmployeeManager.CanSell).
      _employees.Restore(new Dictionary<EmployeeRole, int>
      {
        { EmployeeRole.Checkout, 1 },
        { EmployeeRole.Stocker, 1 }
      });

      _inventoryObject = new GameObject("Inventory");
      _inventory = _inventoryObject.AddComponent<Inventory>();
      _inventory.catalog = _catalog;
      _inventory.Restore(null, new List<StockEntry> { new StockEntry("milk", 20) }, null, null);

      _salesObject = new GameObject("Sales");
      _sales = _salesObject.AddComponent<SalesProcessor>();
      _sales.config = _config;
      _sales.catalog = _catalog;
      _sales.inventory = _inventory;
      _sales.economy = _economy;
      _sales.employees = _employees;
      _sales.sections = _sections;
      _sales.clock = _clock;

      _controllerObject = new GameObject("BuildController");
      _controller = _controllerObject.AddComponent<BuildController>();
      _controller.startInBuildMode = false;

      _spawnerObject = new GameObject("Spawner");
      _spawner = _spawnerObject.AddComponent<CustomerSpawner>();
      _spawner.clock = _clock;
      _spawner.buildController = _controller;
      _spawner.sales = _sales;
      _spawner.spawnIntervalSeconds = 0.1f;
      _spawner.maxActiveCustomers = 5;
      _spawner.Initialize();
    }

    [TearDown]
    public void TearDown()
    {
      if (_spawnerObject != null) Object.DestroyImmediate(_spawnerObject);
      if (_controllerObject != null) Object.DestroyImmediate(_controllerObject);
      if (_salesObject != null) Object.DestroyImmediate(_salesObject);
      if (_inventoryObject != null) Object.DestroyImmediate(_inventoryObject);
      if (_employeesObject != null) Object.DestroyImmediate(_employeesObject);
      if (_sectionsObject != null) Object.DestroyImmediate(_sectionsObject);
      if (_economyObject != null) Object.DestroyImmediate(_economyObject);
      if (_clockObject != null) Object.DestroyImmediate(_clockObject);
      if (_employeeConfig != null) Object.DestroyImmediate(_employeeConfig);
      if (_catalog != null) Object.DestroyImmediate(_catalog);
      if (_config != null) Object.DestroyImmediate(_config);
    }

    [Test]
    public void BuildMode_BlocksSales_AndSalesResumeAfterExiting()
    {
      _sales.BeginDay(1);
      int planned = _sales.PendingSales.Count;
      Assert.Greater(planned, 0, "Test setup should create pending sales.");

      _controller.SetBuildMode(true);
      float balanceBefore = _economy.Balance;

      _spawner.Tick(1f);

      Assert.AreEqual(balanceBefore, _economy.Balance);
      Assert.AreEqual(planned, _sales.PendingSales.Count);
      Assert.AreEqual(0, _spawner.ActiveCount, "No simulated customers should spawn while build mode is active.");

      _controller.SetBuildMode(false);
      _spawner.Tick(1f);

      Assert.Greater(_economy.Balance, balanceBefore, "Sales should resume after exiting build mode.");
      Assert.Less(_sales.PendingSales.Count, planned);
    }

    [Test]
    public void ClearingBuildModeAfterDayEnd_AllowsNextDaySales()
    {
      _sales.BeginDay(1);
      _controller.SetBuildMode(true);

      // Simulate day ending while in build mode (mirrors clock day-end behavior).
      _clock.Restore(1, _config.DayLengthSeconds, true);
      _spawner.ClearAll();
      _sales.FinishDay();

      // Simulate day report flow fix: clear build mode before continuing.
      _controller.SetBuildMode(false);
      _clock.BeginNextDay();
      _sales.BeginDay(_clock.Day);

      int planned = _sales.PendingSales.Count;
      Assert.Greater(planned, 0, "Next day should have pending sales.");
      float balanceBefore = _economy.Balance;

      _spawner.Tick(1f);

      Assert.Greater(_economy.Balance, balanceBefore, "Next day sales should not be stuck after build mode is cleared.");
    }
  }
}
