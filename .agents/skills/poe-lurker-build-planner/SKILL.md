---
name: poe-lurker-build-planner
description: Use when working on Poe Lurker build import, Path of Building decoding, passive trees, gems, build selection, file watching, or Path of Exile 2 official Build Planner synchronization.
---

# Poe Lurker Build Planner

Start with the narrowest relevant entry point:

- `src/PoeLurker.Core/Services/PathOfBuildingService.cs`: validate, decode, and encode PoB values; load gem, unique, and node data; convert builds for the official planner through `AddToPlanner` and `ConvertToOfficialBuild`.
- `src/PoeLurker.Core/Services/BuildService.cs`: enumerate and load local PoB builds; forward selected builds to the planner.
- `src/PoeLurker.UI/ViewModels/BuildViewModel.cs`: import, select, initialize, watch, and refresh builds; update the planner through `UpdatePlannerBuild`.
- `BuildSelectorViewModel`, `BuildDetailsViewModel`, and `BuildConfigurationViewModel`: selection and user-facing build or tree state.
- `Core/Models/Build.cs`, `SkillTreeInformation.cs`, and `OfficialBuild.cs`: persisted and converted data shapes.

Preserve selected versus default skill-tree semantics and the include-inventory, include-passives, and include-skills options. Treat PoB XML/base64 input and official planner JSON as separate formats; change conversion only after tracing both sides. Keep file-watcher work off the UI thread and retain the existing debouncing/background-work behavior.

For mapping changes, verify both PoE 1 and PoE 2 assumptions instead of inventing gem, item, ascendancy, or passive identifiers. Prefer focused checks around `Decode`, `AddToPlanner`, and the affected ViewModel flow.
