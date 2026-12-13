using System.IO;
using NUnit.Framework;
using Supermarket.Building;
using Supermarket.Config;
using Supermarket.Store;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Supermarket.Tests
{
    /// <summary>
    /// Authored section layouts are read-only: no player placement, no selling
    /// or refunding. General floor and checkout remain editable.
    /// </summary>
    public class FixedSectionBackendTests
    {
        GameObject _gridObject;
        BuildGrid _grid;
        GameObject _walletObject;
        SimpleWallet _wallet;
        GameObject _controllerObject;
        BuildController _controller;
        PlaceableCatalog _catalog;
        PlaceableDefinition _definition;
        GameObject _prefab;
        readonly System.Collections.Generic.List<Object> _cleanup = new System.Collections.Generic.List<Object>();

        [SetUp]
        public void SetUp()
        {
            _gridObject = new GameObject("FixedSectionTestGrid");
            _grid = _gridObject.AddComponent<BuildGrid>();
            _grid.size = new Vector2Int(96, 256);
            _grid.cellSize = 1f;
            _grid.origin = new Vector3(-8f, 0.75f, -8f);
            StoreBuildZones.ApplyTo(_grid);

            _prefab = new GameObject("FixedTestPrefab");
            _prefab.AddComponent<PlacedObject>();
            _cleanup.Add(_prefab);

            _definition = ScriptableObject.CreateInstance<PlaceableDefinition>();
            _definition.id = "fixed_test_1x1";
            _definition.displayName = "Test Shelf";
            _definition.prefab = _prefab;
            _definition.footprint = Vector2Int.one;
            _definition.cost = 100;
            _cleanup.Add(_definition);

            _catalog = ScriptableObject.CreateInstance<PlaceableCatalog>();
            _catalog.definitions.Add(_definition);
            _catalog.RebuildLookup();
            _cleanup.Add(_catalog);

            _walletObject = new GameObject("FixedTestWallet");
            _wallet = _walletObject.AddComponent<SimpleWallet>();
            _wallet.Initialize(1000);

            _controllerObject = new GameObject("FixedTestController");
            _controller = _controllerObject.AddComponent<BuildController>();
            _controller.grid = _grid;
            _controller.catalog = _catalog;
            _controller.economySource = _wallet;
            _controller.SelectDefinition(0);
        }

        [TearDown]
        public void TearDown()
        {
            if (_controllerObject != null) Object.DestroyImmediate(_controllerObject);
            if (_grid != null) _grid.ClearAll();
            if (_gridObject != null) Object.DestroyImmediate(_gridObject);
            if (_walletObject != null) Object.DestroyImmediate(_walletObject);

            for (int i = 0; i < _cleanup.Count; i++)
            {
                if (_cleanup[i] != null) Object.DestroyImmediate(_cleanup[i]);
            }
            _cleanup.Clear();
        }

        static GridCoord CellAt(float worldX, float worldZ)
        {
            return new GridCoord(Mathf.FloorToInt(worldX + 8f), Mathf.FloorToInt(worldZ + 8f));
        }

        [Test]
        public void FixedSections_AreBakeryButcherDeliStorageAndAlcoholOnly()
        {
            IFixedSectionGuard guard = _controller.FixedSections;

            Assert.IsTrue(guard.IsFixedSection(StoreSectionType.Storage));
            Assert.IsTrue(guard.IsFixedSection(StoreSectionType.Butcher));
            Assert.IsTrue(guard.IsFixedSection(StoreSectionType.Bakery));
            Assert.IsTrue(guard.IsFixedSection(StoreSectionType.Deli));
            Assert.IsTrue(guard.IsFixedSection(StoreSectionType.Alcohol));
            Assert.IsFalse(guard.IsFixedSection(StoreSectionType.General));
            Assert.IsFalse(guard.IsFixedSection(StoreSectionType.Checkout));
        }

        [Test]
        public void Placement_InEveryFixedSection_IsRejected()
        {
            Assert.IsFalse(_controller.TryPlaceSelected(CellAt(-4f, -4f)), "bakery");
            Assert.IsFalse(_controller.TryPlaceSelected(CellAt(60f, 0f)), "butcher");
            Assert.IsFalse(_controller.TryPlaceSelected(CellAt(30f, 55f)), "deli");
            Assert.IsFalse(_controller.TryPlaceSelected(CellAt(70f, 100f)), "storage");
            Assert.IsFalse(_controller.TryPlaceSelected(CellAt(0f, 200f)), "alcohol");

            Assert.AreEqual(1000, _wallet.Balance);
        }

        [Test]
        public void Selling_InFixedSection_IsRejected()
        {
            GridCoord bakery = CellAt(-4f, -4f);
            Assert.IsTrue(_grid.IsExcluded(bakery));
            Assert.IsFalse(_controller.FixedSections.CanSellAt(bakery, _grid));

            Assert.IsFalse(_controller.TryRemoveAt(bakery));
            Assert.AreEqual(1000, _wallet.Balance);
        }

        [Test]
        public void FixedEquipmentMarker_BlocksSellingEvenInsideBuildableGrid()
        {
            GameObject equipment = new GameObject("FixedEquipment");
            equipment.transform.position = new Vector3(20f, 0.75f, 100f);
            PlacedObject placed = equipment.AddComponent<PlacedObject>();
            FixedSectionEquipment.Mark(equipment, StoreSectionType.Bakery, "bakery_equipment_01", "bakery_equipment");
            _cleanup.Add(equipment);

            Assert.IsFalse(_controller.FixedSections.CanSell(placed, _grid));
        }

        [Test]
        public void GeneralFloor_StillAllowsPlacementAndRefund()
        {
            GridCoord general = CellAt(20f, 100f);

            Assert.IsTrue(_controller.TryPlaceSelected(general));
            Assert.AreEqual(900, _wallet.Balance);

            Assert.IsTrue(_controller.TryRemoveAt(general));
            Assert.IsNull(_grid.GetOccupant(general));
            Assert.AreEqual(1000, _wallet.Balance);
        }

        [Test]
        public void Checkout_IsNotFixedAndStillAcceptsLanes()
        {
            GridCoord checkout = CellAt(0f, 100f);

            Assert.IsFalse(_controller.FixedSections.IsFixedSectionAt(checkout, _grid));
            Assert.IsTrue(_controller.FixedSections.CanSellAt(checkout, _grid));
            Assert.AreEqual(PlaceableArea.Checkout, _grid.AreaAt(checkout));
        }
    }

    /// <summary>
    /// The shipped CSV is converted into the generated fixed-section layout
    /// asset. The ordinary default layout remains player-editable only.
    /// </summary>
    public class FixedSectionLayoutAssetTests
    {
        const string LayoutPath = "Assets/_ScriptableObjects/Store/FixedSectionLayout.asset";
        const string MasterPath = "Assets/_Config/DefaultBuildLayout_WithFixedSections.json";

        [Test]
        public void MasterLayout_ContainsEveryRuntimeRow()
        {
            DefaultBuildLayoutFile master = LoadMaster();

            Assert.AreEqual(671, master.items.Count);
            Assert.AreEqual(516, CountFixedRows(master));
            Assert.AreEqual(155, master.items.Count - CountFixedRows(master));
        }

        [Test]
        public void GeneratedLayout_MatchesMasterJsonFixedRows()
        {
            DefaultBuildLayoutFile master = LoadMaster();
            FixedSectionLayout layout = AssetDatabase.LoadAssetAtPath<FixedSectionLayout>(LayoutPath);

            Assert.IsNotNull(master, "Master layout is missing.");
            Assert.IsNotNull(layout, "Generated layout asset is missing.");
            Assert.AreEqual(CountFixedRows(master), layout.entries.Count);
            Assert.AreEqual(516, layout.entries.Count);

            Assert.AreEqual(376, layout.CountFor(StoreSectionType.Storage));
            Assert.AreEqual(60, layout.CountFor(StoreSectionType.Butcher));
            Assert.AreEqual(28, layout.CountFor(StoreSectionType.Bakery));
            Assert.AreEqual(18, layout.CountFor(StoreSectionType.Deli));
            Assert.AreEqual(34, layout.CountFor(StoreSectionType.Alcohol));
            Assert.AreEqual(0, layout.CountFor(StoreSectionType.General));
            Assert.AreEqual(0, layout.CountFor(StoreSectionType.Checkout));
        }

        [Test]
        public void AlcoholFixedShelves_UseSingleStorageUpgrade()
        {
            FixedSectionLayout layout = AssetDatabase.LoadAssetAtPath<FixedSectionLayout>(LayoutPath);
            Assert.IsNotNull(layout, "Generated layout asset is missing.");

            int alcohol = 0;
            for (int i = 0; i < layout.entries.Count; i++)
            {
                FixedSectionEquipmentEntry entry = layout.entries[i];
                if (entry == null || entry.section != StoreSectionType.Alcohol) continue;

                alcohol++;
                Assert.AreEqual(UpgradeSystem.AlcoholStorageKey, entry.upgradeKey, entry.id);
                Assert.IsNotNull(entry.prefab, entry.id);
                Assert.AreEqual("Alcohol_Shelf_L1", entry.prefab.name, entry.id);
            }

            Assert.AreEqual(34, alcohol);
        }

        [Test]
        public void AlcoholShelf_IsNotAPlayerPlaceable()
        {
            PlaceableCatalog catalog = AssetDatabase.LoadAssetAtPath<PlaceableCatalog>(
                "Assets/_ScriptableObjects/Building/PlaceableCatalog.asset");
            Assert.IsNotNull(catalog);
            Assert.IsNull(catalog.Get("alcohol_shelf_1x1"),
                "Alcohol shelves must be authored fixed equipment, not build-menu items.");
        }

        [Test]
        public void Scene_HasNoAlcoholShelvesBakedIntoTheGeneralFloor()
        {
            string scene = File.ReadAllText("Assets/_Scenes/__Scene_0.unity");
            Assert.IsFalse(scene.Contains("Alcohol Shelf 1x1 ("),
                "The scene must not ship baked alcohol shelves outside the fixed section.");
        }

        [Test]
        public void AlcoholStorageUpgrade_DrivesShelfCapacity()
        {
            UpgradeProfile profile = AssetDatabase.LoadAssetAtPath<UpgradeProfile>(
                "Assets/_ScriptableObjects/Game/Upgrades/UP_AlcoholStorage.asset");
            Assert.IsNotNull(profile);
            Assert.AreEqual("Alcohol Storage", profile.displayName);

            GameObject upgradesObject = new GameObject("AlcoholCapacityTest");
            try
            {
                UpgradeSystem upgrades = upgradesObject.AddComponent<UpgradeSystem>();
                var wallet = upgradesObject.AddComponent<Supermarket.Economy.Economy>();
                wallet.Initialize(100000);
                upgrades.economy = wallet;
                upgrades.AlcoholStorageProfile = profile;

                int before = upgrades.AlcoholShelfCapacity;
                Assert.Greater(before, 0);

                Assert.IsTrue(upgrades.TryUpgradeFixed(
                    UpgradeSystem.AlcoholStorageKey, profile, "Alcohol Storage"));
                Assert.Greater(upgrades.AlcoholShelfCapacity, before);
            }
            finally
            {
                Object.DestroyImmediate(upgradesObject);
            }
        }

        [Test]
        public void EveryAuthoredEntry_HasPrefabAndLandsInAFixedSection()
        {
            FixedSectionLayout layout = AssetDatabase.LoadAssetAtPath<FixedSectionLayout>(LayoutPath);
            Assert.IsNotNull(layout, "Generated layout asset is missing.");

            GameObject gridObject = new GameObject("FixedLayoutAssetTestGrid");
            try
            {
                BuildGrid grid = gridObject.AddComponent<BuildGrid>();
                grid.size = new Vector2Int(96, 256);
                grid.cellSize = 1f;
                grid.origin = new Vector3(-8f, 0.75f, -8f);
                StoreBuildZones.ApplyTo(grid);

                for (int i = 0; i < layout.entries.Count; i++)
                {
                    FixedSectionEquipmentEntry entry = layout.entries[i];
                    Assert.IsNotNull(entry, "Null entry at index " + i);
                    Assert.IsNotNull(entry.prefab, "Null prefab on " + entry.id);
                    Assert.IsTrue(
                        FixedSectionGuard.Default.IsFixedSectionAt(entry.position, grid),
                        entry.id + " is not in a fixed section.");
                }
            }
            finally
            {
                Object.DestroyImmediate(gridObject);
            }
        }

        [Test]
        public void DefaultPlayerLayout_ContainsOnlyGeneralPlaceables()
        {
            TextAsset json = Resources.Load<TextAsset>("DefaultBuildLayout");
            Assert.IsNotNull(json, "DefaultBuildLayout resource is missing.");

            DefaultBuildLayoutFile layout = JsonUtility.FromJson<DefaultBuildLayoutFile>(json.text);
            Assert.IsNotNull(layout);
            Assert.IsNotNull(layout.items);
            Assert.Greater(layout.items.Count, 0, "Default player layout is empty.");

            PlaceableCatalog catalog = AssetDatabase.LoadAssetAtPath<PlaceableCatalog>(
                "Assets/_ScriptableObjects/Building/PlaceableCatalog.asset");
            Assert.IsNotNull(catalog);

            GameObject gridObject = new GameObject("PlayerLayoutValidationGrid");
            try
            {
                BuildGrid grid = gridObject.AddComponent<BuildGrid>();
                grid.size = new Vector2Int(96, 256);
                grid.cellSize = 1f;
                grid.origin = new Vector3(-8f, 0.75f, -8f);
                StoreBuildZones.ApplyTo(grid);

                for (int i = 0; i < layout.items.Count; i++)
                {
                    DefaultBuildLayoutItem item = layout.items[i];
                    Assert.IsNotNull(item, "Null item at " + i);
                    Assert.IsFalse(
                        DefaultBuildLayoutFixedRows.IsFixed(item),
                        item.id + " is a fixed-section row and must not ship in the player layout.");

                    PlaceableDefinition definition = catalog.Get(item.prefabId);
                    Assert.IsNotNull(
                        definition, item.id + " references unknown prefab " + item.prefabId);

                    int turns = FootprintUtility.NormalizeTurns(Mathf.RoundToInt(item.rotation / 90f));
                    Vector2Int expected = FootprintUtility.RotatedSize(definition.Footprint, turns);
                    Assert.AreEqual(expected.x, item.size.width, item.id + " width");
                    Assert.AreEqual(expected.y, item.size.depth, item.id + " depth");

                    GridCoord origin = new GridCoord(item.gridOrigin.x, item.gridOrigin.z);
                    Assert.AreEqual(
                        PlacementResult.Valid,
                        grid.CanPlace(definition, origin, turns),
                        item.id + " does not fit the grid.");
                    grid.Place(definition, origin, turns);
                }
            }
            finally
            {
                Object.DestroyImmediate(gridObject);
            }
        }

        [Test]
        public void BakeryStorageAndEquipment_UseSwappedShopCells()
        {
            DefaultBuildLayoutFile master = LoadMaster();
            int storage = 0;
            int equipment = 0;

            for (int i = 0; i < master.items.Count; i++)
            {
                DefaultBuildLayoutItem item = master.items[i];
                int cellX = item.gridOrigin.x / 16;
                int cellZ = item.gridOrigin.z / 16;

                if (item.prefabId == "bakery_storage_l1")
                {
                    Assert.AreEqual(0, cellX, item.id + " storage column");
                    Assert.AreEqual(1, cellZ, item.id + " storage row");
                    storage++;
                }
                else if (item.prefabId == "bakery_equipment_l1")
                {
                    Assert.AreEqual(0, cellX, item.id + " equipment column");
                    Assert.AreEqual(0, cellZ, item.id + " equipment row");
                    equipment++;
                }
            }

            Assert.AreEqual(16, storage);
            Assert.AreEqual(12, equipment);

            FixedSectionLayout layout = AssetDatabase.LoadAssetAtPath<FixedSectionLayout>(LayoutPath);
            Assert.IsNotNull(layout, "Generated layout asset is missing.");

            int runtimeStorage = 0;
            int runtimeEquipment = 0;
            for (int i = 0; i < layout.entries.Count; i++)
            {
                FixedSectionEquipmentEntry entry = layout.entries[i];
                if (entry.prefab == null) continue;

                int expectedRow;
                if (entry.prefab.name == "Bakery_Storage_L1")
                {
                    expectedRow = 1;
                    runtimeStorage++;
                }
                else if (entry.prefab.name == "Bakery_Equipment_L1")
                {
                    expectedRow = 0;
                    runtimeEquipment++;
                }
                else
                {
                    continue;
                }

                int cellX = Mathf.FloorToInt((entry.position.x + 8f) / 16f);
                int cellZ = Mathf.FloorToInt((entry.position.z + 8f) / 16f);
                Assert.AreEqual(0, cellX, entry.id + " runtime column");
                Assert.AreEqual(expectedRow, cellZ, entry.id + " runtime row");
            }

            Assert.AreEqual(16, runtimeStorage);
            Assert.AreEqual(12, runtimeEquipment);
        }

        static DefaultBuildLayoutFile LoadMaster()
        {
            TextAsset master = AssetDatabase.LoadAssetAtPath<TextAsset>(MasterPath);
            Assert.IsNotNull(master, "Master layout is missing.");

            DefaultBuildLayoutFile file = JsonUtility.FromJson<DefaultBuildLayoutFile>(master.text);
            Assert.IsNotNull(file, "Master layout is malformed.");
            return file;
        }

        static int CountFixedRows(DefaultBuildLayoutFile master)
        {
            int rows = 0;
            for (int i = 0; i < master.items.Count; i++)
            {
                if (DefaultBuildLayoutFixedRows.IsFixed(master.items[i])) rows++;
            }
            return rows;
        }
    }

    /// <summary>
    /// Fixed section fixtures use the tier materials from SectionModels and
    /// follow the shared upgrade levels shown in the upgrades HUD.
    /// </summary>
    public class FixedSectionUpgradeVisualTests
    {
        const string MaterialFolder = "Assets/_Materials/SectionModels/Tier_L";

        [Test]
        public void UpgradingEquipment_SwapsDominantSurfacesButKeepsAccents()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Prefabs/SectionModels/Butcher_Equipment_L1.prefab");
            Assert.IsNotNull(prefab);

            Material[] tier = LoadTierMaterials();
            GameObject upgradesObject = new GameObject("FixedVisualTestUpgrades");
            GameObject spawnerObject = new GameObject("FixedVisualTestSpawner");
            FixedSectionLayout layout = ScriptableObject.CreateInstance<FixedSectionLayout>();
            UpgradeProfile profile = ScriptableObject.CreateInstance<UpgradeProfile>();

            try
            {
                layout.entries.Add(new FixedSectionEquipmentEntry
                {
                    id = "visual_test",
                    section = StoreSectionType.Butcher,
                    prefab = prefab,
                    position = Vector3.zero,
                    yaw = 0f,
                    upgradeKey = UpgradeSystem.ButcherKey
                });

                UpgradeSystem upgrades = upgradesObject.AddComponent<UpgradeSystem>();
                var wallet = upgradesObject.AddComponent<Supermarket.Economy.Economy>();
                wallet.Initialize(100000);
                upgrades.economy = wallet;
                FixedSectionLayoutSpawner spawner = spawnerObject.AddComponent<FixedSectionLayoutSpawner>();
                spawner.layout = layout;
                spawner.upgrades = upgrades;
                spawner.levelMaterials = tier;
                spawner.spawnOnAwake = false;
                spawner.Spawn();

                Renderer renderer = spawner.Spawned[0].GetComponentInChildren<Renderer>(true);
                Assert.AreEqual(3, CountMaterials(renderer, tier[0]));
                CollectionAssert.AreEqual(new[] { "Dark" }, AccentMaterials(renderer));

                Assert.IsTrue(upgrades.TryUpgradeFixed(UpgradeSystem.ButcherKey, profile, "Butcher"));
                Assert.AreEqual(3, CountMaterials(renderer, tier[1]));
                CollectionAssert.AreEqual(new[] { "Dark" }, AccentMaterials(renderer));

                Assert.IsTrue(upgrades.TryUpgradeFixed(UpgradeSystem.ButcherKey, profile, "Butcher"));
                Assert.AreEqual(3, CountMaterials(renderer, tier[2]));

                foreach (GameObject instance in spawner.Spawned) Object.DestroyImmediate(instance);
            }
            finally
            {
                Object.DestroyImmediate(spawnerObject);
                Object.DestroyImmediate(upgradesObject);
                Object.DestroyImmediate(layout);
                Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void DeliEquipmentAndStorage_ShowTierOnDominantSurfaces()
        {
            Material[] tier = LoadTierMaterials();
            GameObject upgradesObject = new GameObject("FixedDeliVisualTestUpgrades");
            GameObject spawnerObject = new GameObject("FixedDeliVisualTestSpawner");
            FixedSectionLayout layout = ScriptableObject.CreateInstance<FixedSectionLayout>();
            UpgradeProfile profile = ScriptableObject.CreateInstance<UpgradeProfile>();

            try
            {
                AddEntry(layout, "deli_equipment", StoreSectionType.Deli,
                    "Assets/_Prefabs/SectionModels/Deli_Equipment_L1.prefab", UpgradeSystem.DeliKey);
                AddEntry(layout, "deli_storage", StoreSectionType.Deli,
                    "Assets/_Prefabs/SectionModels/Deli_Storage_L1.prefab", UpgradeSystem.DeliStorageKey);

                UpgradeSystem upgrades = upgradesObject.AddComponent<UpgradeSystem>();
                var wallet = upgradesObject.AddComponent<Supermarket.Economy.Economy>();
                wallet.Initialize(100000);
                upgrades.economy = wallet;
                FixedSectionLayoutSpawner spawner = spawnerObject.AddComponent<FixedSectionLayoutSpawner>();
                spawner.layout = layout;
                spawner.upgrades = upgrades;
                spawner.levelMaterials = tier;
                spawner.spawnOnAwake = false;
                spawner.Spawn();

                Renderer equipment = spawner.Spawned[0].GetComponentInChildren<Renderer>(true);
                Renderer storage = spawner.Spawned[1].GetComponentInChildren<Renderer>(true);
                Assert.AreEqual(3, CountMaterials(equipment, tier[0]));
                Assert.AreEqual(3, CountMaterials(storage, tier[0]));
                string[] equipmentAccents = AccentMaterials(equipment);

                Assert.IsTrue(upgrades.TryUpgradeFixed(UpgradeSystem.DeliKey, profile, "Deli"));
                Assert.IsTrue(upgrades.TryUpgradeFixed(UpgradeSystem.DeliStorageKey, profile, "Deli Storage"));
                Assert.AreEqual(3, CountMaterials(equipment, tier[1]));
                Assert.AreEqual(3, CountMaterials(storage, tier[1]));
                CollectionAssert.AreEqual(equipmentAccents, AccentMaterials(equipment));

                foreach (GameObject instance in spawner.Spawned) Object.DestroyImmediate(instance);
            }
            finally
            {
                Object.DestroyImmediate(spawnerObject);
                Object.DestroyImmediate(upgradesObject);
                Object.DestroyImmediate(layout);
                Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void AllStorageShelves_ShareTheSingleStorageUpgradeLevel()
        {
            string normalized = FixedSectionLayoutSpawner.NormalizeUpgradeKey("storage_shelf_17");
            Assert.AreEqual(UpgradeSystem.StorageShelfKeyPrefix + "0", normalized);

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Prefabs/SectionModels/Storage_Tall_Shelf_L1.prefab");
            Assert.IsNotNull(prefab);

            Material[] tier = LoadTierMaterials();
            GameObject upgradesObject = new GameObject("FixedStorageVisualTestUpgrades");
            GameObject spawnerObject = new GameObject("FixedStorageVisualTestSpawner");
            FixedSectionLayout layout = ScriptableObject.CreateInstance<FixedSectionLayout>();
            UpgradeProfile profile = ScriptableObject.CreateInstance<UpgradeProfile>();

            try
            {
                layout.entries.Add(new FixedSectionEquipmentEntry
                {
                    id = "storage_visual_test",
                    section = StoreSectionType.Storage,
                    prefab = prefab,
                    position = Vector3.zero,
                    yaw = 0f,
                    upgradeKey = "storage_shelf_17"
                });

                UpgradeSystem upgrades = upgradesObject.AddComponent<UpgradeSystem>();
                var wallet = upgradesObject.AddComponent<Supermarket.Economy.Economy>();
                wallet.Initialize(100000);
                upgrades.economy = wallet;
                FixedSectionLayoutSpawner spawner = spawnerObject.AddComponent<FixedSectionLayoutSpawner>();
                spawner.layout = layout;
                spawner.upgrades = upgrades;
                spawner.levelMaterials = tier;
                spawner.spawnOnAwake = false;
                spawner.Spawn();

                Renderer renderer = spawner.Spawned[0].GetComponentInChildren<Renderer>(true);
                Assert.AreEqual(tier[0], TierMaterial(renderer));

                Assert.IsTrue(upgrades.TryUpgradeFixed(
                    UpgradeSystem.StorageShelfKeyPrefix + "0", profile, "Storage Shelves"));
                Assert.AreEqual(tier[1], TierMaterial(renderer));

                foreach (GameObject instance in spawner.Spawned) Object.DestroyImmediate(instance);
            }
            finally
            {
                Object.DestroyImmediate(spawnerObject);
                Object.DestroyImmediate(upgradesObject);
                Object.DestroyImmediate(layout);
                Object.DestroyImmediate(profile);
            }
        }

        static void AddEntry(FixedSectionLayout layout, string id, StoreSectionType section,
            string prefabPath, string upgradeKey)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.IsNotNull(prefab);
            layout.entries.Add(new FixedSectionEquipmentEntry
            {
                id = id,
                section = section,
                prefab = prefab,
                position = Vector3.zero,
                yaw = 0f,
                upgradeKey = upgradeKey
            });
        }

        static Material[] LoadTierMaterials()
        {
            Material[] materials = new Material[UpgradeProfile.MaxLevel];
            for (int i = 0; i < materials.Length; i++)
            {
                materials[i] = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + (i + 1) + ".mat");
                Assert.IsNotNull(materials[i]);
            }
            return materials;
        }

        static Material TierMaterial(Renderer renderer)
        {
            Material[] materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] != null && materials[i].name.StartsWith("Tier_L", System.StringComparison.Ordinal))
                    return materials[i];
            }
            return null;
        }

        static int CountMaterials(Renderer renderer, Material material)
        {
            int count = 0;
            Material[] materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == material) count++;
            }
            return count;
        }

        static string[] AccentMaterials(Renderer renderer)
        {
            System.Collections.Generic.List<string> names = new System.Collections.Generic.List<string>();
            Material[] materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                Material material = materials[i];
                if (material == null || IsUpgradeable(material)) continue;
                names.Add(material.name);
            }
            return names.ToArray();
        }

        static bool IsUpgradeable(Material material)
        {
            string name = material.name;
            return name.StartsWith("Tier_L", System.StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Frame", System.StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Metal", System.StringComparison.OrdinalIgnoreCase);
        }
    }

    public class BuildModeBarrierTests
    {
        [Test]
        public void BuildMode_TurnsWallsTranslucentAndRestoresOriginals()
        {
            GameObject wall = new GameObject("BuildModeBarrierTestWall");
            GameObject controllerObject = new GameObject("BuildModeBarrierTestController");
            Material normalMaterial = new Material(Shader.Find("Sprites/Default"));
            Material translucentMaterial = new Material(Shader.Find("Sprites/Default"));
            try
            {
                MeshRenderer renderer = wall.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = normalMaterial;

                BuildController controller = controllerObject.AddComponent<BuildController>();
                BuildModeBarrier barrier = wall.AddComponent<BuildModeBarrier>();
                barrier.controller = controller;
                barrier.translucentMaterial = translucentMaterial;

                barrier.Apply();
                Assert.AreSame(normalMaterial, renderer.sharedMaterial);

                controller.SetBuildMode(true);
                barrier.Apply();
                Assert.AreSame(translucentMaterial, renderer.sharedMaterial);
                Assert.AreEqual(ShadowCastingMode.Off, renderer.shadowCastingMode);

                controller.SetBuildMode(false);
                barrier.Apply();
                Assert.AreSame(normalMaterial, renderer.sharedMaterial);
                Assert.AreEqual(ShadowCastingMode.On, renderer.shadowCastingMode);
            }
            finally
            {
                Object.DestroyImmediate(wall);
                Object.DestroyImmediate(controllerObject);
                Object.DestroyImmediate(normalMaterial);
                Object.DestroyImmediate(translucentMaterial);
            }
        }
    }
}
