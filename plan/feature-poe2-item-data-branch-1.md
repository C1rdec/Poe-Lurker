---
goal: Publish reviewed PoE 2 item catalogs by manual branch push after one loader release
date_created: 2026-12-24
status: Planned
---

# Load PoE 2 item data from a manually maintained branch

## Outcome and scope

Ship a loader that checks `poe2-item-data/ItemData.json` at startup. A reviewed branch push can then update item data for existing installs of that release. Keep an embedded fallback and a validated local cache. Preserve the current JSON format and the normal filter apply flow. [Approved specification](../spec/spec-poe2-item-data-branch.md)

## Phase 1. Load and refresh the catalog

| Task | Change | Depends on | Coverage | Verification |
| --- | --- | --- | --- | --- |
| TASK-001 | In [ItemBaseTypes.cs](../src/PoeLurker.UI/Services/ItemBaseTypes.cs), extract the existing JSON reader into a shared parse-and-validate path for the embedded file, cached file, and download. Represent each accepted catalog as one immutable snapshot containing the version and lookups. Keep the existing classification and rule logic and bind each lookup to its snapshot, including weapon handedness. Compare full numeric `gameVersion` values in the catalog loader. The guide age check continues to use its existing release comparison. | | REQ-002, REQ-003, REQ-004 | Parse the checked-in catalog and a fixture with name-only entries. Reject malformed JSON, missing collections, duplicate or blank names, bad class references, and invalid equipment metadata. Verify version ordering across the fourth component. |
| TASK-002 | Add a catalog loader in `src/PoeLurker.UI/Services/ItemDataLoader.cs` (new). Use `%LOCALAPPDATA%\PoeLurker\poe2-item-data.json` for the cache, following [FilterEconomyCache.cs](../src/PoeLurker.Core/Services/FilterEconomyCache.cs) for its directory and temporary-file replacement pattern. Start with the newest valid bundled or cached snapshot and prefer the cache on a tie. Fetch the GitHub raw URL with the app HTTP client and a bounded, cancellable request. Accept a valid equal or newer catalog and publish it atomically in memory. Skip replacement for unchanged content so ordinary startup checks leave the filter's current state alone. Persist accepted data atomically, log failures, and keep the accepted snapshot usable in memory if persistence fails. | TASK-001 | REQ-002, REQ-003 | Exercise cache selection, a stalled or failed request, an invalid response, a same-version correction, and an unwritable cache directory. Confirm the last good cache stays readable after failure. |
| TASK-003 | Wire the loader into [AppBootstrapper.cs](../src/PoeLurker.UI/AppBootstrapper.cs) after the single-instance check. Initialize the local snapshot before consumers first read the catalog. Start one background request without delaying the shell on GitHub. Observe failures and tie cancellation to app shutdown. | TASK-002 | REQ-002, REQ-003 | Start with GitHub delayed and use the shell and filter editor while the request is pending. Exit during the request and verify clean shutdown. |

**Exit check.** The app starts with local data, activates a valid branch response in the running session, and starts offline with its last good catalog.

## Phase 2. Integrate catalog consumers

| Task | Change | Depends on | Coverage | Verification |
| --- | --- | --- | --- | --- |
| TASK-004 | In [ItemFilterService.cs](../src/PoeLurker.UI/Services/ItemFilterService.cs), capture the active snapshot when `SaveSelectedFilterAsync` creates its `FilterSelection`. Build armour and weapon rules and validate economy base types using that snapshot. Compare edits and player or build changes against the captured snapshot inside the existing save guards. Include catalog identity in the saved selection so `IsSelectedFilterCurrent` can detect a changed catalog even if only economy eligibility changed or `gameVersion` stayed the same. Preserve the existing save lock, stale-selection checks, and write/apply behavior. A refresh must never invoke save or apply by itself. | TASK-001 | REQ-004 | Swap catalogs during a delayed save and confirm the output uses names from a single snapshot. Apply again through the normal UI and confirm it uses the new data. Cover a same-version correction that changes economy eligibility alone. |
| TASK-005 | Route new lookups in [ItemFilterCompletionProvider.cs](../src/PoeLurker.UI/Controls/ItemFilterCompletionProvider.cs) through the active snapshot. In [BuildViewModel.cs](../src/PoeLurker.UI/ViewModels/BuildViewModel.cs) and [BuildDetailsViewModel.cs](../src/PoeLurker.UI/ViewModels/BuildDetailsViewModel.cs), update catalog-derived weapon and armour inference, the weapon picker, guide patch state, and apply eligibility when the active catalog changes. Use UI-thread notifications for active surfaces and initialize reopened surfaces from the current snapshot. Preserve explicit overrides, the selected guide variant, and unsaved editor text. Keep this update out of `UpdateBuildDetailsAndFilter`'s automatic apply path. If subscribing from an active view model, release the subscription at deactivation. | TASK-003, TASK-004 | REQ-004 | With Build View open during refresh, check that later lookups and normal Apply use the new data. Reopen the view and verify the same behavior. Confirm the selection and draft survive the update and the app sends no filter command on refresh. |

**Exit check.** Build and filter consumers see the refreshed data, and each normal filter generation uses a consistent catalog.

## Phase 3. Verify and prepare the manual rollout

| Task | Change | Depends on | Coverage | Verification |
| --- | --- | --- | --- | --- |
| TASK-006 | Use the [existing item-data update guide](../.agents/skills/poe-lurker-update-item-data/SKILL.md) as the basis for `src` catalog maintenance and manual publishing instructions. Add its canonical copy at `.github/skills/poe-lurker-update-item-data/SKILL.md` (new), then sync it to `.agents/skills` after checking for unrelated mirror drift. Document validation against the target ExileData export, the branch commit and push, and a launch check after GitHub serves the file. Keep the bundled seed up to date when preparing a normal app release. | TASK-001 | REQ-001 | Walk through a patch update using the documented paths and verify that a compatible update requires only the branch push. |
| TASK-007 | Restore and build with the SDK pinned in [global.json](../global.json), run the existing Core tests, and exercise the Windows checks below. Record actual outcomes separately from this plan. | TASK-003, TASK-004, TASK-005 | AC-002, AC-003, AC-004, AC-005 | Confirm the Release build and Core suite pass, and complete the offline, fault, version, and in-game cases. |
| TASK-008 | Before the one-time loader release, manually seed `C1rdec/Poe-Lurker` branch `poe2-item-data` with the reviewed `ItemData.json` at its root. Verify the raw URL serves the seed and the release candidate can read it. Verify the manual update path with the same candidate build when the next reviewed patch catalog is available. Release through the normal Poe Lurker process. | TASK-006, TASK-007 | REQ-001, AC-001 | Confirm a compatible branch-only update reaches the same installed build after relaunch. Use a controlled endpoint to rehearse this before release if the live branch has no reviewed successor yet. |

**Exit check.** The seed is accessible before the loader ships, and a maintainer can publish the next compatible catalog manually.

## Verification

Use the repository build and test commands. The solution has Core tests. Exercise startup and the WPF behavior through the running Windows app with a PoE 2 client for filter application. [Lurker.sln](../Lurker.sln)

```powershell
dotnet restore Lurker.sln -r win-x64
dotnet build Lurker.sln -c Release --no-restore
dotnet test Lurker.sln -c Release --no-build --no-restore
```

| Acceptance | Proposed check |
| --- | --- |
| AC-001 | Verify the raw URL after the reviewed manual push. Relaunch the same build and observe the changed catalog. |
| AC-002 | Delay a valid response and use the app while it waits. Restart offline after acceptance and check the cache. Repeat without a cache and confirm the bundled data is usable. |
| AC-003 | Simulate timeout or HTTP failure, malformed JSON, missing collections, and a corrupt cache. Verify the fallback for each. With cache writes denied, confirm the new catalog works for the session and the previous usable cache remains intact. |
| AC-004 | Serve an equal-version correction, a newer fourth-component version, and then an older version. Check both runtime data and the cached file after each case. |
| AC-005 | Refresh with added and renamed bases and changed armour and weapon metadata. Check editor completion, build inference, and the guide notice. Delay a normal filter save across the refresh. Inspect the output for consistent build and economy rules, then apply again and verify the game loads the updated `Poe-Lurker.filter`. Confirm the refresh itself sends no apply command. |
