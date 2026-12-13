# Tutorial System Implementation Plan (Supermarket Startup)

## Confirmed decisions

- **1A – Camera:** Expose meaningful camera-activity signals (moved / zoomed thresholds) in `CameraMovement`. The tutorial teaches **move + zoom** using actual bindings.
- **2A – Storage:** Map the tutorial to the existing mechanic: **Store > Upgrades > Storage > Storage Shelves Upgrade** increases backroom/general storage capacity (`Inventory.StorageCapacity`, driven by `UpgradeSystem.StorageShelfProfile` / `UpgradeSystem.StorageShelfKeyPrefix + "0"`). Completion is a real capacity/level increase.
- **3A – Old saves:** Bump save data to **v6**. Accept v3–v6. v3–v5 loads migrate with tutorials enabled, but tutorials already satisfied by progression are auto-completed (no veteran-save spam). New games start with tutorials eligible.
- **4A – Alcohol:** One resumable tutorial with checkpoints across the real 2-stage, day-based license flow (`NotStarted -> Stage1Pending -> Stage1Approved/NotStarted -> Stage2Pending -> Approved/NotStarted`).
- **5A – Settings:** Persist `tutorialsEnabled` and support Skip now; defer replay/settings UI.

## Constraints

- Target current project/editor: **Unity 6000.3.28f1** (`ProjectSettings/ProjectVersion.txt`), WebGL-safe only. Do **not** upgrade Unity/packages.
- Runtime code in `Assets/__Scripts/`; tests in `Assets/Tests/EditMode/`; authored uGUI prefabs in `Assets/_Prefabs/UI/`; preserve `.meta` files.
- No blocking I/O, no threads, no non-WebGL APIs. Reuse existing Input System, EventSystem, and `PlayerPrefs` save flow.
- Tutorial system observes gameplay only; it must not own wages, storage, production, license timing, or day progression.

## New architecture (additive)

Create `Assets/__Scripts/Tutorial/` (namespace `Supermarket.Tutorial`):

- `TutorialManager.cs` (`MonoBehaviour`) – Registers definitions, evaluates triggers, owns one active tutorial + priority queue (FIFO within same priority), handles step advance/complete/skip, uses idempotent event handling, imports/exports runtime state, and emits `Changed` for save.
- `TutorialDefinition.cs` (`ScriptableObject`, `CreateAssetMenu(menuName="Supermarket/Tutorial/Tutorial Definition")`) – Stable `tutorialId`, display name, trigger type, priority, `canSkip`, `canReplay` (future), ordered steps.
- `TutorialStep.cs` (serializable) – `stepId`, body text, optional `targetKey`, target kind (`None/UI/World`), completion mode (`ManualContinue` or event key), optional input-prompt key/text, show-next/auto-advance flags.
- `TutorialRuntimeState.cs` (serializable DTO) – `tutorialsEnabled=true`, `completedIds`, `skippedIds`, `activeId`, `activeStepIndex`, and small flags/counters (e.g. camera thresholds satisfied) needed for resume.
- `TutorialTargetRegistry.cs` – Resolves stable target keys to runtime `RectTransform`/`Transform`; supports lazy rebinding because HUD/BuildMenu prefabs are instantiated at runtime.
- `TutorialOverlayView.cs` (serialized prefab refs) + `TutorialUIController.cs` (presentation only) – Title/body/step counter/Continue/Skip, optional highlight rect/pointer, show/hide.
- `TutorialIds.cs` / small enums – Stable tutorial IDs and completion keys.

Create content/assets:

- `Assets/_ScriptableObjects/Tutorials/` – 5 `TutorialDefinition` assets.
- `Assets/_Prefabs/UI/TutorialOverlay.prefab` – Authored uGUI overlay (separate canvas, sorting above HUD/modal content as needed, raycast-safe). Create missing only; do not overwrite.
- `Assets/__Scripts/Editor/TutorialSetup.cs` (or extend `FinalGameSetup`/`AuthoredUICreator`) – Create missing folder/assets/prefab, add/wire `TutorialManager` + `TutorialTargetRegistry` on `GameSystems`, assign definitions/references. No overwrite of existing HUD prefab.

## Save/load (v6)

- `GameSaveData`: add `public TutorialRuntimeState tutorial = new TutorialRuntimeState();`; bump `version` to `6`.
- `GameSave.Load()`: accept `version == 3 || 4 || 5 || 6`; normalize null lists/state; if version < 6 set default tutorial state then run migration pass.
- `GameManager.CollectSave()`: export `tutorial = tutorialManager.ExportState()`.
- `GameManager.ApplySave()`: restore tutorial state, then call `tutorialManager.EvaluateInitialTriggers()` after systems are initialized.
- Migration (v<=5, recommended): tutorials enabled, but auto-complete where evidence exists:
  - `tutorial.storage`: storage shelf level > 1 or `Inventory.StorageCapacity` above baseline.
  - `tutorial.employees`: employee count sum > 0 (or equivalent evidence of staffing already used).
  - `tutorial.production`: any Butcher/Bakery/Deli unlocked, or finished-goods/capacity evidence exists.
  - `tutorial.alcohol`: license stage not `NotStarted` or alcohol section unlocked/approved.
  - `tutorial.camera`: for veteran saves (day > 1 or meaningful prior progression) mark complete to avoid retroactive spam; for brand-new games leave eligible.
- `TutorialManager.Changed += SaveSoon`; also save on skip/complete/step advance through the normal save path.

## Gameplay integrations (minimal hooks)

### Core wiring

- `Assets/__Scripts/Core/GameManager.cs`: add `TutorialManager tutorial`; resolve in `Resolve()`; initialize after save load/new-game starter state; subscribe to `Changed`; include in collect/apply; block or queue triggers around `IsGameOver` and day-report pending state.
- `Assets/__Scripts/Core/GameSave.cs`: version/migration/defaulting as above.

### Camera (1A)

- `Assets/__Scripts/CameraMovement.cs`:
  - Track meaningful thresholds (accumulated move distance and accumulated zoom delta) and raise one-shot/edge signals or expose state polled by `TutorialManager` at low frequency. No per-frame UI churn.
  - Keep existing movement/zoom behavior and WebGL/Input System compatibility.

### Inventory / general storage (2A)

- `Assets/__Scripts/UI/HUDController.cs`: register target keys for Store button, Upgrades tab, Storage section rows (`Storage Shelves Upgrade` row / buy button). Notify tutorial on `OpenStore()`, `ShowPanel(...)`, and when the storage upgrade row is shown.
- `Assets/__Scripts/Store/UpgradeSystem.cs`: emit a small `FixedUpgradePurchased(string key, int newLevel)` event or let manager observe `Changed` plus `GetLevel(UpgradeSystem.StorageShelfKeyPrefix + "0")` / `Inventory.StorageCapacity` delta.
- `Assets/__Scripts/Products/Inventory.cs`: existing `Changed` is enough for capacity refresh; tutorial reads `StorageCapacity` for display.
- Tutorial flow:
  1. Open Store (manual/auto on store opened).
  2. Open Upgrades / Storage (highlight tab/section).
  3. Explain that Storage Shelves Upgrade increases General storage capacity (show current capacity value).
  4. Complete when storage shelf level/capacity increases.
  5. Confirmation step shows updated capacity. Pre-upgraded baseline => auto-satisfy step 4.

### Employees

- `Assets/__Scripts/UI/HUDController.cs`: register Employees tab/rows/wage labels targets; notify on Employees panel shown.
- `Assets/__Scripts/Employees/EmployeeManager.cs`: optional `EmployeeHired(EmployeeRole role)` event, or tutorial observes `CountsChanged` and count delta.
- Tutorial flow:
  1. Open Store > Employees.
  2. Explain roles/hiring.
  3. Highlight daily wage / total daily wages (actual `EmployeeConfig` values).
  4. Explain salaries are deducted automatically at end of each day (`Economy.ChargeWages` during day-end flow) — no “deducted on hire”.
  5. Complete on acknowledgement after viewing employees panel (and/or first hire); migration marks complete for saves with existing staff.

### Section production & raw materials

- `Assets/__Scripts/Store/SectionManager.cs`: existing `Changed`/unlock state sufficient; optionally emit unlock event for clarity.
- `Assets/__Scripts/UI/HUDController.cs`: targets for Butcher/Bakery/Deli section rows in Upgrades.
- `Assets/__Scripts/Products/Inventory.cs`: existing production/stock counts used for factual copy; no ownership change.
- Tutorial flow (trigger on first Butcher/Bakery/Deli unlock or relevant upgrades context):
  1. Intro: sections produce finished goods.
  2. Raw ingredients required (from catalog recipes/`inputProductId`) and stored in Storage/backroom; not sold on retail shelves.
  3. Production needs staffed section and available ingredients; finished goods capped by section storage capacity (`UpgradeSystem.SectionStorageCapacity` / `Inventory.FinishedCapacity`).
  4. Complete when player views relevant section/requirements context (acknowledged). Migration completes if section already unlocked/production evidence exists.

### Alcohol license (4A)

- `Assets/__Scripts/Progression/LiquorLicense.cs`: add lightweight events (`StageChanged`, `FiledStage1`, `FiledStage2`, `Approved`, or a single `Changed`) fired by existing methods; keep all day/timing logic unchanged.
- `Assets/__Scripts/UI/HUDController.cs`: targets for alcohol rows/license status/stage buttons.
- Tutorial flow (single resumable tutorial):
  1. Trigger when Alcohol area/license UI becomes relevant.
  2. Explain license required; show stage 1 cost/days from `GameConfig`.
  3. On stage 1 filed (`Stage1Pending`): show processing + due day / remaining in-game days (from `LiquorLicense`), note day-based progression.
  4. On `Stage1Approved`: explain final paperwork (stage 2 cost/risk/fail-reset rule).
  5. On `Stage2Pending`: show processing/due day.
  6. Complete on `Approved`; final message points to buying/opening Alcohol section if still locked.
  - Fail/reset (`NotStarted` after fail): tutorial remains active/resumable and explains current state based on actual `Stage`.

## UI/UX details

- Overlay prefab contents: dim-optional panel (non-blocking default), title, body, `Step X/Y`, `Continue`, `Skip Tutorial` (only when allowed), optional pointer/highlight image.
- Position: default top-center/top-left card that avoids bottom-left Store and bottom-right Build controls; allow per-step anchor.
- Minimize/restore: the card's top-right `V` button collapses it to a single title row and swaps to a `/\\` restore button. `TutorialUIController.SetMinimized` captures the prefab-authored card size, shrinks only the card height keeping the card's **bottom edge** fixed (so the collapsed row sits at the bottom of where the expanded card was, not at its top), and hides body/step/prompt/action buttons. The title keeps updating while collapsed, so the row always names the active tutorial. `Hide()` restores the expanded layout for the next tutorial.
- Placement source: the prefab's **`Window` card RectTransform** is authoritative. The prefab root is a screen-space overlay `Canvas` whose RectTransform Unity drives every frame, so moving the root never sticks. `TutorialUIController` captures `TutorialOverlayView.CapturePlacement()` from the prefab and applies it to the spawned clone; a scene-authored `TutorialOverlayView` (assigned or found in the scene) is used as-is so its hand-placed transform sticks.
- Authored highlight: `TutorialOverlayView.highlightRect` points at the prefab's `Highlight` image (hidden at rest) so `SetTarget` can frame UI targets.
- Coexistence rules:
  - Hidden/queued while `GameOver` active or day-summary modal active.
  - Can coexist with Store modal; highlight targets inside modal.
  - Does not consume world clicks except its own buttons.
- Prompts use real bindings: move `W/A/S/D` or arrows/gamepad stick, zoom mouse wheel.
- Accessibility: concise text, high contrast, no color-only meaning.

## Test plan (EditMode)

Add tests under `Assets/Tests/EditMode/` (e.g. `TutorialManagerTests.cs`, `TutorialSaveMigrationTests.cs`, `TutorialFlowTests.cs`):

- Manager: trigger eligibility, no duplicates, priority queue, manual/skip/complete transitions, idempotent notifications.
- Overlay: prefab card is the placement source, highlight is authored/hidden, and minimize/restore swaps the title row cleanly.
- Save: v5 (missing tutorial) loads defaults; v6 round-trip preserves enabled/completed/skipped/active/step/flags.
- Migration: v5 with storage upgraded / employees hired / section unlocked / license in-progress / veteran day => expected tutorials auto-completed.
- Camera: thresholds require meaningful move and zoom.
- Storage: completes only on storage-shelf level/capacity increase; pre-upgraded state handled.
- Employees: completion via panel/ack path; no hire-immediate-payroll semantics.
- Alcohol: resumes correctly across `Stage1Pending/Stage1Approved/Stage2Pending/Approved` and fail-reset to `NotStarted`.

## Verification (before done)

1. C# compiles cleanly; check Unity Console / `read_console`.
2. `Supermarket.Tests.EditMode` passes (including new tutorial tests).
3. Manual Editor smoke: new game tutorial flow, skip, save/load mid-tutorial, old-save migration, day-summary/game-over coexistence, build/store modal coexistence.
4. WebGL build smoke via `Tools > Supermarket > Build/WebGL` when feasible; verify in browser.

## Implementation slices

1. **Data + manager core** – Tutorial scripts/IDs/runtime state/queue/state machine + unit tests.
2. **Save v6 + migration + GameManager wiring** – Collect/apply/changed/save hooks + migration tests.
3. **Overlay prefab + view/controller + target registry** – Authored prefab, HUD/build target registration, modal coexistence rules.
4. **Camera + storage tutorials** – `CameraMovement` activity signals for move/zoom; storage upgrade tutorial wired to `Inventory.StorageCapacity`.
5. **Employee + production tutorials** – HUD/employee/section hooks and copy aligned to real mechanics.
6. **Alcohol tutorial** – License events/checkpoints/resume/fail-reset handling.
7. **Setup/polish/QA** – Editor setup wiring, definition assets, full EditMode run, console/WebGL smoke.
