# Copilot Instructions

## Project Guidelines
- When changing WPF Views in this repo, apply Caliburn.Micro conventions and check whether corresponding ViewModel cleanup is needed.

## Context efficiency

- Use the relevant skill's entry points; search `src` by symbol when needed.
- Read targeted methods and direct callers before expanding. Avoid scanning assets, generated output, or unrelated features.
- Make the smallest coherent change and reuse existing patterns. Do not introduce speculative abstractions or unrelated refactors.
- Validate the affected behavior first. Keep summaries short and state which checks were not run.
- This is a Windows WPF solution (`Lurker.sln`); respect `global.json` (.NET SDK 10.0.301). Tests live in `tests/PoeLurker.Core.Tests` (Core only; there is no UI test project).

## Build and verify

Same commands as `appveyor.yml`:

```powershell
dotnet restore Lurker.sln -r win-x64
dotnet build Lurker.sln -c Release --no-restore
dotnet test Lurker.sln -c Release --no-build --no-restore
```

## Agent skills

`.github/skills` (Copilot) is canonical; `.agents/skills` (Codex) is a mirror. After editing a skill, run `.github/scripts/sync-skills.ps1` (use `-Check` to detect drift). Use relative links between skills.
