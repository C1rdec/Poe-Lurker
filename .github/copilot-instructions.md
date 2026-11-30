# Copilot Instructions

## Project Guidelines
- When changing WPF Views in this repo, apply Caliburn.Micro conventions and check whether corresponding ViewModel cleanup is needed.

## Context efficiency

- Use the relevant skill's entry points; search `src` by symbol when needed.
- Read targeted methods and direct callers before expanding. Avoid scanning assets, generated output, or unrelated features.
- Make the smallest coherent change and reuse existing patterns. Do not introduce speculative abstractions or unrelated refactors.
- Validate the affected behavior first. Keep summaries short and state which checks were not run.
- This is a Windows WPF solution (`Lurker.sln`); respect `global.json`. No test project exists in this snapshot, so do not invent one.
