using System;
using System.Collections.Generic;
using Supermarket.Building;

namespace Supermarket.Customers
{
  /// <summary>
  /// Grid pathfinding for cosmetic customer walkers. Uses 4-neighborhood BFS over
  /// BuildGrid walkable cells (inside bounds/exclusions and not occupied).
  /// Pure logic: no scene objects are created and no simulation state is touched.
  /// </summary>
  public static class CustomerPathPlanner
  {
    static readonly GridCoord[] Dirs =
    {
      new GridCoord(1, 0),
      new GridCoord(-1, 0),
      new GridCoord(0, 1),
      new GridCoord(0, -1)
    };

    public static bool TryFindPath(BuildGrid grid, GridCoord start, GridCoord goal, List<GridCoord> results, int maxVisited = 0)
    {
      return TryFindPath(grid, start, goal, results, null, maxVisited);
    }

    public static bool TryFindPath(BuildGrid grid, GridCoord start, GridCoord goal, List<GridCoord> results, HashSet<int> blockedCells, int maxVisited = 0)
    {
      return TryFindPath(grid, start, goal, results, blockedCells, null, maxVisited);
    }

    public static bool TryFindPath(BuildGrid grid, GridCoord start, GridCoord goal, List<GridCoord> results, HashSet<int> blockedCells, Func<GridCoord, GridCoord, bool> canTraverse, int maxVisited = 0)
    {
      return TryFindPath(grid, start, goal, results, blockedCells, canTraverse, maxVisited, null, null, null);
    }

    /// <summary>
    /// Buffer-reusing overload: pass arrays/queue sized for the grid to avoid
    /// per-search allocations (the shipped grid has 24,576 cells). Buffers are
    /// fully reset here, so callers may retain and reuse them across searches.
    /// </summary>
    public static bool TryFindPath(BuildGrid grid, GridCoord start, GridCoord goal, List<GridCoord> results, HashSet<int> blockedCells, Func<GridCoord, GridCoord, bool> canTraverse, int maxVisited, int[] cameFromBuffer, bool[] visitedBuffer, Queue<GridCoord> queueBuffer)
    {
      if (results == null) throw new ArgumentNullException(nameof(results));
      results.Clear();
      if (grid == null) return false;
      if (!IsWalkable(grid, start, blockedCells) || !IsWalkable(grid, goal, blockedCells)) return false;

      if (start == goal)
      {
        results.Add(goal);
        return true;
      }

      int width = grid.Width;
      int depth = grid.Depth;
      int cellCount = width * depth;
      if (cellCount <= 0) return false;

      int limit = maxVisited > 0 ? maxVisited : cellCount;
      int startIndex = ToIndex(start, width);
      int goalIndex = ToIndex(goal, width);

      int[] cameFrom = cameFromBuffer != null && cameFromBuffer.Length >= cellCount ? cameFromBuffer : new int[cellCount];
      bool[] visited = visitedBuffer != null && visitedBuffer.Length >= cellCount ? visitedBuffer : new bool[cellCount];
      for (int i = 0; i < cellCount; i++) { cameFrom[i] = -1; visited[i] = false; }

      Queue<GridCoord> queue = queueBuffer ?? new Queue<GridCoord>(128);
      queue.Clear();
      visited[startIndex] = true;
      queue.Enqueue(start);

      int visitedCount = 0;
      bool found = false;

      while (queue.Count > 0)
      {
        GridCoord current = queue.Dequeue();
        visitedCount++;
        if (visitedCount > limit) break;

        for (int i = 0; i < Dirs.Length; i++)
        {
          GridCoord next = current + Dirs[i];
          if (!IsWalkable(grid, next, blockedCells)) continue;
          if (canTraverse != null && !canTraverse(current, next)) continue;

          int nextIndex = ToIndex(next, width);
          if (nextIndex < 0 || nextIndex >= cellCount) continue;
          if (visited[nextIndex]) continue;

          visited[nextIndex] = true;
          cameFrom[nextIndex] = ToIndex(current, width);

          if (nextIndex == goalIndex)
          {
            found = true;
            queue.Clear();
            break;
          }

          queue.Enqueue(next);
        }
      }

      if (!found) return false;

      int cursor = goalIndex;
      int guard = cellCount + 1;
      while (cursor >= 0 && guard-- > 0)
      {
        results.Add(FromIndex(cursor, width));
        if (cursor == startIndex) break;
        cursor = cameFrom[cursor];
      }

      if (results.Count == 0 || results[results.Count - 1] != start)
      {
        results.Clear();
        return false;
      }

      results.Reverse();
      if (results.Count > 0 && results[0] == start) results.RemoveAt(0);
      return results.Count > 0;
    }

    public static bool IsWalkable(BuildGrid grid, GridCoord cell)
    {
      return IsWalkable(grid, cell, null);
    }

    public static bool IsWalkable(BuildGrid grid, GridCoord cell, HashSet<int> blockedCells)
    {
      if (grid == null) return false;
      if (!grid.IsInside(cell)) return false;
      if (blockedCells != null && blockedCells.Contains(ToIndex(cell, grid.Width))) return false;
      return grid.GetOccupant(cell) == null;
    }

    static int ToIndex(GridCoord cell, int width)
    {
      return cell.Z * width + cell.X;
    }

    static GridCoord FromIndex(int index, int width)
    {
      return new GridCoord(index % width, index / width);
    }
  }
}
