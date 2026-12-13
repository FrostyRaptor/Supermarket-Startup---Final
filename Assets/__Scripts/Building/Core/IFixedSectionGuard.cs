using Supermarket.Config;
using UnityEngine;

namespace Supermarket.Building
{
    /// <summary>
    /// Backend rules for store sections whose layout the player cannot edit.
    /// Assign an implementation to BuildController to override the default rules.
    /// </summary>
    public interface IFixedSectionGuard
    {
        bool IsFixedSection(StoreSectionType section);

        bool IsFixedSectionAt(GridCoord cell, IGridOccupancy grid);

        bool IsFixedSectionAt(Vector3 world, IGridOccupancy grid);

        bool CanPlace(PlaceableDefinition definition, GridCoord cell, IGridOccupancy grid);

        bool CanSell(PlacedObject placed, IGridOccupancy grid);

        bool CanSellAt(GridCoord cell, IGridOccupancy grid);
    }
}
