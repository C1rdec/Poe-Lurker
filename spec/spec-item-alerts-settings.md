---
title: Item Alerts settings tab for resistance and life thresholds
date_created: 2026-12-03
last_updated: 2026-12-03
status: Approved
---

# Item Alerts settings tab for resistance and life thresholds

## Overview

The **Item Alert** plays a sound when the player identifies an item that `PoeItem.IsGood()` scores as good. The same score drives the "good" highlight of the item overlay. Today the score compares two ratios, the **resistance weight** and the **life weight**, against one private hard-coded threshold of `0.60`. Players cannot change when an item triggers the alert.

This specification adds an **Item Alerts** tab to the Settings window with two sliders: **Resistance threshold** and **Life threshold**. Both default to 60%. Resistance and life are checked separately, and both must pass (D-011). The work spans two repositories:

- **Part A**: `C1rdec/Poe-Lurker-Patreon` exposes the thresholds through a new public `IsGood` overload and ships a new package version.
- **Part B**: Poe-Lurker stores the thresholds, shows them in Settings, and passes them to `IsGood` for the alert and the item overlay.

Part B depends on Part A being published to NuGet (see the `poe-lurker-patreon` skill).

### In scope

- A public scoring-options API in `PoeLurker.Patreon.Models` and a package version bump.
- Two new global settings with defaults, clamping and persistence.
- A new **Item Alerts** tab in `SettingsView`, placed after **Notification**, with two percent sliders, a **Reset to defaults** button, and a hint shown while Item Alert is off.
- Using the thresholds in `ShellViewModel.ItemIdentified` and in `ItemOverlayViewModel.IsGood`.

### Out of scope

- The Item Alert toggle, volume and custom sound. They stay on the Notification tab and in the build overlay ([spec-build-details-item-alert.md](spec-build-details-item-alert.md)).
- The chaos resistance factor (`ChaosResistanceWeight`, `2.5` from 8.5.0; D-012), the max resistance and max life tables, `MaxLifeModifierLevel`, and the `IsJackpot` rules. They stay hard-coded (D-005).
- The boots movement-speed rule.
- Weapons (`WeaponViewModel`), maps, uniques and currency.
- Per-character or per-build thresholds.
- Showing the thresholds in the build overlay.

## Current behavior

### Package (`PoeLurker.Patreon` 8.4.2, `src/PoeLurker.Patreon/Models/PoeItem.cs`)

```csharp
private static readonly double WeightThresold = 0.60;        // private, hard-coded
private static readonly double ChaosResistanceWeight = 0.5;  // private, hard-coded

public virtual bool IsGood()
{
    if (IsJackpot()) return true;

    var maxResistances = GetValueForLevel(MaxResistanceByLevel, ItemLevel);
    var totalResistance = TotalElementalResistance + (TotalChaosResistance * ChaosResistanceWeight);
    if (IsDetailled && Information.SuffixOpen)
        totalResistance += GetValueForLevel(MaxSingleResistanceByLevel, ItemLevel);

    var maxLife = GetValueForLevel(MaxLifeByLevel.Where(m => m.Key <= MaxLifeModifierLevel), ItemLevel);
    var resistanceWeight = totalResistance / maxResistances;

    // Rule R1: resistances alone, with room for a life prefix.
    if (IsDetailled && resistanceWeight >= WeightThresold && Information.PrefixOpen && !AffixService.HasLifePrefix(this))
        return true;

    var lifeWeight = TotalLifeCount / maxLife;

    // Rule R2: combined resistances and life (summed; replaced by D-011).
    return (resistanceWeight + lifeWeight) >= (WeightThresold * 2);
}
```

- `Boots.IsGood()` overrides it as `base.IsGood() && AffixService.MovementSpeedAffix(this) != null`.
- `Amulet` and `Boots` override `IsJackpot()`. Several item types override `MaxLifeModifierLevel`.
- The package has no public member to read or change `WeightThresold`.

### Poe-Lurker

- `ShellViewModel.ItemIdentified` (L777) plays the alert when `_settingsService.ItemAlertEnabled && item.IsGood()`, unless the item is a `Map` and `MapEnabled` is on.
- `ShellViewModel.ShowItem` opens `new ItemOverlayViewModel(item)` for items that are not weapons, maps, uniques or currency. `ItemOverlayViewModel.IsGood => _item.IsGood()` (L69) drives the `DataTrigger` in `ItemOverlayView.xaml` (L18).
- `Settings` (Core) holds global settings, with defaults set in its constructor. `SettingsFile : AppDataFileBase<Settings>` persists it as `Settings.json`. A property missing from an older file keeps its constructor default.
- `SettingsService` wraps each `Settings` property. `SettingsViewModel` passes changes through to the service, sets `Modified`, and saves on Save or window close (`SettingsService.Save()`).
- `SettingsView` tabs: Message, Notification, Hotkey, Feature, Advanced, Lurker Pro.

## Requirements

### Part A: PoeLurker.Patreon package

- **REQ-001**: Add a public options type in `PoeLurker.Patreon.Models`:

  ```csharp
  public sealed class ItemScoreOptions
  {
      public const double DefaultResistanceThreshold = 0.60;
      public const double DefaultLifeThreshold = 0.60;

      public static ItemScoreOptions Default { get; } = new();

      public double ResistanceThreshold { get; init; } = DefaultResistanceThreshold;
      public double LifeThreshold { get; init; } = DefaultLifeThreshold;
  }
  ```

- **REQ-002**: Add `public virtual bool IsGood(ItemScoreOptions options)` to `PoeItem`. It runs the current algorithm with these changes:
  - Rule R1 compares `resistanceWeight >= options.ResistanceThreshold`.
  - Rule R2 checks each threshold separately, and both must pass: `resistanceWeight >= options.ResistanceThreshold && lifeWeight >= options.LifeThreshold` (D-011). It no longer sums the two weights.
  - `ChaosResistanceWeight` changes from `0.5` to `2.5`, so chaos resistance counts 2.5 times in the resistance total (D-012).
  - `IsJackpot()`, the open-suffix bonus and the level tables do not change.
  - A `null` argument uses `ItemScoreOptions.Default`.
- **REQ-003**: The parameterless `IsGood()` stays public and returns `IsGood(ItemScoreOptions.Default)`, so both always agree. Results differ from 8.4.2 only for items that passed R2 through the sum while one weight was below 0.60 (D-011), and for items with chaos resistance, whose resistance weight is higher (D-012). `Boots` overrides `IsGood(ItemScoreOptions)` instead of `IsGood()` and keeps the movement-speed condition. The private `WeightThresold` field is removed.
- **REQ-004**: The package does not clamp or validate the options. Values outside 0-1 only make the rules easier or harder to meet. Clamping is Poe-Lurker's responsibility (REQ-007).
- **REQ-005**: Bump `<Version>` in `src/PoeLurker.Patreon/PoeLurker.Patreon.csproj` from `8.4.2` to `8.5.0` (new public API, no breaking change) in the same change. The maintainer publishes the package to NuGet manually.

### Part B: Poe-Lurker

- **REQ-006**: `Settings` gains two `double` properties, `ItemAlertResistanceThreshold` and `ItemAlertLifeThreshold`, both set to `0.60` in the constructor. They are global, not per character.
- **REQ-007**: `SettingsService` exposes both properties.
  - Setters clamp to `0.0`-`1.0`.
  - Getters also clamp, so a hand-edited or corrupt `Settings.json` value never reaches the scorer out of range.
  - `NaN` maps to the default `0.60`.
- **REQ-008**: `SettingsService` exposes `ItemScoreOptions ItemScoreOptions`, which builds a new `ItemScoreOptions` from the two clamped values. Callers use it instead of building options themselves.
- **REQ-009**: `ShellViewModel.ItemIdentified` calls `item.IsGood(_settingsService.ItemScoreOptions)`. The map branch, the `ItemAlertEnabled` check and the volume do not change. Because the service is read live, a changed threshold applies to the next identified item without saving.
- **REQ-010**: `ItemOverlayViewModel` receives an `ItemScoreOptions` in its constructor, which `ShellViewModel.ShowItem` passes from `_settingsService.ItemScoreOptions`. `IsGood` returns `_item.IsGood(options)` (D-003). The overlay highlight and the alert always agree for the same item and settings.
- **REQ-011**: `SettingsView` gains a `TabItem Header="Item Alerts"` directly after the **Notification** tab. It uses the same layout as the other tabs: `Grid Margin="30,0,30,0"` and a `LabelHeaderStyle` header reading "Item Alerts". The tab contains:
  - A **Resistance threshold** slider and a **Life threshold** slider. Each has a label and shows its current value as a percent, for example "60%". The labels have tooltips: "Percent of the best resistances an item of its level can roll." and "Percent of the best life an item of its level can roll."
  - A short plain-language description: "Plays a sound when you identify a good item. An item is good when its resistances and life both reach the thresholds below, or when its resistances do and it still has room to add life. Lower thresholds mean more alerts."
  - A **Reset to defaults** button.
  - A hint shown only while Item Alert is off (REQ-018).
- **REQ-012**: Each slider matches the existing Notification sliders and snaps to steps of 5:
  - `Minimum="0"` and `Maximum="100"`;
  - `SmallChange="5"`, `LargeChange="10"`, `IsSnapToTickEnabled="True"` and `TickFrequency="5"`;
  - `Controls:SliderHelper.ChangeValueBy="SmallChange"` and `Controls:SliderHelper.EnableMouseWheel="MouseHover"`;
  - `AutoToolTipPlacement="TopLeft"`.
- **REQ-013**: `SettingsViewModel` gains `int ItemAlertResistanceThreshold` and `int ItemAlertLifeThreshold` (0-100):
  - The getter returns `(int)Math.Round(service value * 100)`.
  - The setter clamps to 0-100, rounds to the nearest multiple of 5, and ignores unchanged values. It then writes `value / 100.0` to `SettingsService`, raises `NotifyOfPropertyChange`, and sets `Modified = true`, like other settings.
  - Each `Slider` binds by Caliburn.Micro convention, with an `x:Name` matching the property (see the `caliburn-micro-wpf` skill).
- **REQ-014**: `SettingsViewModel.ResetItemAlertThresholds()` sets both properties to 60, from `ItemScoreOptions.DefaultResistanceThreshold * 100` and `ItemScoreOptions.DefaultLifeThreshold * 100`. The button binds by convention (`x:Name="ResetItemAlertThresholds"`). A `CanResetItemAlertThresholds` guard disables it when both values already equal the defaults, and the setters notify the guard.
- **REQ-015**: Changes persist through the existing Settings save flow (`SaveSettings`, and `OnDeactivateAsync` calling `SettingsService.Save()`), and survive an app restart. An existing `Settings.json` without the new properties loads with both thresholds at `0.60`.
- **REQ-016**: `SettingsViewModel.OnActivatedAsync` raises change notifications for both threshold properties and the reset guard, so reopening Settings shows the stored values.
- **REQ-017**: Update both `PackageReference Include="PoeLurker.Patreon"` versions (`src/PoeLurker.Core/PoeLurker.Core.csproj` and `src/PoeLurker.UI/PoeLurker.UI.csproj`) to `8.5.0` in the same change, but only after 8.5.0 is available on NuGet.
- **REQ-018**: While `ItemAlertEnabled` is `false`, the Item Alerts tab shows a hint above the sliders: "Item Alert is off. These thresholds only affect the item overlay highlight. Turn on Item Alert in the Notification tab to hear alerts." (D-010).
  - The hint binds `Visibility` to a new `SettingsViewModel.IsItemAlertDisabled` property (`!ItemAlertEnabled`) through the existing `BooleanToVisibilityConverter`. No new converter is added.
  - The `ItemAlertEnabled` setter and `OnActivatedAsync` raise `NotifyOfPropertyChange(nameof(IsItemAlertDisabled))`, so the hint follows the toggle live and after changes made in the build overlay. This is the only change to `ItemAlertEnabled` (see CON-006).
  - The sliders stay enabled while Item Alert is off, because they still drive the overlay highlight.

## Constraints

- **CON-001**: With both thresholds at 60%, the alert and the overlay highlight give the same result for every item. Results match 8.4.2 except for items that passed R2 through the sum while one weight was below 0.60, which are no longer good (D-011), and items with chaos resistance, which now reach the resistance threshold more easily (D-012).
- **CON-002**: Do not copy, decompile or re-implement the `IsGood` scoring in Poe-Lurker. Do not add WPF or Caliburn.Micro concerns to the package.
- **CON-003**: Do not reuse version `8.4.2` for new package code. Keep both Poe-Lurker `PackageReference` versions identical.
- **CON-004**: Follow Caliburn.Micro conventions. Use explicit bindings only where conventions do not apply. Do not add code-behind to `SettingsView`.
- **CON-005**: The new tab fits the fixed 800×450 Settings window at 100%, 125% and 150% display scaling, without clipping or a scrollbar.
- **CON-006**: Do not change the Notification tab, the Item Alert toggle and volume, `SoundService`, or the build overlay's Item Alert controls. The only exception is the extra change notification in `SettingsViewModel.ItemAlertEnabled` (REQ-018).

## Interfaces and data contracts

### Package API (8.5.0)

```csharp
namespace PoeLurker.Patreon.Models;

public sealed class ItemScoreOptions { /* REQ-001 */ }

public abstract class PoeItem
{
    public bool IsGood();                                  // same signature, now a wrapper (REQ-003)
    public virtual bool IsGood(ItemScoreOptions options); // new (REQ-002)
}

public class Boots : PoeItem
{
    public override bool IsGood(ItemScoreOptions options)
        => base.IsGood(options) && AffixService.MovementSpeedAffix(this) != null;
}
```

`IsGood()` is non-virtual from 8.5.0 (D-008). This only breaks subclasses outside the package, and Poe-Lurker has none.

### Settings

| UI value (`SettingsViewModel`, `int`) | Stored value (`Settings`, `double`) | Default | Range | Step |
| --- | --- | --- | --- | --- |
| `ItemAlertResistanceThreshold` | `ItemAlertResistanceThreshold` | 60 / `0.60` | 0-100 / `0.0`-`1.0` | 5 / `0.05` |
| `ItemAlertLifeThreshold` | `ItemAlertLifeThreshold` | 60 / `0.60` | 0-100 / `0.0`-`1.0` | 5 / `0.05` |

`Settings.json` example:

```json
{
  "ItemAlertEnabled": true,
  "ItemAlertVolume": 0.5,
  "ItemAlertResistanceThreshold": 0.6,
  "ItemAlertLifeThreshold": 0.6
}
```

### Rule examples

`r` is the resistance weight (chaos resistance counts 2.5 times in it; D-012), `l` the life weight, `RT` the resistance threshold and `LT` the life threshold. "R1 eligible" means the item is detailed, has an open prefix and has no life prefix.

| r | l | RT | LT | R1 eligible | Good? | Why |
| --- | --- | --- | --- | --- | --- | --- |
| 0.65 | 0.00 | 0.60 | 0.60 | yes | yes | R1: 0.65 ≥ 0.60 (today's behavior) |
| 0.65 | 0.00 | 0.70 | 0.60 | yes | no | R1: 0.65 < 0.70; R2: 0.00 < 0.60 |
| 0.50 | 0.75 | 0.60 | 0.60 | no | no | R2: 0.50 < 0.60 (good in 8.4.2, where 1.25 ≥ 1.20; D-011) |
| 0.65 | 0.75 | 0.60 | 0.60 | no | yes | R2: 0.65 ≥ 0.60 and 0.75 ≥ 0.60 |
| 0.65 | 0.75 | 0.60 | 0.80 | no | no | R2: 0.75 < 0.80 |
| 0.30 | 0.40 | 0.30 | 0.30 | no | yes | R2: 0.30 ≥ 0.30 and 0.40 ≥ 0.30 |

### Edge cases

- **Both thresholds at 0%**: R2 is always met, because both weights are at least 0, so every scored item is good. The alert plays for every identified item that reaches the scorer. This is allowed, and the tab description warns that lower values alert more often.
- **Both thresholds at 100%**: Only items at or above the level caps for resistances and life, and jackpot items, are good.
- **Out-of-range or `NaN` value in the file**: `SettingsService` clamps it or uses the default (REQ-007). The slider shows the corrected value.
- **Value off the 5% step in the file** (for example `0.62`): The scorer uses `0.62`, and the slider shows 62 until the user moves it. Moving it snaps to a multiple of 5.
- **Boots**: The thresholds apply, and the movement-speed requirement still applies.
- **Jackpot items**: Still good, whatever the thresholds.
- **Items that are not detailed**: R1 does not apply, as today. R2 applies with the configured thresholds.
- **Settings closed without clicking Save**: As with other settings, the values were written to the service live, and `OnDeactivateAsync` saves them.

## Acceptance criteria

### Part A

- **AC-001** (REQ-001, REQ-002, REQ-003, CON-001): Given sample items scored through `PoeLurker.Patreon.Console`, when each is scored with `IsGood()` and with `IsGood(ItemScoreOptions.Default)`, then both results are equal. They also equal the 8.4.2 result, except for items with one weight below 0.60 that passed 8.4.2 R2 through the sum, which are now not good (D-011), and items with chaos resistance, which can now be good where 8.4.2 said not good (D-012).
- **AC-002** (REQ-002): Given an R1-eligible item with `r = 0.65` and `l = 0`, then `IsGood(new() { ResistanceThreshold = 0.70 })` is `false` and `IsGood(new() { ResistanceThreshold = 0.60 })` is `true`.
- **AC-003** (REQ-002): Given an item that is not R1-eligible, with `r = 0.65` and `l = 0.75`, then it is good with thresholds 0.60/0.60, not good with `LifeThreshold = 0.80`, and not good with `ResistanceThreshold = 0.70`. Given `r = 0.50` and `l = 0.75` (good in 8.4.2), then it is not good with thresholds 0.60/0.60 (D-011).
- **AC-004** (REQ-003): Given boots that pass R2, then `IsGood(options)` is `false` without a movement-speed affix and `true` with one.
- **AC-005** (REQ-005): `PoeLurker.Patreon.csproj` declares version `8.5.0`, and building produces `PoeLurker.Patreon.8.5.0.nupkg`.

### Part B

- **AC-006** (REQ-006, REQ-015): Given a `Settings.json` without the new properties, when the app starts, then the Item Alerts tab shows Resistance threshold 60% and Life threshold 60%.
- **AC-007** (REQ-007, REQ-008): Given a `SettingsService` with a stored threshold of `1.5`, `-0.2` or `NaN`, then the getter returns `1.0`, `0.0` or `0.60`, respectively. Setting `1.5` stores `1.0`. `ItemScoreOptions` reflects the clamped values.
- **AC-008** (REQ-011, REQ-012, CON-005): Given the Settings window is open, then an **Item Alerts** tab appears directly after **Notification**. It has two sliders (0-100, step 5, each showing a percent value), a description and a **Reset to defaults** button. Nothing is clipped at 100%, 125% or 150% scaling.
- **AC-009** (REQ-009, REQ-013): Given Item Alert is on and an item that alerts at 60/60 (for example a rare with `r` and `l` each between 0.60 and 0.70), when Life threshold is raised to 70% in Settings, then identifying the same item plays no alert, without saving or restarting. When the threshold is set back to 60%, then the alert plays again.
- **AC-010** (REQ-010): Given the same item and settings as AC-009, then the item overlay shows its good highlight exactly when the alert would play.
- **AC-011** (REQ-014): Given thresholds of 40% and 80%, when **Reset to defaults** is clicked, then both sliders show 60%, the button becomes disabled, and `Modified` is set.
- **AC-012** (REQ-015, REQ-016): Given the thresholds were changed to 45% and 70%, when Settings is closed and the app restarts, then the tab shows 45% and 70%, and `Settings.json` stores `0.45` and `0.7`.
- **AC-013** (CON-001): Given both thresholds at 60%, then, for a set of known items, the alert and the overlay highlight agree: items that pass R1, are jackpots, or have both weights at or above 0.60 are good, and items that passed 8.4.2 R2 only through the sum are not good (D-011). An item whose resistance weight reaches 0.60 only when chaos counts 2.5 times is good (D-012).
- **AC-014** (REQ-017, CON-003): Both Poe-Lurker csproj files reference `PoeLurker.Patreon` `8.5.0`.
- **AC-015** (REQ-018): Given Item Alert is off, when the Item Alerts tab is opened, then the hint is visible and the sliders are still usable. When Item Alert is turned on (on the Notification tab or in the build overlay) and the tab is shown again, then the hint is hidden.

## Validation

- **Part A** (package repo): build `src/PoeLurker.Patreon`, then score sample clipboard items through `src/PoeLurker.Patreon.Console` with default and custom options for AC-001 to AC-004. The package repo has no test project, and adding one is optional.
- **Part B** (this checkout), after 8.5.0 is on NuGet:

  ```powershell
  dotnet restore Lurker.sln -r win-x64
  dotnet build Lurker.sln -c Release --no-restore
  dotnet test Lurker.sln -c Release --no-build --no-restore
  ```

- Add `SettingsService` tests to `tests/PoeLurker.Core.Tests/ServiceTests.cs`, using the internal `SettingsService(Settings, Action)` constructor, for AC-007.
- There is no UI test project. Check AC-006, AC-008 to AC-013 and AC-015 manually on Windows with Path of Exile running: identify known items with Item Alert on, and open the item overlay on them.

## Decisions

The user confirmed these on 2026-12-03.

- **D-001: Meaning of the settings.** Two thresholds. The resistance threshold replaces `WeightThresold` in R1, and R2 compares against the sum of both thresholds. Defaults of 60% reproduce today's behavior. D-011 supersedes the R2 part.
- **D-002: Unit and range.** Percent sliders, 0-100, in steps of 5.
- **D-003: Overlay.** The thresholds also drive the item overlay's good highlight (`ItemOverlayViewModel.IsGood`).
- **D-004: Placement.** A new **Item Alerts** tab after **Notification**. The Item Alert toggle, volume and custom sound stay on the Notification tab.
- **D-005: Chaos factor.** `ChaosResistanceWeight` is not exposed. Its value changed from 0.5 to 2.5 (D-012).
- **D-006: Reset.** The tab has a **Reset to defaults** button.

The user resolved these open questions on 2026-12-03.

- **D-007 (was OQ-001): API shape.** The package exposes the thresholds through the `IsGood(ItemScoreOptions)` overload (REQ-001 to REQ-003), not a static settable default.
- **D-008 (was OQ-002): Version.** The package version is `8.5.0` (REQ-005, REQ-017). It includes D-011, D-012 and the non-virtual `IsGood()`: the parameterless `IsGood()` is no longer `virtual`, so subclasses override only `IsGood(ItemScoreOptions)` and both overloads always agree (REQ-003). Interim local builds with higher version numbers were never published.
- **D-009 (was OQ-003): Labels.** The sliders read "Resistance threshold" and "Life threshold" (REQ-011).
- **D-010 (was OQ-004): Item Alert off.** The Item Alerts tab shows a hint while Item Alert is off (REQ-018).

The user changed rule R2 on 2026-12-03.

- **D-011: Separate thresholds.** R2 checks resistance and life separately, and both must pass: `resistanceWeight >= ResistanceThreshold` and `lifeWeight >= LifeThreshold`. This replaces the summed comparison of D-001 (`resistanceWeight + lifeWeight >= ResistanceThreshold + LifeThreshold`), so each slider means what its label says and a strong weight no longer makes up for a weak one. R1 (resistances alone, with an open prefix and no life prefix) and the jackpot rules do not change. At the 60% defaults, items that passed 8.4.2 R2 only through the sum are no longer good. The change ships in `PoeLurker.Patreon` 8.5.0 (REQ-002, REQ-005).

The user changed the chaos weight on 2026-12-03, first to 2.0, then to 3.0, and finally to 2.5.

- **D-012: Chaos counts 2.5 times.** `ChaosResistanceWeight` changes from `0.5` to `2.5`: the resistance total is `TotalElementalResistance + (TotalChaosResistance * 2.5)`, plus the open-suffix bonus. Chaos resistance now raises the resistance weight five times as much as in 8.4.2, for both R1 and R2. For example, the sample helmet used to check the package scores a resistance weight of 108/135 = 0.80. It stays hard-coded in the package and is not a setting (D-005). The max resistance tables, thresholds and other rules do not change. The change ships in `PoeLurker.Patreon` 8.5.0.

- **D-013: Shift+Click copy for Item Alert.** Item Alert scores the item text that Poe Lurker copies when the player Shift+Clicks an item. The gate in `MouseLurker.MouseHook_LeftButtonUp` used to copy only when Map or Search was enabled; it now also passes when `ItemAlertEnabled` is true. This is intentional. Players who turned off Map and Search still get the copy while Item Alert is on, which is the default. Turning Item Alert off restores the old behavior. `MouseLurker_MouseLeftButtonUp` and the item overlay's click behavior do not change.

## Open questions

None.

## Related code and documents

- Package repo `C1rdec/Poe-Lurker-Patreon`:
  - `src/PoeLurker.Patreon/Models/PoeItem.cs`: `WeightThresold` (L11), `ChaosResistanceWeight` (L12), `IsGood` (L237-L263)
  - `src/PoeLurker.Patreon/Models/Boots.cs`: `IsGood` override (L47)
  - `src/PoeLurker.Patreon/PoeLurker.Patreon.csproj`: `<Version>` (L8)
  - `src/PoeLurker.Patreon.Console/Program.cs`: scoring harness
- [MouseLurker.cs](../src/PoeLurker.Core/MouseLurker.cs): `MouseHook_LeftButtonUp` Shift+Click gate (D-013)
- [ShellViewModel.cs](../src/PoeLurker.UI/ViewModels/ShellViewModel.cs): `ItemIdentified` (L777), `ShowItem` (L812-L833)
- [ItemOverlayViewModel.cs](../src/PoeLurker.UI/ViewModels/ItemOverlayViewModel.cs): constructor (L35), `IsGood` (L69)
- [ItemOverlayView.xaml](../src/PoeLurker.UI/Views/ItemOverlayView.xaml): good-highlight trigger (L18)
- [SettingsView.xaml](../src/PoeLurker.UI/Views/SettingsView.xaml): Notification tab (L126-L310), Hotkey tab (L311)
- [SettingsViewModel.cs](../src/PoeLurker.UI/ViewModels/SettingsViewModel.cs): `ItemAlertEnabled` (L644), `ItemAlertVolume` (L797), `OnActivatedAsync` (L1407), `SettingsViewModel_PropertyChanged` (L1531)
- [SettingsService.cs](../src/PoeLurker.Core/Services/SettingsService.cs): internal test constructor (L39), `ItemAlertEnabled` (L295), `ItemAlertVolume` (L423)
- [Settings.cs](../src/PoeLurker.Core/Models/Settings.cs): constructor defaults (L22-L49)
- [SettingsFile.cs](../src/PoeLurker.Core/Models/SettingsFile.cs): `Settings.json` persistence
- [ServiceTests.cs](../tests/PoeLurker.Core.Tests/ServiceTests.cs): `SettingsService` test pattern
- [PoeLurker.Core.csproj](../src/PoeLurker.Core/PoeLurker.Core.csproj) and [PoeLurker.UI.csproj](../src/PoeLurker.UI/PoeLurker.UI.csproj): `PoeLurker.Patreon` 8.4.2
- [spec-build-details-item-alert.md](spec-build-details-item-alert.md): Item Alert toggle and volume
