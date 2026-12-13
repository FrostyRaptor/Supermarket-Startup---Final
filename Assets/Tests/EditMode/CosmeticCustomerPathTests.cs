using System.Collections.Generic;
using NUnit.Framework;
using Supermarket.Building;
using Supermarket.Config;
using Supermarket.Customers;
using UnityEngine;

namespace Supermarket.Tests.EditMode
{
    public class CosmeticCustomerPathTests
    {
        [Test]
        public void TryFindPath_FindsRouteAroundOccupiedCells()
        {
            GameObject go = new GameObject("Grid");
            BuildGrid grid = go.AddComponent<BuildGrid>();
            grid.size = new Vector2Int(5, 5);
            grid.cellSize = 1f;
            grid.origin = Vector3.zero;
            grid.exclusionZones.Clear();

            // Block middle column except top row to force a detour.
            GameObject blockerPrefab = MakeBlockerPrefab();
            PlaceableDefinition def = ScriptableObject.CreateInstance<PlaceableDefinition>();
            def.id = "blocker";
            def.displayName = "Blocker";
            def.prefab = blockerPrefab;
            def.footprint = Vector2Int.one;

            Assert.IsNotNull(grid.Place(def, new GridCoord(2, 0), 0));
            Assert.IsNotNull(grid.Place(def, new GridCoord(2, 1), 0));
            Assert.IsNotNull(grid.Place(def, new GridCoord(2, 2), 0));
            Assert.IsNotNull(grid.Place(def, new GridCoord(2, 3), 0));
            // (2,4) left open as the detour.

            var path = new List<GridCoord>();
            bool found = CustomerPathPlanner.TryFindPath(grid, new GridCoord(0, 2), new GridCoord(4, 2), path);

            Assert.IsTrue(found);
            Assert.Greater(path.Count, 0);
            Assert.AreEqual(new GridCoord(4, 2), path[path.Count - 1]);

            // Path must not go through occupied cells.
            for (int i = 0; i < path.Count; i++)
            {
                Assert.IsNull(grid.GetOccupant(path[i]), "Path stepped on occupied cell " + path[i]);
            }

            Object.DestroyImmediate(def);
            Object.DestroyImmediate(blockerPrefab);
            Object.DestroyImmediate(go);
        }

        [Test]
        public void TryFindPath_RespectsBlockedZonesAndFailsWhenNoRoute()
        {
            GameObject go = new GameObject("Grid");
            BuildGrid grid = go.AddComponent<BuildGrid>();
            grid.size = new Vector2Int(4, 4);
            grid.cellSize = 1f;
            grid.origin = Vector3.zero;
            grid.exclusionZones.Clear();
            grid.exclusionZones.Add(new BuildExclusionZone(StoreSectionType.Storage, 1f, 0f, 2f, 4f, BuildZoneAccess.Blocked));

            var path = new List<GridCoord>();
            bool found = CustomerPathPlanner.TryFindPath(grid, new GridCoord(0, 0), new GridCoord(3, 0), path);

            Assert.IsFalse(found);
            Assert.AreEqual(0, path.Count);

            Object.DestroyImmediate(go);
        }

        static GameObject MakeBlockerPrefab()
        {
            var go = new GameObject("Blocker");
            go.AddComponent<BoxCollider>();
            return go;
        }
    }
}
