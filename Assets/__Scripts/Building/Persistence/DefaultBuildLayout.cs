using System;
using System.Collections.Generic;
using UnityEngine;

namespace Supermarket.Building
{
  /// <summary>
  /// Wire format for the shipped default store layout JSON. The layout uses
  /// prefab IDs and degree rotations so it can be authored outside Unity;
  /// <see cref="BuildLayoutStore"/> converts it to runtime grid placements.
  /// </summary>
  [Serializable]
  public class DefaultBuildLayoutFile
  {
    public int version = 1;
    public string scene;
    public DefaultBuildGridSize gridSize;
    public List<DefaultBuildLayoutItem> items = new List<DefaultBuildLayoutItem>();
  }

  [Serializable]
  public class DefaultBuildGridSize
  {
    public int width;
    public int height;
  }

  [Serializable]
  public class DefaultBuildLayoutItem
  {
    public string id;
    public string prefabId;
    public string category;
    public DefaultBuildGridPoint gridOrigin;
    public DefaultBuildItemSize size;
    public int rotation;

    /// <summary>Authoring-only flag for rows that belong to a fixed store section.</summary>
    public bool fixedSection;
  }

  /// <summary>
  /// Shared rule for identifying fixed-section rows in the master layout. The
  /// section-model prefab IDs cover every authored fixture, including alcohol.
  /// The flag remains supported for older hand-authored rows.
  /// </summary>
  public static class DefaultBuildLayoutFixedRows
  {
    public static readonly string[] PrefabIds =
    {
      "storage_tall_shelf_l1",
      "bakery_storage_l1", "bakery_equipment_l1",
      "butcher_storage_l1", "butcher_equipment_l1",
      "deli_storage_l1", "deli_equipment_l1",
      "alcohol_shelf_l1"
    };

    public static bool IsFixed(DefaultBuildLayoutItem item)
    {
      if (item == null) return false;
      if (item.fixedSection) return true;

      for (int i = 0; i < PrefabIds.Length; i++)
      {
        if (string.Equals(item.prefabId, PrefabIds[i], StringComparison.Ordinal)) return true;
      }

      return false;
    }
  }

  [Serializable]
  public class DefaultBuildGridPoint
  {
    public int x;
    public int z;
  }

  [Serializable]
  public class DefaultBuildItemSize
  {
    public int width;
    public int depth;
  }
}
