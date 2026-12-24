---
title: Keep the Build View open while applying a filter
date_created: 2026-12-24
---

# Keep the Build View open while applying a filter

## Overview

Applying an item filter from the Build View can take long enough for the flyout to start closing while the operation is still in progress. The Build Details save flow can wait for a base-filter download and file write before sending `/itemfilter`. The command brings Path of Exile to the foreground, and the Build View has an automatic dismissal path for mouse releases outside the unpinned overlay. Treat the time from accepting the filter action through command completion as one operation for flyout dismissal.

## Requirements

| ID | Requirement | Acceptance |
| --- | --- | --- |
| REQ-001 | When an action in the open Build View starts applying an item filter, keep the flyout open through filter preparation, the in-game command, and completion. Suppress automatic dismissal during that interval, including outside mouse releases on an unpinned flyout. The apply operation must leave the existing flyout animation uninterrupted. | AC-001, AC-002 |
| REQ-002 | **Apply** and **Ctrl+S** keep the current filter editor open. **Back** can save pending changes and return to its parent panel as it does today, with the Build View flyout still open. Keep the existing filter save, command dispatch, and retry behavior. | AC-001, AC-003, AC-004 |
| REQ-003 | Resume normal automatic dismissal after success, failure, cancellation, or a skipped command. Discard dismissal events received during the operation. If another overlay-initiated apply is still pending, keep suppression active until it finishes. | AC-002, AC-004, AC-005 |
| REQ-004 | The explicit Build View toggle can still close the flyout while an apply is pending. Game foreground visibility and game or app shutdown follow their usual rules. An apply completion must respect the current flyout state and game session. Automatic filter changes outside the Build View follow their existing behavior. | AC-006 |

## Acceptance criteria

- **AC-001** (REQ-001, REQ-002). With the custom filter editor open in an unpinned Build View and item filtering enabled, edit a rule and click **Apply**. Repeat with **Ctrl+S**. In each case, Path of Exile receives the filter command once, the flyout shows no closing transition, and the same editor remains visible.
- **AC-002** (REQ-001, REQ-003). Delay filter preparation, then separately delay command dispatch. Each time, release the left mouse button outside the unpinned flyout while the apply is pending. The flyout stays open throughout and remains open after completion. A new outside click after completion closes it with the normal animation. Repeat with the flyout pinned and confirm the existing pinned behavior.
- **AC-003** (REQ-002). Change a filter setting that **Back** saves on exit. Use **Back** and verify that a successful apply returns to the parent panel while the outer flyout stays open. Also exercise a filter option that applies immediately from Build Details and verify the flyout stays open.
- **AC-004** (REQ-002, REQ-003). Make filter preparation fail with the editor open. Verify that the existing failure message appears, the editor keeps the draft available for retry, and a new outside click can dismiss the unpinned flyout once the attempt ends. Repeat with a save that skips the game command, such as applying text while item filtering is disabled, and verify dismissal resumes when the save ends.
- **AC-005** (REQ-003). Start two filter changes from the overlay that queue overlapping apply operations. After the first finishes, verify that an outside click leaves the unpinned flyout open while the second is pending. After both finish, verify that a new outside click closes it.
- **AC-006** (REQ-004). During a delayed apply, explicitly toggle Build View closed and verify that completion leaves it closed. In separate runs, switch to another application and exit Path of Exile during the delay. Verify that ordinary overlay visibility and teardown still work, and that any late completion leaves the next game session's flyout state alone. Verify that an automatic filter apply on character change never opens a closed Build View.

## Validation

Run the acceptance checks manually on Windows with an attached Path of Exile client. Use a debugger or controlled latency in the implementation checkout to delay filter preparation and command dispatch while leaving the WPF dispatcher responsive. Observe the flyout through dispatch and completion, then verify that the first eligible outside click produces a complete close animation. The solution has Core tests and relies on manual verification for this WPF interaction. [Lurker.sln](../Lurker.sln)

## Related code

- Flyout state, window behavior, and explicit toggle. [BuildViewModel.cs](../src/PoeLurker.UI/ViewModels/BuildViewModel.cs), [BuildView.xaml](../src/PoeLurker.UI/Views/BuildView.xaml), [PoeOverlayBase.cs](../src/PoeLurker.UI/ViewModels/PoeOverlayBase.cs), [ShellViewModel.cs](../src/PoeLurker.UI/ViewModels/ShellViewModel.cs)
- Filter editor actions and save pipeline. [BuildDetailsView.xaml](../src/PoeLurker.UI/Views/BuildDetailsView.xaml), [BuildDetailsViewModel.cs](../src/PoeLurker.UI/ViewModels/BuildDetailsViewModel.cs), [ItemFilterService.cs](../src/PoeLurker.UI/Services/ItemFilterService.cs)
- Game command wiring and dispatch. [GameSession.cs](../src/PoeLurker.UI/Services/GameSession.cs), [PoeKeyboardHelper.cs](../src/PoeLurker.Core/Helpers/PoeKeyboardHelper.cs), [KeyboardHelper.cs](../src/PoeLurker.Core/Helpers/KeyboardHelper.cs)
