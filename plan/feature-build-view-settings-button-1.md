---
goal: Move the Build Planner sync toggles behind a settings button in the build overlay header
date_created: 2026-12-01
status: Approved
---

# Implementation plan: Build overlay settings button

## Outcome and scope

The **Passives**, **Items**, and **Skills** toggles move from the bottom row of `BuildDetailsView` into a popup. A gear button in the `BuildView` header, next to the pin button, opens the popup. Planner-sync behavior, the in-memory lifetime of the toggles, and `PathOfBuildingService` stay unchanged.

- Source specification: [spec-build-view-settings-button.md](../spec/spec-build-view-settings-button.md) (status `Approved`, decisions D-001 to D-005).
- Projects touched: only `src/PoeLurker.UI`. `PoeLurker.Core` and `tests/PoeLurker.Core.Tests` stay unchanged (CON-003).
- No new ViewModels, container registrations, or code-behind (REQ-012, CON-001).
- Click behavior is unchanged (spec D-005): `MouseLurker_MouseLeftButtonUp` is not modified.

## Phase 1: ViewModel state

Exit check: `dotnet build Lurker.sln -c Release` succeeds, and the new members exist and raise notifications.

| Task | Change | Path / symbol | Depends on | Satisfies | Verification |
| --- | --- | --- | --- | --- | --- |
| TASK-001 | Add the read-only property `HasPlannerSyncExclusions => !(IncludePassives && IncludeInventorySlots && IncludeSkills)`. Each `Include*` setter also calls `NotifyOfPropertyChange(nameof(HasPlannerSyncExclusions))` after its existing notify. Keep `_updatePlannerBuild` at one invocation per change. | `src/PoeLurker.UI/ViewModels/BuildDetailsViewModel.cs`: `IncludeInventorySlots` / `IncludePassives` / `IncludeSkills` (L97-L155), new `HasPlannerSyncExclusions` | none | REQ-006, REQ-012, REQ-013 | Build. Confirm the constructor signature is unchanged. |
| TASK-002 | Add a new `bool IsPlannerSettingsOpen` property with a backing field. It notifies only when the value changes, matching the `IsPinned` pattern. | `src/PoeLurker.UI/ViewModels/BuildViewModel.cs`: new member near `IsPinned` (L242) | none | REQ-007 | Build. |
| TASK-003 | Set `IsPlannerSettingsOpen = false` in three places: (a) `View_Deactivated`, next to `ActivePlayer?.SelectionVisible = false`; (b) the `IsOpen` setter, when the value becomes `false`; (c) `ShowBuildSelector()`. Do **not** reset it in the `BuildDetails` setter. `CreateBuildDetails` reaches that setter on file-watcher refreshes and character changes, and REQ-008 keeps the popup open in those cases. The `BuildDetails.*` bindings follow the new instance because the setter raises `NotifyOfPropertyChange`. | `BuildViewModel.cs`: `View_Deactivated`, `IsOpen`, `ShowBuildSelector` | TASK-002 | REQ-008 | Build, then manual AC-005 and AC-006 checks. |
| TASK-004 | Confirm that `IsBuildSelectorVisible` is already notified wherever it changes: the `BuildDetails` setter, `ShowBuildSelector`, and `ShowBuildDetails`. The gear's visibility should then need no new notifications. | `BuildViewModel.cs` | none | REQ-002 | Code review. |

## Phase 2: Views

Exit check: the build succeeds, and opening the overlay produces no `System.Windows.Data Error` binding errors in the Output window. The bottom toggle row is gone.

| Task | Change | Path / symbol | Depends on | Satisfies | Verification |
| --- | --- | --- | --- | --- | --- |
| TASK-005 | Delete the `Grid Grid.Row="3"` block with the three `Controls:ToggleSwitch` controls, and delete the fourth `RowDefinition`. The item-filter `Border` (`Grid.Row="2"`, `Height="*"`) then becomes the last row. Keep `IsEnabled="{Binding IncludePassives}"` on the skill-tree `ComboBox`. | `src/PoeLurker.UI/Views/BuildDetailsView.xaml`, L13-L19 and L516-L542 | none | REQ-001, REQ-006 | Visual check for AC-001. |
| TASK-006 | In the header `StackPanel` that contains `TogglePin`, add a `Grid` **before** `TogglePin`. When `IsBuildSelectorVisible` is `True`, a `DataTrigger` sets the `Grid`'s `Visibility` to `Collapsed`. The `Grid` contains a `ToggleButton` and a `Popup`, detailed below. Use explicit `{Binding}` for `IsChecked`/`IsOpen` rather than an `x:Name` convention: a `ToggleButton` named after a ViewModel member would also attach an action, and explicit binding matches the existing `IsOn` bindings (CON-001). | `src/PoeLurker.UI/Views/BuildView.xaml`: header `StackPanel` around `TogglePin` (L47-L76) | TASK-001, TASK-002 | REQ-002, REQ-003, REQ-004, REQ-007, REQ-010, REQ-013 | Visual checks for AC-002 and AC-010. |
| TASK-007 | Popup content: a `Border` with `Background="#1a1a1a"`, `BorderBrush="#af8404"`, `BorderThickness="2"`, and `CornerRadius="4"`, wrapping a `StackPanel` with `Margin="6"`. The panel contains a heading and three `Controls:ToggleSwitch` controls, detailed below. Keep the border narrow enough for the 350-wide overlay (target width ≤ 220). | `BuildView.xaml`, inside the TASK-006 `Popup` | TASK-006 | REQ-005, REQ-006, CON-002 | AC-003 and AC-004. |

TASK-006 details:

- **ToggleButton:**
  - `IsChecked="{Binding IsPlannerSettingsOpen, Mode=TwoWay}"`.
  - Transparent and borderless, with `Padding="4,0"`, `Focusable="False"`, `FocusVisualStyle="{x:Null}"`, and `Cursor="Hand"`.
  - Glyph: `FontFamily="Segoe MDL2 Assets"`, `Content="&#xE713;"`, `FontSize="12"`.
  - `ToolTip="Build Planner sync"`.
  - Style: `Opacity="0.35"` by default, with a `DataTrigger` on `BuildDetails.HasPlannerSyncExclusions` = `True` that sets `Opacity="1"`.
- **Popup:**
  - `IsOpen="{Binding IsPlannerSettingsOpen, Mode=TwoWay}"`, with `PlacementTarget` set to the toggle button.
  - `Placement="Bottom"`, with a `HorizontalOffset` that right-aligns the popup with the button. Use `Custom` placement only if `Bottom` cannot keep it inside the overlay.
  - `AllowsTransparency="True"` and `StaysOpen="False"`.

TASK-007 details:

- A heading `TextBlock` reading "Build Planner sync", in Fontin with foreground `#f0d0a8`. Reuse the look of the skill-tree popup in `BuildDetailsView.xaml`.
- Three `Controls:ToggleSwitch` controls stacked in this order, each bound with `Mode=TwoWay`:
  - Passives: `IsOn` bound to `BuildDetails.IncludePassives`.
  - Items: `IsOn` bound to `BuildDetails.IncludeInventorySlots`.
  - Skills: `IsOn` bound to `BuildDetails.IncludeSkills`.

## Phase 3: Verification

Exit check: AC-001 to AC-010 (except the removed AC-007) pass manually, and `dotnet test` passes.

| Task | Change | Path / symbol | Depends on | Satisfies | Verification |
| --- | --- | --- | --- | --- | --- |
| TASK-008 | Build and run the tests. The SDK is pinned to 10.0.301 in `global.json`. | `Lurker.sln` | TASK-001 to TASK-007 | all | `dotnet build Lurker.sln -c Release`, then `dotnet test Lurker.sln -c Release --no-build`. |
| TASK-009 | Run the proposed manual WPF checks below. | Running app | TASK-008 | all | Record pass or fail for each AC. |

## Verification matrix (proposed manual checks)

Run these on Windows with Path of Exile running, at 100% and 150% display scaling.

| AC | Check |
| --- | --- |
| AC-001 | Select a build. No switches appear at the bottom, and the item-filter section fills the freed space. |
| AC-002 | The gear sits left of the pin and has the tooltip "Build Planner sync". It is hidden after clicking the build header to open the selector, and it returns after **Back** or a build selection. |
| AC-003 | Clicking the gear opens the popup below it, fully inside the overlay, with the heading and the three switches showing their current values. |
| AC-004 | Turning Passives off disables the tree selector. With a build selected, each switch re-exports to the official Build Planner. Confirm in-game for Passives, Items, and Skills. |
| AC-005 | The popup closes when you click the gear again, click elsewhere in the overlay, Alt-Tab or click into the game, or close the overlay with its hotkey. Reopening the overlay shows it closed. |
| AC-006 | Toggling switches keeps the popup open. Saving the build file (file-watcher refresh) also keeps it open, with correct values. |
| AC-008 | After you use the popup, Path of Exile accepts keyboard input once it is focused again. No new taskbar or Alt-Tab entry appears. |
| AC-009 | Turn Items off, then switch builds and characters: it stays off. After an app restart, all switches are on. |
| AC-010 | The gear is dimmed when all switches are on, and shows at full opacity when any switch is off. |

## Requirement coverage

| Requirement | Tasks |
| --- | --- |
| REQ-001 | TASK-005 |
| REQ-002 | TASK-004, TASK-006 |
| REQ-003 | TASK-006 |
| REQ-004 | TASK-006 |
| REQ-005 | TASK-007 |
| REQ-006 | TASK-001, TASK-005, TASK-007 |
| REQ-007 | TASK-002, TASK-006 |
| REQ-008 | TASK-003 |
| REQ-009 | Removed in the spec (D-005). No task. |
| REQ-010 | TASK-006, TASK-009 |
| REQ-011 | No change. The existing `BuildViewModel` fields are kept, and AC-009 checks them. |
| REQ-012 | TASK-001 |
| REQ-013 | TASK-001, TASK-006 |
| CON-001 to CON-003 | TASK-006, TASK-007 |

## Open decisions and risks

- **Popup placement.** If `Placement="Bottom"` with a `HorizontalOffset` cannot right-align the popup reliably across DPI settings, use `Left` or `Custom` placement. Either still meets REQ-004 as long as the popup stays anchored to the button and inside the overlay.
- **Header crowding.** The centered `ActivePlayer` name shares the header row. At 150% scaling, check that a long character name does not overlap the gear and pin. If it does, add a right margin to the player `ContentControl`; this is a layout-only change.
