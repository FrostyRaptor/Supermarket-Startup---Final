using System;
using System.Collections.Generic;
using NUnit.Framework;
using Supermarket.Building;
using UnityEditor;
using UnityEngine;

namespace Supermarket.Tests
{
  public class DefaultBuildLayoutTests
  {
    GameObject _gridObject;
    GameObject _storeObject;
    BuildLayoutStore _store;

    [TearDown]
    public void TearDown()
    {
      if (_store != null)
      {
        PlayerPrefs.DeleteKey(_store.StorageKey);
        PlayerPrefs.DeleteKey(_store.StorageKey + ".corrupt");
        PlayerPrefs.Save();
      }

      if (_storeObject != null) UnityEngine.Object.DestroyImmediate(_storeObject);
      if (_gridObject != null) UnityEngine.Object.DestroyImmediate(_gridObject);
    }

    /// <summary>Number of placements in the shipped default layout resource.</summary>
    static int ShippedItemCount()
    {
      TextAsset asset = Resources.Load<TextAsset>("DefaultBuildLayout");
      Assert.IsNotNull(asset, "Resources/DefaultBuildLayout.json is missing.");
      DefaultBuildLayoutFile file = JsonUtility.FromJson<DefaultBuildLayoutFile>(asset.text);
      Assert.IsNotNull(file, "Default layout JSON could not be parsed.");
      Assert.IsNotNull(file.items, "Default layout has no items array.");
      return file.items.Count;
    }

    [Test]
    public void DefaultLayout_ReplacesSceneBakedLayout()
    {
      PlaceableCatalog catalog = AssetDatabase.LoadAssetAtPath<PlaceableCatalog>(
        "Assets/_ScriptableObjects/Building/PlaceableCatalog.asset");
      Assert.IsNotNull(catalog);

      _gridObject = new GameObject("DefaultLayoutReplacementTestGrid");
      BuildGrid grid = _gridObject.AddComponent<BuildGrid>();
      grid.size = new Vector2Int(96, 256);
      grid.cellSize = 1f;
      grid.origin = new Vector3(-8f, 0.75f, -8f);
      grid.exclusionZones = StoreBuildZones.CreateDefaultZones();

      GameObject stale = new GameObject("Stale Scene Placement");
      stale.transform.SetParent(_gridObject.transform, false);
      stale.AddComponent<PlacedObject>();

      _storeObject = new GameObject("DefaultLayoutReplacementTestStore");
      _store = _storeObject.AddComponent<BuildLayoutStore>();
      _store.grid = grid;
      _store.catalog = catalog;
      _store.FileName = "default-replacement-test-" + Guid.NewGuid().ToString("N");
      _store.loadOnStart = false;
      _store.saveOnChange = false;

      Assert.IsTrue(_store.ApplyDefaultLayout(false));
      Assert.IsTrue(stale == null);

      List<PlacedObject> placed = new List<PlacedObject>();
      grid.GetAllPlacedObjects(placed);
      Assert.AreEqual(ShippedItemCount(), placed.Count);
    }

    [Test]
    public void ResetToDefaultLayout_ClearsStaleSavedLayout()
    {
      PlaceableCatalog catalog = AssetDatabase.LoadAssetAtPath<PlaceableCatalog>(
        "Assets/_ScriptableObjects/Building/PlaceableCatalog.asset");
      Assert.IsNotNull(catalog);

      _gridObject = new GameObject("DefaultLayoutResetTestGrid");
      BuildGrid grid = _gridObject.AddComponent<BuildGrid>();
      grid.size = new Vector2Int(96, 256);
      grid.cellSize = 1f;
      grid.origin = new Vector3(-8f, 0.75f, -8f);
      grid.exclusionZones = StoreBuildZones.CreateDefaultZones();

      _storeObject = new GameObject("DefaultLayoutResetTestStore");
      _store = _storeObject.AddComponent<BuildLayoutStore>();
      _store.grid = grid;
      _store.catalog = catalog;
      _store.FileName = "default-reset-test-" + Guid.NewGuid().ToString("N");
      _store.loadOnStart = false;
      _store.saveOnChange = false;

      _store.Storage.Save(_store.StorageKey, "{\"version\":1,\"objects\":[]}");
      _store.Storage.Flush();
      Assert.IsTrue(_store.Storage.Has(_store.StorageKey));

      Assert.IsTrue(_store.ResetToDefaultLayout());
      Assert.IsFalse(_store.Storage.Has(_store.StorageKey));

      List<PlacedObject> placed = new List<PlacedObject>();
      grid.GetAllPlacedObjects(placed);
      Assert.AreEqual(ShippedItemCount(), placed.Count);
    }

    [Test]
    public void DefaultLayout_PlacesEveryShippedItem()
    {
      PlaceableCatalog catalog = AssetDatabase.LoadAssetAtPath<PlaceableCatalog>(
        "Assets/_ScriptableObjects/Building/PlaceableCatalog.asset");
      Assert.IsNotNull(catalog);

      _gridObject = new GameObject("DefaultLayoutTestGrid");
      BuildGrid grid = _gridObject.AddComponent<BuildGrid>();
      grid.size = new Vector2Int(96, 256);
      grid.cellSize = 1f;
      grid.origin = new Vector3(-8f, 0.75f, -8f);
      grid.exclusionZones = StoreBuildZones.CreateDefaultZones();

      _storeObject = new GameObject("DefaultLayoutTestStore");
      _store = _storeObject.AddComponent<BuildLayoutStore>();
      _store.grid = grid;
      _store.catalog = catalog;
      _store.FileName = "default-layout-test-" + Guid.NewGuid().ToString("N");
      _store.loadOnStart = false;
      _store.saveOnChange = false;

      Assert.IsTrue(_store.ApplyDefaultLayout(false));

      List<PlacedObject> placed = new List<PlacedObject>();
      grid.GetAllPlacedObjects(placed);
      Assert.AreEqual(ShippedItemCount(), placed.Count);
      // obj_045 freezer_4x2 at (35,2) covers x 35..38, z 2..3.
      Assert.IsNotNull(grid.GetOccupant(new GridCoord(38, 2)));
      Assert.IsNotNull(grid.GetOccupant(new GridCoord(2, 72)));
    }
  }
}
