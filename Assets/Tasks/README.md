# Task Sets (JSON)

`StarterTasks.json` is loaded by `TaskManager` as a `TextAsset` (WebGL-safe, no runtime file I/O).

The task UI shows **one active set at a time**. When every task in the active set is complete, the next set becomes active automatically. The HUD heading uses the active set's `title`.

## File format

```json
{
  "sets": [
    {
      "id": "tutorial",
      "title": "Tutorial",
      "tasks": [
        {
          "id": "unique_task_id",
          "type": "UnlockSection",
          "target": "Butcher",
          "title": "Shown in HUD",
          "description": "Shown in HUD",
          "reward": 100
        }
      ]
    }
  ]
}
```

Legacy flat format is also supported:

```json
{ "tasks": [ ... ] }
```

(A flat list is treated as one implicit set.)

## Task fields

- `id` (string, required): unique save key. Keep stable once used; completed IDs are saved.
- `type` (string, required): completion condition type.
- `target` (string): condition target (meaning depends on `type`).
- `level` (int, optional): numeric target for level/count conditions.
- `title` (string): HUD title.
- `description` (string): HUD description.
- `reward` (int): money granted once when the task first completes.

## Supported condition types

### `UnlockSection` (alias: `BuySection`)
Completes when a store section is unlocked.

- `target`: `StoreSectionType` name: `General`, `Storage`, `Butcher`, `Bakery`, `Deli`, `Checkout`, `Alcohol`

Example:
```json
{ "id": "buy_butcher", "type": "UnlockSection", "target": "Butcher", "title": "Open the Butcher", "description": "...", "reward": 150 }
```

### `FixedUpgradeLevel`
Completes when a fixed upgrade reaches a level.

- `target`: fixed upgrade key
- `level`: required level (default 1, clamped to profile max)

Known fixed upgrade keys:
- Equipment: `butcher_equipment`, `bakery_equipment`, `deli_equipment`
- Storage: `butcher_storage`, `bakery_storage`, `deli_storage`, `alcohol_storage`, `storage_shelf_<n>`
- Lanes/zones: `checkout_lane_<n>`, `loading_zone_<n>` (index-based)

Example:
```json
{ "id": "butcher_equip_2", "type": "FixedUpgradeLevel", "target": "butcher_equipment", "level": 2, "title": "Upgrade Butcher", "description": "...", "reward": 100 }
```

### `DayReached`
Completes when current day is >= `level`.

```json
{ "id": "day_3", "type": "DayReached", "level": 3, "title": "Reach Day 3", "description": "...", "reward": 50 }
```

### `Never`
Never completes (use for the final open-ended task).

```json
{ "id": "last_as_long_as_you_can", "type": "Never", "title": "Last as long as you can", "description": "Keep your supermarket running as long as possible.", "reward": 0 }
```

## Notes

- Add/remove tasks by editing `Assets/Tasks/StarterTasks.json`. Unity will reload the TextAsset.
- Keep task IDs unique and stable. Duplicate/unknown-type tasks are skipped with a warning.
- Task set progression is based on completed task IDs in the save. Reordering sets/tasks is safe if IDs stay the same.
- The final "last as long as you can" task is intentionally `Never`.
