using System.Collections.Generic;
using Supermarket.Config;
using UnityEngine;

namespace Supermarket.Building
{
    /// <summary>
    /// Default read-only rules for fixed store sections. Storage, butcher,
    /// bakery, deli and alcohol have authored layouts; the player may not place
    /// or sell/remove equipment inside them. General floor and checkout remain
    /// player-editable.
    /// </summary>
    public sealed class FixedSectionGuard : IFixedSectionGuard
    {
        public static readonly FixedSectionGuard Default = new FixedSectionGuard();

        FixedSectionGuard() { }

        public bool IsFixedSection(StoreSectionType section)
        {
            switch (section)
            {
                case StoreSectionType.Storage:
                case StoreSectionType.Butcher:
                case StoreSectionType.Bakery:
                case StoreSectionType.Deli:
                case StoreSectionType.Alcohol:
                    return true;
                default:
                    return false;
            }
        }

        public bool IsFixedSectionAt(GridCoord cell, IGridOccupancy grid)
        {
            BuildGrid buildGrid = grid as BuildGrid;
            if (buildGrid == null || buildGrid.exclusionZones == null) return false;

            return IsFixedSectionAt(buildGrid.CoordToWorldCenter(cell), buildGrid);
        }

        public bool IsFixedSectionAt(Vector3 world, IGridOccupancy grid)
        {
            BuildGrid buildGrid = grid as BuildGrid;
            if (buildGrid == null || buildGrid.exclusionZones == null) return false;

            List<BuildExclusionZone> zones = buildGrid.exclusionZones;
            for (int i = 0; i < zones.Count; i++)
            {
                BuildExclusionZone zone = zones[i];
                if (zone == null || !zone.IsBlocked) continue;
                if (!IsFixedSection(zone.section)) continue;
                if (zone.ContainsWorld(world)) return true;
            }

            return false;
        }

        public bool CanPlace(PlaceableDefinition definition, GridCoord cell, IGridOccupancy grid)
        {
            return definition != null && grid != null && !IsFixedSectionAt(cell, grid);
        }

        public bool CanSell(PlacedObject placed, IGridOccupancy grid)
        {
            if (placed == null) return false;

            FixedSectionEquipment marker = FixedSectionEquipment.Find(placed.gameObject);
            if (marker != null) return marker.CanSell;

            return !IsFixedSectionAt(placed.transform.position, grid);
        }

        public bool CanSellAt(GridCoord cell, IGridOccupancy grid)
        {
            return !IsFixedSectionAt(cell, grid);
        }
    }
}
