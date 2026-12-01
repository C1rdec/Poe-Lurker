---
name: poe-lurker-release
description: Use when changing Poe Lurker versioning, AppVeyor builds, Velopack packaging or updates, installer artifacts, signing, publishing, or update UI and restart behavior.
---

# Poe Lurker Release and Updates

Use these entry points:

- `appveyor.yml`: Release publish, `vpk pack`, installer naming, artifacts, and SignPath deployment.
- `src/PoeLurker.UI/PoeLurker.UI.csproj`: target framework, version metadata, runtime, and package references.
- `src/PoeLurker.UI/AppBootstrapper.cs`: `VelopackApp.Build().Run()` and startup update checks.
- `src/PoeLurker.UI/Helpers/PoeLurkerUpdateManager.cs`: GitHub release source, check, download, progress, apply, and restart.
- `ShellViewModel`, `SettingsViewModel`, `UpdateWindowViewModel`, and `UpdateViewModel`: update orchestration and user-visible states.
- `global.json`: required SDK selection and roll-forward behavior.

Keep the package ID (`PoeLurker`), main executable, installer filename, GitHub source, and CI artifact paths aligned. Treat signing credentials and webhook configuration as secrets; never copy, print, rotate, or replace them unless explicitly requested.

Preserve the distinction between checking, downloading, applying/restarting, success display, and the no-update path. Do not make local builds publish or deploy. For release changes, validate the relevant project build first, then inspect the exact AppVeyor/Velopack command path; state clearly when packaging, signing, or deployment was not run.
