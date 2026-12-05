---
name: poe-lurker-ui-render
description: Use to visually check a WPF View change at runtime without Path of Exile or a visible window, by rendering it offscreen to PNG with tools/UiRender (Settings tabs, labels, fonts, spacing, styles). Use after editing XAML or styles and before reporting UI work as done.
---

# UiRender Runtime Check

`tools/UiRender` renders a `PoeLurker.UI` View offscreen with `RenderTargetBitmap` and saves PNGs. It loads the real `App.xaml` resources (MahApps Dark.Crimson, Fontin via `pack://application:,,,/Assets/#Fontin`) without the Caliburn `AppBootstrapper`, then binds the View to a stand-in ViewModel with `ViewModelBinder.Bind`, so `x:Name` conventions apply as in the app.

Use it when a change affects how a View looks: XAML layout, styles, fonts, text, visibility, or tab content. It does not exercise services, game events, overlays docked to the game window, or real ViewModel logic. For those, use the unit tests and the owning skill, for example [the WPF overlay skill](../poe-lurker-wpf/SKILL.md).

## Run

```powershell
dotnet build tools/UiRender/UiRender.csproj -c Release
dotnet run --project tools/UiRender -c Release --no-build -- --view SettingsView --tab ItemAlerts --crop "Resistance threshold"
```

The project references `src/PoeLurker.UI` via ProjectReference, so building it also rebuilds the app. It is intentionally not in `Lurker.sln`, so CI and releases never build it. Do not add it there.

| Option | Meaning |
|---|---|
| `--view <Name>` | View type in `PoeLurker.UI.Views` (default `SettingsView`). `--list` prints the renderable Views. |
| `--tab <Name>` | Selects a `TabItem` by `Tag` (for example a `SettingsTab` value) or header without spaces. An unknown tab fails and lists the valid tabs. `SettingsView` defaults to `ItemAlerts`. |
| `--out <Dir>` | Output folder. Defaults to `tools/UiRender/output/`, which is git-ignored. |
| `--scale 1,2` | Render scales. Files are named `<View>-<Tab>.png`, `<View>-<Tab>@2x.png`. |
| `--crop <Text>` | Also saves `<View>-<Tab>-crop@<max>x.png` around the panel holding the visible `Label`/`TextBlock` with exactly this text. |
| `--width`, `--height` | Override the window size. Non-window Views are hosted at 800x450 by default. |
| `--wait <ms>` | Settle time for layout and the tab slide animation (default 1500). |

Exit code 1 with an `ArgumentException` means a bad view, tab or crop target. Fix the argument rather than ignoring it.

## Verify

1. Render the affected View and tab at `--scale 1,2`, plus a `--crop` on the changed text when the change is small.
2. Open the PNGs with the image viewer tool and check the change itself: text, font family (Fontin vs. Segoe UI fallback), weight, color, alignment, clipping, overlap.
3. Report what was rendered, which stand-in values were used, and any caveat below. Never commit PNGs.

## Add a View, tab or sample ViewModel

- Tabs need no code: any `TabItem` with a `Tag` or header is selectable.
- Add stand-in data in `tools/UiRender/SampleViewModels.cs`: map the View name in `SampleViewModels.Create`, and optionally a default tab in `DefaultTab`.
- A stand-in is a `PropertyChangedBase` exposing the members the View binds to. Give bound properties a setter: Caliburn binds `x:Name` controls TwoWay, and controls such as `ToggleSwitch.IsOn` bind TwoWay by default, so a getter-only property throws on `Show()`.
- Prefer real defaults from the source (for example `ItemScoreOptions.DefaultResistanceThreshold`) over invented values.
- Views without a stand-in still render, with empty bindings.

## Caveats

- Values come from the stand-in, not the user's settings. Bindings it lacks fall back to control defaults, so hidden-by-default elements may show.
- The window is never activated, so the MahApps title bar draws in its inactive grey.
- Pack URIs resolve against PoeLurker through private WPF members (`Application._resourceAssembly`, `BaseUriHelper.ResourceAssembly`). If a WPF update renames them, the tool fails at startup instead of silently falling back to Segoe UI.
