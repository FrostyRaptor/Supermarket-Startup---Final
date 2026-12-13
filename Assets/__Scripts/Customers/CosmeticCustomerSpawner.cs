using System.Collections.Generic;
using Supermarket.Building;
using Supermarket.Core;
using UnityEngine;

namespace Supermarket.Customers
{
  /// <summary>
  /// Spawns cosmetic-only Person.prefab walkers that browse placed fixtures.
  /// This system is visual only: it never touches SalesProcessor, Economy,
  /// Inventory, save data, tasks, or progression.
  /// </summary>
  public class CosmeticCustomerSpawner : MonoBehaviour
  {
    [Header("References")]
    public GameClock clock;
    public BuildGrid grid;
    public BuildController buildController;
    public GameObject personPrefab;
    public Transform entrancePoint;
    public Transform exitPoint;

    [Header("Spawn/Exit")]
    [Tooltip("Optional. If set, entrance uses this transform position.")]
    public string entranceCellName = "";
    [Tooltip("Optional. If set, exit uses this transform position.")]
    public string exitCellName = "";
    public float doorMargin = 0.75f;
    [Tooltip("When true and no points/names are set, use far store edges (neg X / neg Z spawn, neg X / pos Z despawn).")]
    public bool useFarEdgeDefaults = true;

    [Header("Spawning")]
    public int maxActiveCustomers = 8;
    public float spawnIntervalSeconds = 2.5f;
    public float walkSpeed = 3.25f;

    [Header("Browsing")]
    public int minStops = 1;
    public int maxStops = 3;
    public float browseSecondsMin = 1.5f;
    public float browseSecondsMax = 3.0f;
    public float walkerHeightOffset = 1f;

    struct TripPlan
    {
      public List<GridCoord> stops;
      public int stopIndex;
      public bool leaving;
    }

    readonly List<CustomerWalker> _active = new List<CustomerWalker>();
    readonly List<CustomerWalker> _pool = new List<CustomerWalker>();
    readonly Dictionary<CustomerWalker, TripPlan> _plans = new Dictionary<CustomerWalker, TripPlan>();
    readonly List<PlacedObject> _placedBuffer = new List<PlacedObject>();
    readonly List<GridCoord> _pathCells = new List<GridCoord>();
    readonly List<Vector3> _waypoints = new List<Vector3>();
    readonly List<GridCoord> _adjacentBuffer = new List<GridCoord>();
    readonly List<GridCoord> _candidateStops = new List<GridCoord>();
    readonly HashSet<int> _blockedWallCells = new HashSet<int>();
    readonly RaycastHit[] _sphereHits = new RaycastHit[16];

    // Cached walkability per grid cell (rebuilt when layout/walls change) so
    // pathfinding and per-frame target checks are array lookups, not physics
    // queries. 96x256 cells ≈ 24 KB.
    bool[] _walkableCache;
    bool _walkableCacheDirty = true;
    bool _wallCellsBuilt;

    // Reusable BFS buffers (see CustomerPathPlanner buffer overload).
    int[] _pathCameFrom;
    bool[] _pathVisited;
    readonly Queue<GridCoord> _pathQueue = new Queue<GridCoord>(128);

    float _spawnTimer;
    bool _layoutDirty;
    bool _subscribedToGrid;
    bool _wallCellsDirty = true;

    public int ActiveCount { get { return _active.Count; } }

    void Start()
    {
      Initialize();
    }

    public void Initialize()
    {
      if (clock == null) clock = FindFirstObjectByType<GameClock>();
      if (grid == null) grid = FindFirstObjectByType<BuildGrid>();
      if (buildController == null) buildController = FindFirstObjectByType<BuildController>();

      if (clock != null)
      {
        clock.DayEnding -= OnDayEnding;
        clock.DayEnding += OnDayEnding;
      }

      SubscribeToGrid();
      _spawnTimer = 0f;
      _wallCellsDirty = true;
    }

    void OnDestroy()
    {
      if (clock != null) clock.DayEnding -= OnDayEnding;
      UnsubscribeFromGrid();
      ClearAll();
    }

    void OnEnable()
    {
      _wallCellsDirty = true;
    }

    void OnDisable()
    {
      // Keep pooled objects but clear active walkers when disabled.
      ClearAll();
    }

    void Update()
    {
      Tick(Time.deltaTime);
    }

    public void Tick(float deltaTime)
    {
      if (deltaTime <= 0f) return;

      if (!CanSimulate)
      {
        // Cosmetic system pauses in build mode / paused day. Do not accumulate huge timer debt.
        _spawnTimer = Mathf.Min(_spawnTimer, Mathf.Max(0.1f, spawnIntervalSeconds));
        return;
      }

      if (_wallCellsDirty)
      {
        RebuildWallCells();
      }

      if (_layoutDirty)
      {
        _layoutDirty = false;
        RepathActiveWalkers();
      }

      _spawnTimer += deltaTime;
      float interval = Mathf.Max(0.1f, spawnIntervalSeconds);
      while (_spawnTimer >= interval)
      {
        _spawnTimer -= interval;
        TrySpawnWalker();
        if (_active.Count >= Mathf.Max(0, maxActiveCustomers)) break;
      }

      for (int i = _active.Count - 1; i >= 0; i--)
      {
        CustomerWalker walker = _active[i];
        if (walker == null)
        {
          _active.RemoveAt(i);
          continue;
        }

        // Safety: if the current target cell became blocked/occupied, repath.
        if ((walker.State == CustomerWalker.WalkerState.Moving || walker.State == CustomerWalker.WalkerState.Leaving) &&
            !IsWalkerTargetStillWalkable(walker))
        {
          if (!TryAssignNextRoute(walker))
          {
            RecycleWalkerAt(i);
            continue;
          }
        }

        walker.Tick(deltaTime);
        if (walker.IsDone)
        {
          RecycleWalkerAt(i);
        }
      }
    }

    bool CanSimulate
    {
      get
      {
        if (grid == null || personPrefab == null) return false;
        if (clock != null && (clock.DayEnded || clock.IsPaused)) return false;
        if (buildController != null && buildController.IsInBuildMode) return false;
        return true;
      }
    }

    void TrySpawnWalker()
    {
      if (_active.Count >= Mathf.Max(0, maxActiveCustomers)) return;
      if (grid == null || personPrefab == null) return;

      GridCoord startCell;
      if (!TryGetEntranceCell(out startCell)) return;

      CustomerWalker walker = GetWalker();
      PositionWalkerAtCell(walker, startCell);
      walker.Initialize(this, walkSpeed);

      TripPlan plan = BuildTripPlan(startCell);
      _plans[walker] = plan;
      _active.Add(walker);

      if (!TryAssignNextRoute(walker))
      {
        // No route possible right now; recycle quietly.
        RecycleWalker(walker);
      }
    }

    TripPlan BuildTripPlan(GridCoord startCell)
    {
      TripPlan plan = new TripPlan
      {
        stops = new List<GridCoord>(),
        stopIndex = 0,
        leaving = false
      };

      int stopCount = Random.Range(Mathf.Max(0, minStops), Mathf.Max(0, maxStops) + 1);
      CollectBrowseCandidates(startCell);

      for (int i = 0; i < stopCount && _candidateStops.Count > 0; i++)
      {
        int pick = Random.Range(0, _candidateStops.Count);
        GridCoord chosen = _candidateStops[pick];
        _candidateStops.RemoveAt(pick);

        // Avoid immediate duplicates / same-as-start.
        if (chosen == startCell) { i--; continue; }
        if (plan.stops.Count > 0 && plan.stops[plan.stops.Count - 1] == chosen) { i--; continue; }
        plan.stops.Add(chosen);
      }

      // Optional visual checkout stop (adjacent to one checkout lane) once.
      GridCoord checkoutStop;
      if (TryGetCheckoutStop(startCell, out checkoutStop))
      {
        bool alreadyAdded = false;
        for (int i = 0; i < plan.stops.Count; i++)
        {
          if (plan.stops[i] == checkoutStop) { alreadyAdded = true; break; }
        }
        if (!alreadyAdded) plan.stops.Add(checkoutStop);
      }

      // Final exit stop (dynamic path is resolved when this stop is assigned).
      GridCoord exitCell;
      if (TryGetExitCell(out exitCell))
      {
        if (plan.stops.Count == 0 || plan.stops[plan.stops.Count - 1] != exitCell)
          plan.stops.Add(exitCell);
      }
      else
      {
        // Fallback: if no exit, at least leave to a random walkable target or finish.
        if (plan.stops.Count == 0 && _candidateStops.Count > 0)
          plan.stops.Add(_candidateStops[Random.Range(0, _candidateStops.Count)]);
      }

      return plan;
    }

    void CollectBrowseCandidates(GridCoord startCell)
    {
      _candidateStops.Clear();
      if (grid == null) return;

      grid.GetAllPlacedObjects(_placedBuffer);
      for (int i = 0; i < _placedBuffer.Count; i++)
      {
        PlacedObject placed = _placedBuffer[i];
        if (placed == null || placed.Definition == null) continue;
        PlaceableDefinition def = placed.Definition;

        // "Finding products": browse general furniture fixtures (shelves/counters/coolers/etc).
        if (def.category != PlaceableCategory.Furniture) continue;
        if (def.allowedArea != PlaceableArea.General) continue;

        if (TryGetBrowseCellNear(placed, out GridCoord browseCell))
        {
          if (browseCell != startCell) _candidateStops.Add(browseCell);
        }
      }

      // Fallback when store is empty: pick some random walkable cells so visuals still move.
      if (_candidateStops.Count == 0)
      {
        int attempts = 40;
        for (int i = 0; i < attempts; i++)
        {
          GridCoord random = new GridCoord(Random.Range(0, grid.Width), Random.Range(0, grid.Depth));
          if (random == startCell) continue;
          if (IsCellWalkable(random)) _candidateStops.Add(random);
        }
      }
    }

    bool TryGetBrowseCellNear(PlacedObject placed, out GridCoord result)
    {
      result = default;
      if (grid == null || placed == null || placed.Definition == null) return false;

      Vector2Int rotated = FootprintUtility.RotatedSize(placed.Definition.Footprint, placed.QuarterTurns);
      GridCoord origin = placed.Origin;

      _adjacentBuffer.Clear();
      // Collect perimeter-adjacent cells (4-neighborhood around footprint).
      for (int x = 0; x < rotated.x; x++)
      {
        for (int z = 0; z < rotated.y; z++)
        {
          GridCoord cell = new GridCoord(origin.X + x, origin.Z + z);
          TryAddAdjacent(cell + new GridCoord(1, 0), origin, rotated);
          TryAddAdjacent(cell + new GridCoord(-1, 0), origin, rotated);
          TryAddAdjacent(cell + new GridCoord(0, 1), origin, rotated);
          TryAddAdjacent(cell + new GridCoord(0, -1), origin, rotated);
        }
      }

      if (_adjacentBuffer.Count == 0) return false;
      // Pick a random walkable adjacent cell.
      for (int i = 0; i < _adjacentBuffer.Count; i++)
      {
        int pick = Random.Range(i, _adjacentBuffer.Count);
        GridCoord tmp = _adjacentBuffer[i];
        _adjacentBuffer[i] = _adjacentBuffer[pick];
        _adjacentBuffer[pick] = tmp;

        if (IsCellWalkable(_adjacentBuffer[i]))
        {
          result = _adjacentBuffer[i];
          return true;
        }
      }

      return false;
    }

    void TryAddAdjacent(GridCoord candidate, GridCoord origin, Vector2Int rotated)
    {
      // Skip cells inside the footprint.
      if (candidate.X >= origin.X && candidate.X < origin.X + rotated.x &&
          candidate.Z >= origin.Z && candidate.Z < origin.Z + rotated.y)
        return;

      if (!IsCellWalkable(candidate)) return;
      for (int i = 0; i < _adjacentBuffer.Count; i++)
      {
        if (_adjacentBuffer[i] == candidate) return;
      }
      _adjacentBuffer.Add(candidate);
    }

    bool TryGetCheckoutStop(GridCoord startCell, out GridCoord result)
    {
      result = default;
      if (grid == null) return false;

      grid.GetAllPlacedObjects(_placedBuffer);

      // Pick one checkout lane (register) at random and route to a single adjacent stop.
      List<PlacedObject> checkoutLanes = null;
      for (int i = 0; i < _placedBuffer.Count; i++)
      {
        PlacedObject placed = _placedBuffer[i];
        if (placed == null || placed.Definition == null) continue;
        if (placed.Definition.allowedArea != PlaceableArea.Checkout) continue;
        if (checkoutLanes == null) checkoutLanes = new List<PlacedObject>();
        checkoutLanes.Add(placed);
      }

      if (checkoutLanes == null || checkoutLanes.Count == 0) return false;

      int laneIndex = Random.Range(0, checkoutLanes.Count);
      PlacedObject lane = checkoutLanes[laneIndex];
      if (!TryGetBrowseCellNear(lane, out result)) return false;
      return result != startCell;
    }

    bool TryAssignNextRoute(CustomerWalker walker)
    {
      if (walker == null || grid == null) return false;
      EnsureWallCells();
      if (!_plans.TryGetValue(walker, out TripPlan plan)) return false;

      if (plan.stopIndex >= plan.stops.Count)
      {
        walker.Finish();
        return true;
      }

      GridCoord start = grid.WorldToCoord(walker.transform.position);
      start = ClampToGrid(start);
      if (!IsCellWalkable(start))
      {
        // If current cell became blocked, try nearest walkable neighbor.
        if (!TryFindNearbyWalkable(start, out start))
        {
          walker.Finish();
          return false;
        }
      }

      // Skip unreachable stops until one works.
      while (plan.stopIndex < plan.stops.Count)
      {
        GridCoord goal = plan.stops[plan.stopIndex];
        if (!IsCellWalkable(goal))
        {
          plan.stopIndex++;
          continue;
        }

        if (TryFindPath(start, goal) && TryBuildWaypointsFromCells(_pathCells))
        {
          bool leaving = plan.stopIndex == plan.stops.Count - 1;
          plan.leaving = leaving;
          _plans[walker] = plan;
          walker.SetRoute(_waypoints, leaving);
          return true;
        }

        plan.stopIndex++;
      }

      _plans[walker] = plan;
      walker.Finish();
      return false;
    }

    bool TryBuildWaypointsFromCells(List<GridCoord> cells)
    {
      _waypoints.Clear();
      if (grid == null || cells == null) return false;

      Vector3 prev = Vector3.zero;
      bool hasPrev = false;
      for (int i = 0; i < cells.Count; i++)
      {
        // Never route through blocked/walled/occupied cells.
        if (!IsCellWalkable(cells[i]))
        {
          _waypoints.Clear();
          return false;
        }

        Vector3 wp = CellToWorld(cells[i]);
        if (hasPrev && SegmentBlocked(prev, wp))
        {
          _waypoints.Clear();
          return false;
        }

        _waypoints.Add(wp);
        prev = wp;
        hasPrev = true;
      }

      return _waypoints.Count > 0;
    }

    bool SegmentBlocked(Vector3 from, Vector3 to)
    {
      Vector3 a = from;
      Vector3 b = to;
      a.y = (grid != null ? grid.Origin.y : from.y) + 0.9f;
      b.y = a.y;

      Vector3 delta = b - a;
      float dist = delta.magnitude;
      if (dist <= 0.001f) return false;

      Vector3 dir = delta / dist;
      int hitCount = Physics.SphereCastNonAlloc(a, 0.3f, dir, _sphereHits, dist, ~0, QueryTriggerInteraction.Ignore);
      for (int i = 0; i < hitCount; i++)
      {
        Collider hit = _sphereHits[i].collider;
        if (hit == null) continue;
        if (IsWalkerCollider(hit)) continue;
        if (IsWallObject(hit.transform)) return true;

        // Fallback: solid non-floor obstacle that sits like a wall/barrier.
        if (IsLikelyBlockingObstacle(hit)) return true;
      }

      return false;
    }

    bool IsWalkerCollider(Collider hit)
    {
      if (hit == null) return false;
      if (hit.GetComponentInParent<CustomerWalker>() != null) return true;
      return false;
    }

    bool IsLikelyBlockingObstacle(Collider hit)
    {
      if (hit == null) return false;
      if (hit.isTrigger) return false;

      string n = hit.name.ToLowerInvariant();
      if (n.Contains("shopcell") || n.Contains("floor") || n.Contains("ground")) return false;

      // Placed products/furniture are already represented as occupied grid cells.
      if (hit.GetComponentInParent<PlacedObject>() != null) return false;

      Bounds b = hit.bounds;
      if (b.size.y < 0.75f) return false;

      // Treat tall thin/medium static colliders as blocking obstacles for cosmetic paths.
      // This catches walls that don't carry a "wall" name.
      float footprint = Mathf.Max(b.size.x, b.size.z);
      float thickness = Mathf.Min(b.size.x, b.size.z);
      if (thickness <= 2.5f && footprint >= 0.5f) return true;

      return false;
    }

    Vector3 CellToWorld(GridCoord cell)
    {
      Vector3 pos = grid.CoordToWorldCenter(cell);
      pos.y = grid.Origin.y + walkerHeightOffset;
      return pos;
    }

    void PositionWalkerAtCell(CustomerWalker walker, GridCoord cell)
    {
      if (walker == null || grid == null) return;
      walker.transform.position = CellToWorld(cell);
      walker.transform.rotation = Quaternion.identity;
    }

    bool TryGetEntranceCell(out GridCoord cell)
    {
      if (entrancePoint != null) return TryGetPointCell(entrancePoint.position, out cell);

      Vector3 world;
      if (TryGetNamedCellDoorWorld(entranceCellName, true, out world))
        return TryGetPointCell(world, out cell);

      if (useFarEdgeDefaults && grid != null)
      {
        // Spawn: far negative X axis, far negative Z axis (min corner edge).
        cell = FindWalkableOnCornerEdge(preferMinX: true, preferMinZ: true);
        return IsCellWalkable(cell);
      }

      cell = FindFirstWalkable(new GridCoord(1, 1), 20);
      return grid != null && IsCellWalkable(cell);
    }

    bool TryGetExitCell(out GridCoord cell)
    {
      if (exitPoint != null) return TryGetPointCell(exitPoint.position, out cell);

      Vector3 world;
      if (TryGetNamedCellDoorWorld(exitCellName, false, out world))
        return TryGetPointCell(world, out cell);

      if (useFarEdgeDefaults && grid != null)
      {
        // Despawn: far negative X axis, far positive Z axis.
        cell = FindWalkableOnCornerEdge(preferMinX: true, preferMinZ: false);
        return IsCellWalkable(cell);
      }

      cell = FindFirstWalkable(new GridCoord(grid != null ? grid.Width / 2 : 0, 0), 30);
      return grid != null && IsCellWalkable(cell);
    }

    GridCoord FindWalkableOnCornerEdge(bool preferMinX, bool preferMinZ)
    {
      if (grid == null) return default;

      int xStart = preferMinX ? 0 : grid.Width - 1;
      int xEnd = preferMinX ? grid.Width - 1 : 0;
      int xStep = preferMinX ? 1 : -1;
      int zStart = preferMinZ ? 0 : grid.Depth - 1;
      int zEnd = preferMinZ ? grid.Depth - 1 : 0;
      int zStep = preferMinZ ? 1 : -1;

      // Prefer exact corner edge, then expand inward until a walkable cell is found.
      int maxRadius = Mathf.Max(grid.Width, grid.Depth);
      for (int r = 0; r < maxRadius; r++)
      {
        for (int dz = 0; dz <= r; dz++)
        {
          int dx = r - dz;
          int x = xStart + dx * xStep;
          int z = zStart + dz * zStep;
          if (x < 0 || x >= grid.Width || z < 0 || z >= grid.Depth) continue;
          GridCoord c = new GridCoord(x, z);
          if (IsCellWalkable(c)) return c;
        }
      }

      // Fallback scan.
      for (int z = preferMinZ ? 0 : grid.Depth - 1; preferMinZ ? z < grid.Depth : z >= 0; z += zStep)
      {
        for (int x = preferMinX ? 0 : grid.Width - 1; preferMinX ? x < grid.Width : x >= 0; x += xStep)
        {
          GridCoord c = new GridCoord(x, z);
          if (IsCellWalkable(c)) return c;
        }
      }

      return new GridCoord(Mathf.Clamp(xStart, 0, grid.Width - 1), Mathf.Clamp(zStart, 0, grid.Depth - 1));
    }

    bool TryGetNamedCellDoorWorld(string cellName, bool positiveZ, out Vector3 world)
    {
      world = default;
      if (string.IsNullOrEmpty(cellName)) return false;

      GameObject go = GameObject.Find(cellName);
      if (go == null) return false;

      // Use renderer bounds when available (ShopCell is a scaled cube); fallback to transform.
      Bounds bounds;
      Renderer renderer = go.GetComponentInChildren<Renderer>();
      if (renderer != null) bounds = renderer.bounds;
      else bounds = new Bounds(go.transform.position, new Vector3(1f, 0f, 1f));

      float y = grid != null ? grid.Origin.y : bounds.max.y;
      float zFace = positiveZ ? bounds.max.z : bounds.min.z;
      float margin = positiveZ ? Mathf.Abs(doorMargin) : -Mathf.Abs(doorMargin);
      world = new Vector3(bounds.center.x, y, zFace + margin);
      return true;
    }

    bool TryGetPointCell(Vector3 world, out GridCoord cell)
    {
      cell = grid != null ? grid.WorldToCoord(world) : default;
      cell = ClampToGrid(cell);
      if (grid != null && IsCellWalkable(cell)) return true;
      return TryFindNearbyWalkable(cell, out cell);
    }

    GridCoord FindFirstWalkable(GridCoord preferred, int radius)
    {
      if (grid == null) return preferred;
      preferred = ClampToGrid(preferred);
      if (IsCellWalkable(preferred)) return preferred;
      for (int r = 1; r <= radius; r++)
      {
        for (int x = -r; x <= r; x++)
        {
          for (int z = -r; z <= r; z++)
          {
            if (Mathf.Abs(x) != r && Mathf.Abs(z) != r) continue;
            GridCoord c = new GridCoord(preferred.X + x, preferred.Z + z);
            if (!grid.IsInside(c)) continue;
            if (IsCellWalkable(c)) return c;
          }
        }
      }

      // Last resort: scan grid.
      for (int z = 0; z < grid.Depth; z++)
      {
        for (int x = 0; x < grid.Width; x++)
        {
          GridCoord c = new GridCoord(x, z);
          if (IsCellWalkable(c)) return c;
        }
      }
      return preferred;
    }

    bool TryFindNearbyWalkable(GridCoord origin, out GridCoord result)
    {
      result = origin;
      if (grid == null) return false;
      if (IsCellWalkable(origin)) { result = origin; return true; }
      for (int r = 1; r <= 6; r++)
      {
        for (int x = -r; x <= r; x++)
        {
          for (int z = -r; z <= r; z++)
          {
            GridCoord c = new GridCoord(origin.X + x, origin.Z + z);
            if (IsCellWalkable(c))
            {
              result = c;
              return true;
            }
          }
        }
      }
      return false;
    }

    GridCoord ClampToGrid(GridCoord cell)
    {
      if (grid == null) return cell;
      int x = Mathf.Clamp(cell.X, 0, Mathf.Max(0, grid.Width - 1));
      int z = Mathf.Clamp(cell.Z, 0, Mathf.Max(0, grid.Depth - 1));
      return new GridCoord(x, z);
    }

    bool IsWalkerTargetStillWalkable(CustomerWalker walker)
    {
      if (walker == null || grid == null) return false;
      Vector3 target;
      if (!walker.TryGetCurrentTarget(out target)) return true;
      GridCoord cell = grid.WorldToCoord(target);
      cell = ClampToGrid(cell);
      return IsCellWalkable(cell);
    }

    void EnsureWallCells()
    {
      // Built flag is separate from the cell count: a scene with zero wall
      // cells must not rebuild (full-scene scan) on every query.
      if (!_wallCellsDirty && _wallCellsBuilt) return;
      RebuildWallCells();
    }

    void RebuildWallCells()
    {
      _blockedWallCells.Clear();
      _wallCellsDirty = false;
      _wallCellsBuilt = true;
      _walkableCacheDirty = true;
      if (grid == null) return;

      // Mark grid cells overlapped by scene wall/barrier colliders and wall meshes as non-walkable.
      // This prevents cosmetic paths from crossing through solid store walls.
      Collider[] colliders = FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None);
      for (int i = 0; i < colliders.Length; i++)
      {
        Collider col = colliders[i];
        if (col == null || !col.enabled || col.isTrigger) continue;
        if (!IsWallObject(col.transform)) continue;
        MarkBoundsAsBlocked(col.bounds);
      }

      // Some visual walls may not have colliders; use renderer bounds for named wall objects.
      Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
      for (int i = 0; i < renderers.Length; i++)
      {
        Renderer r = renderers[i];
        if (r == null || !r.enabled) continue;
        if (!IsWallObject(r.transform)) continue;
        MarkBoundsAsBlocked(r.bounds);
      }
    }

    void MarkBoundsAsBlocked(Bounds b)
    {
      if (grid == null) return;
      // Ignore floor/large flat surfaces; walls/barriers have some height.
      if (b.size.y < 0.5f) return;
      // Ignore huge ground-like meshes.
      if (b.size.x > grid.Width * grid.CellSize * 0.9f && b.size.z > grid.Depth * grid.CellSize * 0.9f) return;

      // Inflate by a small margin so walkers (capsule radius) don't clip walls.
      float pad = 0.45f;
      int minX = WorldToCellX(b.min.x - pad);
      int maxX = WorldToCellX(b.max.x + pad);
      int minZ = WorldToCellZ(b.min.z - pad);
      int maxZ = WorldToCellZ(b.max.z + pad);

      minX = Mathf.Clamp(minX, 0, grid.Width - 1);
      maxX = Mathf.Clamp(maxX, 0, grid.Width - 1);
      minZ = Mathf.Clamp(minZ, 0, grid.Depth - 1);
      maxZ = Mathf.Clamp(maxZ, 0, grid.Depth - 1);

      for (int x = minX; x <= maxX; x++)
      {
        for (int z = minZ; z <= maxZ; z++)
        {
          // Block if wall bounds intersect this cell's square (XZ), with padding.
          float cellMinX = grid.Origin.x + x * grid.CellSize;
          float cellMaxX = cellMinX + grid.CellSize;
          float cellMinZ = grid.Origin.z + z * grid.CellSize;
          float cellMaxZ = cellMinZ + grid.CellSize;

          bool intersects =
            b.max.x + pad > cellMinX && b.min.x - pad < cellMaxX &&
            b.max.z + pad > cellMinZ && b.min.z - pad < cellMaxZ;
          if (intersects)
          {
            _blockedWallCells.Add(z * grid.Width + x);
          }
        }
      }
    }

    bool IsWallObject(Transform t)
    {
      while (t != null)
      {
        string n = t.name.ToLowerInvariant();
        if (ContainsWallKeyword(n)) return true;
        // Common scene roots/groups for structural walls.
        if (n == "outerwalls" || n == "sectionwalls") return true;
        t = t.parent;
      }
      return false;
    }

    static bool ContainsWallKeyword(string n)
    {
      if (string.IsNullOrEmpty(n)) return false;
      return n.Contains("wall") || n.Contains("barrier") || n.Contains("fence") || n.Contains("doorframe") || n.Contains("gate");
    }

    int WorldToCellX(float worldX)
    {
      return Mathf.FloorToInt((worldX - grid.Origin.x) / grid.CellSize);
    }

    int WorldToCellZ(float worldZ)
    {
      return Mathf.FloorToInt((worldZ - grid.Origin.z) / grid.CellSize);
    }

    void EnsureWalkableCache()
    {
      if (grid == null) return;
      int cellCount = grid.Width * grid.Depth;
      if (!_walkableCacheDirty && _walkableCache != null && _walkableCache.Length >= cellCount) return;

      EnsureWallCells();
      if (_walkableCache == null || _walkableCache.Length < cellCount)
        _walkableCache = new bool[cellCount];

      _walkableCacheDirty = false;
      for (int z = 0; z < grid.Depth; z++)
      {
        for (int x = 0; x < grid.Width; x++)
        {
          GridCoord cell = new GridCoord(x, z);
          _walkableCache[z * grid.Width + x] = CustomerPathPlanner.IsWalkable(grid, cell, _blockedWallCells);
        }
      }
    }

    bool IsCellWalkable(GridCoord cell)
    {
      if (grid == null) return false;
      if (cell.X < 0 || cell.Z < 0 || cell.X >= grid.Width || cell.Z >= grid.Depth) return false;
      EnsureWalkableCache();
      return _walkableCache[cell.Z * grid.Width + cell.X];
    }

    bool TryFindPath(GridCoord start, GridCoord goal)
    {
      EnsureWallCells();
      if (grid != null)
      {
        int cellCount = grid.Width * grid.Depth;
        if (_pathCameFrom == null || _pathCameFrom.Length < cellCount) _pathCameFrom = new int[cellCount];
        if (_pathVisited == null || _pathVisited.Length < cellCount) _pathVisited = new bool[cellCount];
      }
      return CustomerPathPlanner.TryFindPath(grid, start, goal, _pathCells, _blockedWallCells, CanTraverse, 0, _pathCameFrom, _pathVisited, _pathQueue);
    }

    bool CanTraverse(GridCoord from, GridCoord to)
    {
      // Prevent diagonal corner-cutting through walls by only moving cardinally (already)
      // and also rejecting moves where either side would cross a blocked edge in narrow gaps.
      // For cardinal moves, ensure destination is walkable and the movement segment doesn't pass through a wall cell.
      if (!IsCellWalkable(to)) return false;

      // If moving along X or Z, also block when adjacent orthogonal cells form a tight blocked corner.
      // This helps when wall bounds are slightly offset from cell centers.
      int dx = to.X - from.X;
      int dz = to.Z - from.Z;
      if (Mathf.Abs(dx) + Mathf.Abs(dz) != 1) return false;

      // Check the two flank cells around the edge for "pinched" corners.
      GridCoord flankA;
      GridCoord flankB;
      if (dx != 0)
      {
        flankA = new GridCoord(from.X, from.Z + 1);
        flankB = new GridCoord(from.X, from.Z - 1);
      }
      else
      {
        flankA = new GridCoord(from.X + 1, from.Z);
        flankB = new GridCoord(from.X - 1, from.Z);
      }

      // Don't traverse if source became invalid (shouldn't happen) or destination blocked.
      if (!IsCellWalkable(from)) return false;

      // If both flanks are blocked, this is likely a wall seam; disallow.
      bool aBlocked = !IsInsideGrid(flankA) || !IsCellWalkable(flankA);
      bool bBlocked = !IsInsideGrid(flankB) || !IsCellWalkable(flankB);
      if (aBlocked && bBlocked) return false;

      return true;
    }

    bool IsInsideGrid(GridCoord cell)
    {
      return grid != null && cell.X >= 0 && cell.Z >= 0 && cell.X < grid.Width && cell.Z < grid.Depth;
    }

    void RepathActiveWalkers()
    {
      for (int i = _active.Count - 1; i >= 0; i--)
      {
        CustomerWalker walker = _active[i];
        if (walker == null) continue;
        if (walker.State == CustomerWalker.WalkerState.Browsing) continue;
        if (!TryAssignNextRoute(walker))
        {
          RecycleWalkerAt(i);
        }
      }
    }

    internal void OnWalkerReachedDestination(CustomerWalker walker)
    {
      if (walker == null) return;
      if (!_plans.TryGetValue(walker, out TripPlan plan))
      {
        walker.Finish();
        return;
      }

      if (plan.stopIndex >= plan.stops.Count)
      {
        walker.Finish();
        return;
      }

      bool wasLast = plan.stopIndex >= plan.stops.Count - 1;
      if (wasLast)
      {
        walker.Finish();
        return;
      }

      // Pause at intermediate stops (product browse / single checkout lane), then continue on a dynamic path.
      plan.stopIndex++;
      _plans[walker] = plan;
      float browse = Random.Range(Mathf.Min(browseSecondsMin, browseSecondsMax), Mathf.Max(browseSecondsMin, browseSecondsMax));
      walker.BeginBrowse(browse);
    }

    internal void OnWalkerFinishedBrowse(CustomerWalker walker)
    {
      if (walker == null) return;
      if (!TryAssignNextRoute(walker))
      {
        RecycleWalker(walker);
      }
    }

    internal void OnWalkerStuck(CustomerWalker walker)
    {
      if (walker == null) return;
      // Repath once; if that fails, retire the cosmetic walker.
      if (!TryAssignNextRoute(walker))
      {
        RecycleWalker(walker);
      }
    }

    void OnDayEnding(int finishedDay)
    {
      ClearAll();
    }

    void SubscribeToGrid()
    {
      if (_subscribedToGrid || grid == null) return;
      grid.ObjectPlaced += OnGridChanged;
      grid.ObjectRemoved += OnGridChanged;
      _subscribedToGrid = true;
    }

    void UnsubscribeFromGrid()
    {
      if (!_subscribedToGrid || grid == null) return;
      grid.ObjectPlaced -= OnGridChanged;
      grid.ObjectRemoved -= OnGridChanged;
      _subscribedToGrid = false;
    }

    void OnGridChanged(PlacedObject placed)
    {
      _layoutDirty = true;
      _wallCellsDirty = true;
      _walkableCacheDirty = true;
    }

    CustomerWalker GetWalker()
    {
      CustomerWalker walker = null;
      while (_pool.Count > 0 && walker == null)
      {
        int last = _pool.Count - 1;
        walker = _pool[last];
        _pool.RemoveAt(last);
      }

      if (walker == null)
      {
        GameObject go = Instantiate(personPrefab, transform);
        go.name = personPrefab.name + "_Cosmetic";
        walker = go.GetComponent<CustomerWalker>();
        if (walker == null) walker = go.AddComponent<CustomerWalker>();
      }

      walker.gameObject.SetActive(true);
      return walker;
    }

    void RecycleWalker(CustomerWalker walker)
    {
      int index = _active.IndexOf(walker);
      if (index >= 0) RecycleWalkerAt(index);
      else
      {
        if (walker == null) return;
        _plans.Remove(walker);
        walker.gameObject.SetActive(false);
        _pool.Add(walker);
      }
    }

    void RecycleWalkerAt(int index)
    {
      if (index < 0 || index >= _active.Count) return;
      CustomerWalker walker = _active[index];
      _active.RemoveAt(index);
      if (walker == null) return;
      _plans.Remove(walker);
      walker.Finish();
      walker.gameObject.SetActive(false);
      _pool.Add(walker);
    }

    public void ClearAll()
    {
      for (int i = _active.Count - 1; i >= 0; i--)
      {
        RecycleWalkerAt(i);
      }
      _active.Clear();
      _plans.Clear();
      _spawnTimer = 0f;
      _layoutDirty = false;
      _wallCellsDirty = true;
      _walkableCacheDirty = true;
    }
  }
}
