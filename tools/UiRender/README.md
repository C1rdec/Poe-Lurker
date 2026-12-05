# UiRender

Renders a `PoeLurker.UI` view offscreen to PNG with `RenderTargetBitmap`, so UI changes can be checked without Path of Exile or a visible window. App styles (MahApps Dark.Crimson, Fontin) are loaded from `src/PoeLurker.UI/App.xaml` without starting the Caliburn bootstrapper.

```powershell
dotnet run --project tools/UiRender -c Release -- --view SettingsView --tab ItemAlerts --crop "Resistance threshold"
```

PNGs are written to `tools/UiRender/output/` (git-ignored) as `<View>-<Tab>.png` and `<View>-<Tab>@2x.png`.

Options: `--view`, `--tab`, `--out`, `--width`, `--height`, `--scale 1,2`, `--crop <text>`, `--wait <ms>`, `--list`, `--help`.

Views bind to stand-ins in `SampleViewModels.cs`; add one there to render another view with data. Views without a sample render with empty bindings.

The project is intentionally not part of `Lurker.sln`, so CI and releases do not build it.

Agents: see the [UiRender skill](../../.github/skills/poe-lurker-ui-render/SKILL.md) for the runtime check workflow.
