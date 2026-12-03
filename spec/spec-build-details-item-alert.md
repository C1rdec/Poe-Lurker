---
title: Move the Item Alert toggle and volume slider into build details
date_created: 2026-12-03
status: Draft
---

# Move the Item Alert toggle and volume slider into build details

## Overview

The **Item Alert** setting plays a sound when the player identifies a "good" item. Today it is enabled with a `ToggleSwitch` and its volume is set with a `Slider` on the **Notification** tab of the Settings window. Item Alert is closely related to looting, which the build overlay already handles in its **Item Filter** section.

This specification moves the Item Alert toggle and volume slider into the build overlay's details view (`BuildDetailsView` / `BuildDetailsViewModel`). Players can then change the alert without opening the Settings window. The alert trigger and the stored values do not change.

### In scope

- An Item Alert toggle and volume slider in `BuildDetailsView`, bound to new `BuildDetailsViewModel` members.
- Reading and writing the existing `SettingsService.ItemAlertEnabled` and `SettingsService.ItemAlertVolume` values, and persisting them from the overlay.
- A sound preview when the volume changes in the overlay.
- Removing the moved controls from `SettingsView` and cleaning up the `SettingsViewModel` members they used (subject to [OQ-002](#open-questions)).

### Out of scope

- When the alert plays (`ShellViewModel.ItemIdentified`, `item.IsGood()`).
- `SoundService`, the default sound, and the `Settings` model and its defaults (`ItemAlertEnabled = true`, `ItemAlertVolume = 0.5f`).
- The Offer ToolTip, Join Hideout, and Offer Alert notification settings.
- The overlay's click and close behavior. `BuildViewModel.MouseLurker_MouseLeftButtonUp` stays unmodified (hard constraint, CON-001).
- Making the setting per character or per build (see [OQ-005](#open-questions)).

## Current behavior

| Element | Location | Binding | Backing value |
| --- | --- | --- | --- |
| Toggle "Item Alert" | `SettingsView.xaml` L263-L268, in the Notification tab's bottom grid (L252-L308) | `IsOn="{Binding ItemAlertEnabled}"` | `SettingsViewModel.ItemAlertEnabled` (L644) → `SettingsService.ItemAlertEnabled` → `Settings.ItemAlertEnabled` |
| Volume slider | `SettingsView.xaml` L296-L307 | `Value="{Binding ItemAlertVolume}"`, range 0-100, `SmallChange=1`, `LargeChange=10`, visible when `ItemAlertEnabled` is `true` | `SettingsViewModel.ItemAlertVolume` (`int`, L797) → `SettingsService.ItemAlertVolume` (`float`, 0-1) |
| "Volume" label and custom-sound button (`SelectItemSound`) | `SettingsView.xaml` L269-L294 | `IsChecked="{Binding HasCustomItemSound}"`. The `StackPanel` visibility is bound to `AlertEnabled` (the **Offer Alert** flag), not to `ItemAlertEnabled`. | `SettingsViewModel.HasCustomItemSound` / `SelectItemSound` (L1208) → `AssetService` file `ItemAlert.mp3` |

- The `ItemAlertEnabled` setter writes straight to `SettingsService.ItemAlertEnabled` and raises `NotifyOfPropertyChange`.
- `SettingsViewModel` caches the volume as an `int` (`_itemAlertVolume`):
  - `OnActivatedAsync` loads it from the service, multiplied by 100 (L1412).
  - `SettingsViewModel_PropertyChanged` (L1555) writes it back divided by 100. While the window is activated, it also previews the sound through `SoundPreview` (300 ms debounce) with `SoundService.PlayItemAlert`.
- Both values live in the global `Settings` model, not per character. `SettingsService.Save()` writes them to disk when the user saves or closes the Settings window (`SettingsViewModel.SaveSettings`, `OnDeactivateAsync`). A change also sets `SettingsViewModel.Modified = true`.
- `ShellViewModel.ItemIdentified` (L783) reads `SettingsService.ItemAlertEnabled` and `ItemAlertVolume` live on each identified item. A value written to the service takes effect immediately, before it is saved.
- `BuildViewModel.CreateBuildDetails` creates `BuildDetailsViewModel` with the item-filter service and the planner-sync callbacks. `BuildDetailsViewModel` has no access to `SettingsService` or `SoundService`.
- `BuildDetailsView` has three rows: row 0 is unused, row 1 holds the build header, and row 2 holds the **Item Filter** section (`Height="*"`).
- Since the build-view settings feature, the planner-sync toggles live in the gear popup in the `BuildView` header, not in `BuildDetailsView`.
- `BuildViewModel.MouseLurker_MouseLeftButtonUp` closes the unpinned overlay on any global left mouse button release. `View_Deactivated` closes the character selector and the planner-settings popup.

## Requirements

- **REQ-001**: `BuildDetailsView` shows an **Item Alert** control group with a `Controls:ToggleSwitch` and a volume `Slider`. By default, the group is a compact row between the build header (row 1) and the **Item Filter** section (see [OQ-001](#open-questions)). The Item Filter section keeps `Height="*"` and gives up only the height that the new row needs.
- **REQ-002**: The toggle binds `TwoWay` to `BuildDetailsViewModel.ItemAlertEnabled`. Its header or label reads "Item Alert".
- **REQ-003**: The slider binds `TwoWay` to `BuildDetailsViewModel.ItemAlertVolume` (`int`, 0-100) and keeps today's slider behavior:
  - `SmallChange="1"` and `LargeChange="10"`;
  - `Controls:SliderHelper.ChangeValueBy="SmallChange"` and `Controls:SliderHelper.EnableMouseWheel="MouseHover"`;
  - `AutoToolTipPlacement="TopLeft"`.

  As today, the slider is visible only while `ItemAlertEnabled` is `true`.
- **REQ-004**: The new `BuildDetailsViewModel` properties map to the existing settings:
  - `ItemAlertEnabled` reads and writes `SettingsService.ItemAlertEnabled`.
  - `ItemAlertVolume` reads `(int)Math.Round(SettingsService.ItemAlertVolume * 100)` and writes `value / 100f`. Values outside 0-100 are clamped.

  The setters ignore unchanged values and raise `NotifyOfPropertyChange`.
- **REQ-005**: A change made in the overlay applies to the next identified item, without saving or reopening any window. This follows from REQ-004, because `ShellViewModel.ItemIdentified` reads the service live.
- **REQ-006**: Changes made in the overlay are written to disk with `SettingsService.Save(false)`, so they survive an app restart without opening Settings (see [OQ-003](#open-questions)):
  - A toggle change saves immediately.
  - A volume change saves after a short debounce (default: 500 ms after the last change), so dragging the slider does not write to disk on every tick.

  `Save(false)` matches how `BuildViewModel` saves `GroupBySkill` and `TimelineEnabled`, and it avoids raising `OnSave` for every overlay change.
- **REQ-007**: Changing the volume in the overlay previews the alert sound at the new volume, using the existing `SoundPreview` (300 ms debounce) and `SoundService.PlayItemAlert`. A preview that is playing stops when the overlay closes or when the build details instance is replaced (see [OQ-004](#open-questions)).
- **REQ-008**: The Item Alert group is visible whenever build details are shown, including when no build is selected (`Build == null`). It does not depend on `ItemFilterEnabled`, the selected build, or the active character.
- **REQ-009**: The Item Alert toggle and slider are removed from the Settings **Notification** tab (the default for [OQ-002](#open-questions)). Following the Caliburn.Micro View-driven cleanup rule, the `SettingsViewModel` code used only by the removed controls is removed:
  - the `ItemAlertEnabled` and `ItemAlertVolume` properties and the `_itemAlertVolume` field;
  - the volume load in `OnActivatedAsync`;
  - the `ItemAlertVolume` branch in `SettingsViewModel_PropertyChanged`.

  The custom-sound button follows [OQ-006](#open-questions).
- **REQ-010**: This requirement applies only if the Settings window keeps the controls (a non-default answer to OQ-002). Each view then shows the current service value when it is displayed:
  - `SettingsViewModel` already reloads the volume in `OnActivatedAsync`.
  - `BuildDetailsViewModel` is re-created on build selection and file refresh. It must also raise change notifications for both properties when the overlay opens.
- **REQ-011**: `BuildDetailsViewModel` receives `SettingsService` and `SoundService` through its constructor. Both are already registered as singletons in `AppBootstrapper`. `BuildViewModel` gains a `SoundService` constructor dependency and passes both services in `CreateBuildDetails`. No new ViewModels or container registrations are added.
- **REQ-012**: The new controls behave like other overlay controls (see the `poe-lurker-wpf` skill):
  - They do not take keyboard focus from the game.
  - They do not add taskbar or Alt-Tab entries.
  - They do not trigger layout work on window events.

  The slider does not need keyboard interaction.

## Constraints

- **CON-001**: Do not change the overlay's click behavior. `BuildViewModel.MouseLurker_MouseLeftButtonUp` stays unmodified. The pinned and unpinned closing behavior does not change, including when the mouse button is released after dragging the slider.
- **CON-002**: Use the Caliburn.Micro conventions. Use explicit bindings only where conventions do not apply (`IsOn`, `Value`, `Visibility`), as the existing toggles and sliders already do. Do not add code-behind.
- **CON-003**: The group must fit the 350×500 overlay (`BuildViewModel.SetWindowPosition` scaling) at 100%, 125%, and 150% display scaling. It must not clip horizontally, and the Item Filter editor must keep a usable height.
- **CON-004**: Do not change `SoundService`, `Settings`, the `SettingsService` property contract, or `ShellViewModel.ItemIdentified`.

## Interfaces and data contracts

```csharp
// BuildDetailsViewModel: the constructor gains two dependencies.
public BuildDetailsViewModel(
    Build build,
    Action showBuildSelector,
    Action<bool, bool, bool> updatePlannerBuild,
    ItemFilterService itemFilterService,
    SettingsService settingsService,   // new
    SoundService soundService,         // new
    bool includeInventorySlots,
    bool includePassives,
    bool includeSkills);

// BuildDetailsViewModel: new members.
public bool ItemAlertEnabled { get; set; } // ↔ SettingsService.ItemAlertEnabled; Save(false) on change
public int ItemAlertVolume { get; set; }   // ↔ SettingsService.ItemAlertVolume * 100; preview, then debounced Save(false)
```

| Overlay value | Stored value (`Settings`) | Notes |
| --- | --- | --- |
| `ItemAlertEnabled`: `true` or `false` | `ItemAlertEnabled` | Default `true` |
| `ItemAlertVolume`: 0-100 | `ItemAlertVolume`: 0.0-1.0 | Default `0.5` shows as `50`; `0.33` shows as `33` |

### Edge cases

- **Volume 0:** Allowed. The alert stays enabled and plays at volume 0, as it does today.
- **Toggle off:** The slider is hidden. The stored volume is kept and shown again when the toggle is turned back on.
- **Build details replaced** (build selection, file-watcher refresh, or character change): The new instance reads the current service values. A pending debounced save from the old instance still completes, and any playing preview stops.
- **Custom item sound present:** The preview plays the custom file, because `SoundService.PlayItemAlert` already prefers it.
- **Settings window open at the same time** (only if OQ-002 keeps the controls in Settings): The last write to `SettingsService` wins. Closing Settings calls `Save()`, which saves the current service values, including changes made in the overlay.

## Acceptance criteria

- **AC-001** (REQ-001, REQ-002, REQ-008): Given build details are shown, with or without a selected build, then an "Item Alert" toggle is visible at the agreed placement in the build overlay, and the Item Filter section is still fully usable.
- **AC-002** (REQ-003): Given Item Alert is on, then the volume slider is visible and shows the stored volume (50 by default). When Item Alert is turned off, then the slider is hidden. When Item Alert is turned back on, then the slider shows the previous volume.
- **AC-003** (REQ-004, REQ-005): Given Item Alert is turned off in the overlay, when a good item is identified, then no alert plays. Given Item Alert is turned on and the volume is changed in the overlay, when a good item is identified, then the alert plays at the new volume.
- **AC-004** (REQ-007): When the slider is moved in the overlay, then the alert sound previews once at the new volume after the slider stops moving. When the overlay closes, then any playing preview stops.
- **AC-005** (REQ-006): Given the toggle and volume were changed in the overlay and the Settings window was never opened, when the app restarts, then the overlay shows the changed values.
- **AC-006** (REQ-009): When the Settings window is opened on the Notification tab, then no Item Alert toggle or volume slider is shown, and the other notification settings behave as before.
- **AC-007** (CON-001): Given the overlay is unpinned, when the user clicks the toggle or releases the slider thumb, then the overlay reacts exactly as it does today to clicks inside it. Given the overlay is pinned, then it stays open. `MouseLurker_MouseLeftButtonUp` has no changes in the diff.
- **AC-008** (REQ-012): After the toggle and slider are used, Path of Exile receives keyboard input again once it has focus, and no new taskbar or Alt-Tab entry appears.
- **AC-009** (CON-003): At 100%, 125%, and 150% display scaling, the Item Alert group is not clipped, and the Item Filter editor is still usable.

## Validation

- Build with `dotnet build Lurker.sln -c Release`, then run the tests with `dotnet test Lurker.sln -c Release --no-build`. `tests/PoeLurker.Core.Tests` covers Core only, and there is no UI test project.
- No Core test is required. `SettingsService`, `Settings`, and `SoundService` do not change, and the new logic is in `PoeLurker.UI`.
- Run these manual checks on Windows with Path of Exile running:
  - AC-001 to AC-009, with the overlay pinned and unpinned;
  - with a custom item sound and with the default sound;
  - after switching builds and characters;
  - after an app restart without opening Settings (AC-005);
  - by identifying a good item, such as a known `IsGood()` item, to confirm the alert (AC-003).

## Open questions

Each question has a recommended default, and the requirements above assume these defaults.

1. **OQ-001: Placement in `BuildDetailsView`.** Where should the Item Alert group go?
   *Recommended default:* A compact single row between the build header (row 1) and the Item Filter section (row 2). "Item Alert" sits on the left, the slider fills the middle, and the toggle sits on the right, styled like the Item Filter header.
   *Alternatives:*
   - Inside the Item Filter section header, next to its toggle.
   - In the gear popup in the `BuildView` header, next to the Build Planner sync toggles. That popup is part of `BuildView`, not `BuildDetailsView`.
2. **OQ-002: Move or duplicate?** Should the controls be removed from the Settings Notification tab?
   *Recommended default:* Move them, so the overlay is the only place to change Item Alert (REQ-009). If the controls stay in both places, REQ-010 applies.
3. **OQ-003: When to save.** When should changes made in the overlay be written to disk?
   *Recommended default:* Call `SettingsService.Save(false)` on each toggle change and 500 ms after the last volume change (REQ-006).
   *Alternative:* Save only when the overlay closes. This writes less often, but changes are lost if the app exits while the overlay is open.
4. **OQ-004: Sound preview in the overlay.** Should moving the slider play a preview, as it does in Settings today?
   *Recommended default:* Yes, with the existing 300 ms `SoundPreview` debounce (REQ-007). The preview then plays in the game, where the player hears the real alert.
5. **OQ-005: Scope of the setting.** Should Item Alert stay global, or become per character or per build, like the item-filter state?
   *Recommended default:* Keep it global in `Settings`, so no model change or migration is needed.
6. **OQ-006: Custom item sound button (`SelectItemSound`).** The request names only the toggle and the slider. Should the custom-sound button move too?
   *Recommended default:* Keep it in Settings, on the Notification tab, under a short "Item Alert sound" label. The button opens an `OpenFileDialog`, which takes focus from the game and conflicts with how a click closes the unpinned overlay (CON-001).
   If the button stays, also fix the visibility binding of its container, which uses `AlertEnabled` instead of `ItemAlertEnabled` (`SettingsView.xaml` L271-L276). If the toggle is no longer in Settings, show the button unconditionally.

## Related code and documents

- [SettingsView.xaml](../src/PoeLurker.UI/Views/SettingsView.xaml): Notification tab, Item Alert grid (L252-L308)
- [SettingsViewModel.cs](../src/PoeLurker.UI/ViewModels/SettingsViewModel.cs): `ItemAlertEnabled` (L644), `ItemAlertVolume` (L797), `SelectItemSound` (L1208), `OnActivatedAsync` (L1407), `SettingsViewModel_PropertyChanged` (L1531)
- [SettingsService.cs](../src/PoeLurker.Core/Services/SettingsService.cs): `ItemAlertEnabled` (L295), `ItemAlertVolume` (L423), `Save` (L761)
- [Settings.cs](../src/PoeLurker.Core/Models/Settings.cs): defaults (L41, L45)
- [SoundService.cs](../src/PoeLurker.Core/Services/SoundService.cs): `PlayItemAlert` (L89), `HasCustomItemAlert` (L53)
- [SoundPreview.cs](../src/PoeLurker.UI/Services/SoundPreview.cs): debounced sound preview
- [ShellViewModel.cs](../src/PoeLurker.UI/ViewModels/ShellViewModel.cs): `ItemIdentified` (L776)
- [BuildDetailsView.xaml](../src/PoeLurker.UI/Views/BuildDetailsView.xaml): row layout (L14-L18), Item Filter header (L110-L124)
- [BuildDetailsViewModel.cs](../src/PoeLurker.UI/ViewModels/BuildDetailsViewModel.cs): constructor, `ItemFilterEnabled` pattern
- [BuildViewModel.cs](../src/PoeLurker.UI/ViewModels/BuildViewModel.cs): constructor (L76), `CreateBuildDetails` (L688), `MouseLurker_MouseLeftButtonUp` (L790, unchanged)
- [AppBootstrapper.cs](../src/PoeLurker.UI/AppBootstrapper.cs): `SoundService` singleton (L81)
- [spec-build-view-settings-button.md](spec-build-view-settings-button.md): related build overlay settings spec
