---
goal: Keep the Build View flyout open while an overlay-initiated item filter apply is pending
date_created: 2026-12-24
status: Planned
---

# Keep the Build View open while applying a filter

## Outcome and scope

Suppress automatic flyout dismissal from the time the open Build View accepts an action that applies a filter until that operation finishes. Keep the existing editor navigation, command dispatch, and game-session lifecycle. The changes belong in the Build View and Build Details ViewModels. [Approved specification](../spec/spec-build-overlay-filter-apply.md)

## Phase 1. Track overlay-initiated applies

| Task | Change | Depends on | Coverage | Verification |
| --- | --- | --- | --- | --- |
| TASK-001 | In [BuildViewModel.cs](../src/PoeLurker.UI/ViewModels/BuildViewModel.cs), add a private pending-operation count and a private begin method that returns a completion scope for an active, open overlay. Use one increment and one release per scope, with thread-safe counter access for the mouse-hook callback. Release only the count on the owning instance. A completion never writes `IsOpen`. | | REQ-001, REQ-003, REQ-004 | Hold two scopes and release one. Suppression remains active until the second releases. A late completion after teardown has no effect on a new overlay instance. |
| TASK-002 | Supply the begin callback to [BuildDetailsViewModel.cs](../src/PoeLurker.UI/ViewModels/BuildDetailsViewModel.cs) through `CreateBuildDetails`. Start tracking when a valid action is accepted and release in `finally` after its awaited work. Cover `ApplyAdditionalFilter` and its **Ctrl+S** shortcut, **Back** when it saves pending changes, and immediate filter settings such as base filter and style. For the debounced unique threshold, cover the delay through save and release on cancellation. Route each path through its existing save once, with one scope per operation, and preserve player and operation-version checks, the failure message, and editor navigation. | TASK-001 | REQ-001, REQ-002, REQ-003 | Trace **Apply**, **Ctrl+S**, **Back**, immediate settings, and rapid threshold edits through their current entry points. Verify scope release after a successful save, failed save, canceled delay, and save with in-game apply disabled. |
| TASK-003 | In [BuildViewModel.cs](../src/PoeLurker.UI/ViewModels/BuildViewModel.cs), use the same scope when a user-driven build selection or guide variant triggers `ApplyFilterIfChanged` from the open overlay. Carry the origin through `UpdateBuildDetailsAndFilter`, which also handles watched build refreshes. Character changes, watched file refreshes, and background filter maintenance continue through their existing automatic paths. | TASK-001 | REQ-001, REQ-004 | Trace an explicit build selection and a watched refresh to confirm that only the user action acquires a scope. Verify one service call when a filter change is needed. |

**Exit check.** Every overlay-initiated operation holds a scope for its pending work. Success, failure, cancellation, and skipped command paths release it.

## Phase 2. Guard automatic dismissal

| Task | Change | Depends on | Coverage | Verification |
| --- | --- | --- | --- | --- |
| TASK-004 | In `BuildViewModel.MouseLurker_MouseLeftButtonUp`, discard the event at receipt when an apply is pending. Check the count again on the existing WPF dispatcher before the current pinned and hit-test checks. This covers work that starts before the dispatched callback runs and prevents a release received during an apply from closing the flyout after completion. Keep the guard local to automatic dismissal so the explicit toggle, foreground visibility, and teardown can run during an apply. | TASK-001, TASK-002, TASK-003 | REQ-001, REQ-003, REQ-004 | Exercise a release during a held apply and during the transition of the counter back to zero. Verify that a fresh outside release after completion follows the existing pinning and animation behavior. |

**Exit check.** A delayed apply keeps the open flyout visible while the game is active. Explicit toggle and game-session teardown still work.

## Phase 3. Verify on Windows

| Task | Check | Depends on | Coverage |
| --- | --- | --- | --- |
| TASK-005 | Restore, build, and run the existing Core tests using the SDK pinned in [global.json](../global.json) and the repository commands below. | TASK-004 | Build and regression checks |
| TASK-006 | Run the manual checks below with an attached Path of Exile client. Record each result and any scenario that could not be exercised. | TASK-005 | AC-001 through AC-006 |

```powershell
dotnet restore Lurker.sln -r win-x64
dotnet build Lurker.sln -c Release --no-restore
dotnet test Lurker.sln -c Release --no-build --no-restore
```

The solution has a Core test project. Verify the WPF interaction manually through the normal overlay controls. Use controlled latency or a temporary await in the implementation checkout to delay preparation and command dispatch while keeping the dispatcher responsive. [Lurker.sln](../Lurker.sln)

| Acceptance | Proposed manual check |
| --- | --- |
| AC-001 | Use **Apply** and **Ctrl+S** separately with changed rules. Confirm one command per action, no close animation, and the same editor onscreen. |
| AC-002 | Test outside releases during slow preparation and slow command dispatch. Check pinned and unpinned behavior. Verify a fresh outside click closes the unpinned flyout with its complete animation. |
| AC-003 | Use **Back** with pending edits and verify the parent panel appears inside the open flyout. Change the base filter or style and verify an immediate apply also leaves the flyout open. |
| AC-004 | Force a preparation failure, then verify the draft, retry message, and outside dismissal after completion. Repeat with item filtering disabled so the save skips the game command. |
| AC-005 | Hold a save and change the base filter or style again so a second operation queues. Allow the first operation to exit while the second is still held. Verify suppression lasts until the second exits, even if the first returns as stale. |
| AC-006 | During a delay, exercise the explicit toggle, switch to another app, and close and relaunch the game in separate runs. Verify a late completion respects the flyout and session state. Check that a character-triggered apply leaves a closed flyout closed. |

**Exit check.** The Release build and Core tests pass, and all six acceptance criteria pass on Windows.
