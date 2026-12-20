---
title: Mobalytics as a Poe Lurker build source
date_created: 2026-12-20
last_updated: 2026-12-20
status: Approved
---

# Mobalytics as a Poe Lurker build source

## Overview

Poe Lurker currently discovers local Path of Building (PoB) XML files, associates a selected build with a character, synchronizes the selected configuration to the official Path of Exile 2 Build Planner, and derives weapon and armour filter preferences from the build.

Players should also be able to import a public Mobalytics PoE 2 guide by URL and use it through the same build selector. A guide can contain multiple leveling and endgame variants and can omit its PoB code. Mobalytics provides a native Build Planner export for individual variants and structured equipment, passive tree and skill data through GraphQL.

The original guide URL must be saved with the imported build so the player can return to the guide and refresh its content after restarting Poe Lurker.

### Scope

- Import, store, select, refresh and reopen public Mobalytics PoE 2 guides.
- Support the official Build Planner, build variants, build details, weapon highlighting and attribute-based armour highlighting.
- Preserve existing local PoB builds, character associations, filter rules and planner sync options.
- Work offline with previously imported guides.

PoE 1 Mobalytics guides, private guides, Mobalytics account authentication, automatic background polling, replacing the selected NeverSink filter with a guide's loot filter, and implementing a PoB combat calculation engine are outside the initial scope.

## Current behavior

- [BuildService](../src/PoeLurker.Core/Services/BuildService.cs) enumerates local PoB XML files and obtains their data from [PathOfBuildingService](../src/PoeLurker.Core/Services/PathOfBuildingService.cs).
- [BuildSelectorViewModel](../src/PoeLurker.UI/ViewModels/BuildSelectorViewModel.cs) searches and pages the available builds.
- [BuildViewModel](../src/PoeLurker.UI/ViewModels/BuildViewModel.cs) manages build selection, background synchronization, file watching and character transitions.
- [Player](../src/PoeLurker.Core/Models/Player.cs) persists the selected build path, PoB tree index and weapon class override.
- [Build](../src/PoeLurker.Core/Models/Build.cs) exposes the build class, ascendancy, skills, unique items, configurations, calculated attributes and equipped weapons.
- [ItemBaseTypes](../src/PoeLurker.UI/Services/ItemBaseTypes.cs) resolves weapon classes and armour base attributes. [ItemFilterService](../src/PoeLurker.UI/Services/ItemFilterService.cs) generates filter rules from those preferences.
- The registered [MobalyticsService](../src/PoeLurker.Core/Services/MobalyticsService.cs) retrieves an optional PoB code from a featured-guide URL. The service needs the additional guide and variant export operations.

## Requirements

| ID | Requirement |
| --- | --- |
| REQ-001 | Add an **Import Mobalytics build** action to the existing build selector, available in PoE 2 even when there are zero builds. The player can paste a public guide URL, start import, see progress and cancel. Validation and API errors appear in the import UI. |
| REQ-002 | Support HTTPS featured-guide URLs under `/poe-2/builds/<slug>` and public profile-guide URLs under `/poe-2/profile/<profile>/builds/<slug>`. Validate the host and route before contacting the API. Accept ordinary trailing slashes, query strings and fragments. Store the validated original URL, including its query and fragment, and derive a canonical guide URL for API lookup. |
| REQ-003 | Retrieve the guide document and its ordered, named variants through the existing Mobalytics HTTP service. Each selectable variant has its own native Build Planner export. An absent, blank or invalid PoB code is an ordinary supported input. |
| REQ-004 | Persist one local Poe Lurker build record per Mobalytics document ID. The durable record contains its original URL, canonical URL, document ID, name, class, ascendancy, source timestamp, last successful import timestamp, stable variant IDs, names, native exports and the relevant metadata for filter inference and build details. Reimporting the same document updates that record. |
| REQ-005 | Include imported guides in the existing searchable, paginated build list with a Mobalytics source indicator. A successful import selects the guide for the character or pending new-character context that initiated the import if that context is still current. A guide can be selected, deselected and restored after restarting the application. The list remains usable when no local PoB installation or Builds folder exists. |
| REQ-006 | Place an **Open guide** icon at the bottom-right corner of the build portrait that opens the stored original URL in the default browser. The icon's context menu provides the refresh and cancellation actions. The icon tooltip identifies the source, selected variant and available refresh status. |
| REQ-007 | Integrate Mobalytics with the existing configuration selector. Display variant names in the published guide order, persist the selected variant by its stable string ID for the character, and default to the first exportable variant in published order. A variant with no valid native export is unavailable for selection and is identified as such. |
| REQ-008 | Synchronize the selected variant's native export through Poe Lurker's existing managed `Poe Lurker.build` entry. Respect the Passives, Items and Skills sync toggles, preserve official field values and metadata, and retain the managed output name and existing planner status detection. |
| REQ-009 | Provide the existing build details and build-related features from the imported variant whenever matching data is available. Map the guide's class and ascendancy, skills and support gems, unique equipment and available passive configuration metadata into the common build model. Show unavailable computed values as unknown. |
| REQ-010 | Automatically derive one weapon class for the entire Mobalytics guide from the primary combat weapons of its exportable variants. Translate weapon class slugs into supported Poe Lurker classes, use the exportable variant with the most allocated passive points, and use published variant order to break ties. Display it in the shared weapon dropdown. |
| REQ-011 | Automatically derive one primary and optional secondary armour attribute preference for the entire Mobalytics guide. Infer the preference from the same most allocated variant using its passive attribute allocations, gem capacity and recommended armour bases. Display it in the shared read-only coloured circle indicator. |
| REQ-012 | Feed effective attributes and weapon class into the existing filter composition and application flow. Changing variants, character or overrides reevaluates the relevant rules and uses the existing save/apply behavior. Existing base filter, custom text, style, armour category, highlight toggles and item alerts retain their behavior. |
| REQ-013 | Persist per-character source-specific selection and overrides independently. Preserve legacy PoB path and tree-index associations. A Mobalytics guide selected before automatic character detection transfers through the existing pending selection flow. Manual character switches restore their own selections without transferring pending values. |
| REQ-014 | Keep the last successfully imported guide usable offline. On refresh, preserve the selected variant by ID when it still exists and recalculate its automatic filter preferences. If a previously selected variant was removed from the guide, select the new default exportable variant and inform the player. |
| REQ-015 | Complete imports and refreshes asynchronously with cancellable requests, bounded request time and safe cache replacement. Invalid responses, rate limits, unavailable exports, canceled operations and cache write failures leave the last valid stored guide and current build intact. A delayed result cannot replace another character's selection or a newer user selection. |

## Interfaces and data contracts

### Mobalytics GraphQL

Use the existing unauthenticated HTTP endpoint at `https://mobalytics.gg/api/poe-2/v1/graphql/query` with GraphQL variables, the established request headers and Poe Lurker's shared `HttpClient`. A browser runtime is unnecessary for the verified public requests.

| Operation | Contract |
| --- | --- |
| Resolve featured guide | `poe2.documents.userGeneratedDocumentBySlug(input: { slug, type: "builds" })` |
| Resolve public profile guide | `poe2.documents.userGeneratedDocumentBySlugifiedName(input: { slugifiedName, authorProfileName })`. Verify a representative public profile URL against the live endpoint during implementation. |
| Guide metadata | Document ID, status, title, tags, update time, optional `data.pobCode`, and `data.buildVariants.values`. |
| Variant names and order | `content` contains `NgfDocumentCmWidgetContentVariantsV1.data.childrenVariants` with ID, title and order. Join by string ID against the variant data. |
| Variant equipment | `equipment.mainHand` and `offHand` weapon sets, `commonItem.name`, `slug`, `itemClassSlug`, unique status, and armour slots. |
| Variant attributes | `passiveTree.attributeNodes { attribute nodeSlug }` and `skillGems.gemRequirements { str dex int }`. Attribute values may include `any` and either source may be absent. |
| Native export | `poe2.documents.userGeneratedDocumentById(input: { id }).data.exportToGame(variantId: $variantId)` returns a JSON string. |

Native export example query.

```graphql
query ExportBuild($input: Poe2UserGeneratedDocumentInputById!, $variantId: String!) {
  poe2 {
    documents {
      userGeneratedDocumentById(input: $input) {
        error
        errorMessage
        data {
          exportToGame(variantId: $variantId)
        }
      }
    }
  }
}
```

The verified export contains `name`, `ascendancy`, `passives`, `skills` and `inventory_slots`. It can be read using the existing [OfficialBuild](../src/PoeLurker.Core/Models/OfficialBuild.cs) contract. Preserve any additional fields returned by the API when materializing the native file. Excluded sections must be omitted using the same semantics as the current PoB export.

For a guide with several variants, persist each exportable variant's native JSON. Fetching an explicitly empty or unsupported variant may mark it unavailable while importing the other valid variants. A transport or unexpected response failure aborts the import or refresh. At least one valid native export is required to create a selectable guide.

### Persistent build record

Use a Poe Lurker-owned cache under the existing application data directory. A proposed location is `%APPDATA%/PoeLurker/Builds/Mobalytics/<document-id>.json`. The document ID provides stable local identity when the guide title or slug changes. The cache does not depend on the PoB Builds directory and can be read without contacting Mobalytics.

Illustrative record shape. The final C# model may use equivalent property names.

```json
{
  "source": "Mobalytics",
  "documentId": "5e34fffe-0160-4b2d-bd17-dce56cacc467",
  "sourceUrl": "https://mobalytics.gg/poe-2/builds/cyclone-duelist-build-leveling-starter",
  "canonicalUrl": "https://mobalytics.gg/poe-2/builds/cyclone-duelist-build-leveling-starter",
  "name": "Cyclone / Charged Slash",
  "className": "Duelist",
  "ascendancy": "Master at Arms",
  "sourceUpdatedAt": "2026-12-19T23:23:06Z",
  "importedAt": "2026-12-20T00:00:00Z",
  "variants": [
    {
      "id": "e06252b3-655f-447d-bcb0-4f59b7504cef",
      "name": "Late Endgame (Full screen)",
      "nativeBuild": {},
      "weaponClassSlug": "two-hand-sword",
      "attributePreferences": ["Str"],
      "attributeSource": "Inferred"
    }
  ]
}
```

The empty `nativeBuild` object and import timestamp above are illustrative. Stored records contain the actual validated native payload and successful import timestamp.

- `sourceUrl` is the original user-provided guide link, retained across refreshes; `canonicalUrl` is the recognized guide route used for lookup. An explicit reimport of the same document can update the canonical location while preserving its original reference.
- Keep existing local PoB path identity. For Mobalytics, the player's build association may point to the durable cache path. Resolve the selected variant by its stable string ID independently of changes to its position or name.
- Persist the optional Mobalytics variant ID in character state. Null selects the guide default. Mobalytics derives its weapon class and armour attributes automatically from the exportable variant with the most allocated passive points. Existing PoB weapon selections and standalone filter preferences retain their character-specific persistence.
- Persist an import before assigning it to a character. Replacing a cached guide must be atomic, with no partial JSON or variant collection visible to the selector or watcher. Duplicate imports resolve to the same record.
- `Build` remains the common presentation model. A Mobalytics configuration carries a native export and metadata specific to that variant. The build planner writer selects the native payload or existing PoB conversion based on the build source.

### Weapon preference

For the exportable variant with the most allocated passive points use its main-hand set 1 as the primary weapon candidate, followed by its off-hand and then other configured weapon sets if the initial set has no recognized weapon. Resolve `itemClassSlug` against an explicit mapping to the existing `ItemBaseTypes.WeaponClasses` catalogue, with an exact item base name lookup as fallback. Skip shields, bucklers, empty slots and unknown classes that have no supported weapon filter equivalent. Ties in passive point counts follow published variant order.

For the verified Cyclone guide, main-hand set 1 is **Greatsword** with class slug `two-hand-sword`, which corresponds to **Two Hand Swords**. Set 3 contains one-handed swords for auxiliary skills. The build-wide result remains Two Hand Swords across variant changes. Refreshing the guide recomputes the preference from its updated data. The player controls the weapon highlighting toggle.

### Attribute preference

The objective is to choose compatible armour bases for the filter. Native Build Planner exports contain allocation and equipment hints. The exported JSON does not provide computed Strength, Dexterity or Intelligence totals.

Proposed deterministic inference defaults for the first implementation.

1. If trustworthy calculated attribute totals are available for the selected variant, use the current `Build.PreferredAttributes` ranking and 75% secondary threshold.
2. Otherwise, use the counts of explicitly assigned Strength, Dexterity and Intelligence passive attribute nodes if at least half of the variant's listed attribute nodes have an explicit selection. Ignore `any` and unknown values. Rank by count and retain a secondary attribute when its count reaches 75% of the highest.
3. If explicit passive assignments are insufficient, use the variant's support gem capacity requirements as directional evidence. Apply the same ranking and secondary threshold. These requirements are separate from final character attribute totals.
4. Use the recommended helmet, body armour, gloves and boots as corroboration and as a fallback when the earlier data is missing or tied. Resolve recommended base names with the existing armour base catalogue (or a verified unique base). A pure attribute base contributes one vote to that attribute. A hybrid base contributes half a vote to each constituent attribute. Apply the same secondary threshold to fallback votes. When recommended armour consistently uses two attributes and the dominant explicit passive attribute is outside that pair, retain the armour pair, ordered by explicit node counts and then armour votes.
5. For a tie that armour cannot resolve, unavailable evidence, or conflicting support-capacity and armour suggestions when explicit passive evidence is insufficient, leave the preference unspecified. Omit the attribute indicator and skip the attribute rule, matching the behavior of a PoB build without attribute totals.

Keep inferred values in a dedicated preference representation. Use the same exportable variant with the most allocated passive points as the weapon preference. Break ties by published variant order. The build-wide combination applies regardless of selected variant and is recomputed after every refresh or restore. The existing filter consumes the effective codes `Str`, `Dex` and `Int`, with one primary and at most one secondary.

For the live verified Late Endgame Cyclone variant, the API returned 26 explicitly assigned Strength nodes, seven Dexterity nodes, and support gem capacity of 80 Strength, 30 Dexterity and 10 Intelligence. The proposed default is Strength only. The optional PoB export for this guide reported 124 Strength, 89 Dexterity and 45 Intelligence, which agrees with that primary preference. This agreement is specific to the verified example.

## Acceptance criteria

| ID | Requirements | Observable result |
| --- | --- | --- |
| AC-001 | REQ-001, REQ-002 | From the PoE 2 build selector, paste a supported public guide URL and import it. Loading and cancellation are visible. Malformed, unrelated and PoE 1 URLs show a useful validation message without a remote request. |
| AC-002 | REQ-003, REQ-004 | Import a guide fixture with an empty PoB code and multiple exportable variants. The guide appears successfully and its cached record contains the original URL, document ID and native variant exports. |
| AC-003 | REQ-004, REQ-005 | Import the same guide twice using different URL query strings. There is one stored guide and one list entry. A search by title finds it alongside local PoB builds and pagination returns each entry once. |
| AC-004 | REQ-005, REQ-006, REQ-013 | Restart Poe Lurker offline. The imported guide and character selection are restored even without a PoB installation. Open guide opens the saved original URL when a browser is available. |
| AC-005 | REQ-007, REQ-008 | Select an initial leveling variant and an endgame variant in turn. The named configurations appear in guide order and `Poe Lurker.build` matches the chosen variant's native content. Restart and verify the selected variant is restored by ID. |
| AC-006 | REQ-008 | Toggle Items, Passives and Skills independently and together for a Mobalytics variant. The corresponding fields are omitted as in the PoB path. Re-enable them and compare the data with the cached native export. |
| AC-007 | REQ-009 | A Mobalytics guide displays its class, ascendancy and available skill/unique data even when no PoB code exists. Missing calculated statistics are displayed as unknown and do not prevent selection or planner sync. |
| AC-008 | REQ-010, REQ-012 | Use a guide with differing variant weapons and a clear maximum passive point count. The shared dropdown retains the same inferred class when switching variants. Ties follow published order; unavailable variants are excluded. |
| AC-009 | REQ-011, REQ-012 | Verify the Cyclone attribute fixture produces Strength. Verify an explicit or support-capacity 60/50 primary-secondary example yields the corresponding hybrid, unresolved `any` allocations fall back to other evidence, and unresolved tied or absent evidence produces no attribute rule. |
| AC-010 | REQ-011, REQ-013 | Switch between Mobalytics variants with differing inferred attributes. The same guide-wide ordered combination is used for each variant and after a restart. When armour highlighting is enabled, the values appear in the shared coloured circle indicator. |
| AC-011 | REQ-012, REQ-013 | Switch between PoB, Mobalytics and No build, then switch characters. Existing filter settings, custom text, item alerts, and PoB preferences continue to work. A pending Mobalytics build transfers only on automatic detection of an eligible new character. |
| AC-012 | REQ-006, REQ-014 | Refresh an imported guide after its title or variant order changes. Its original URL and stable identity remain available. The selected variant ID survives and automatic filter preferences are recalculated. If the selected variant was deleted, the UI reports the fallback to the new default. |
| AC-013 | REQ-007, REQ-015 | A guide with some explicitly unavailable exports shows their unavailable status and keeps valid variants selectable. A guide with no valid exports, malformed export JSON, HTTP failure, rate limit, cancellation or failed write leaves the previous stored guide and current selection usable. |
| AC-014 | REQ-001, REQ-015 | Start a slow import or refresh, then select another build or manually change character. Completion may update the local library, but does not change the newer selection, write a stale planner build or apply a stale filter. |
| AC-015 | REQ-005, REQ-013 | Load legacy Players.json data containing only existing PoB paths, tree indexes and overrides. The original selections and overrides restore correctly with the expanded data model. |

## Validation

- Use `tests/PoeLurker.Core.Tests` for deterministic service, cache, native JSON and character persistence checks. Fixtures should cover missing PoB code, both guide URL formats, multiple variants, uncertain attributes, removed variants, failed refresh and schema errors.
- Use input fixtures containing official fields that the existing `OfficialBuild` model does not recognize to verify the cached native payload and planner output preserve them.
- Build and test the Windows solution using the existing commands in [.github/copilot-instructions.md](../.github/copilot-instructions.md). The solution has no UI test project.
- Manually import a current public guide and a guide without a PoB code. Compare the variant names and exports against Mobalytics, then verify the managed build in the live PoE 2 Build Planner.
- Verify the weapon and armour rules in the generated filter through normal apply behavior. Exercise the complete import, selection, refresh, character change, new-character and restart flows.
- Exercise the selector and details at 350 × 500 overlay size, at 100%, 125% and 150% Windows scaling, including empty library, long URL and error states, pinned and unpinned states and game focus after a successful import. Use the existing [UiRender](../tools/UiRender/) tooling for affected views, with sample ViewModels updated as needed.

## Decisions and dependencies

The requested and proposed defaults were approved on 2026-12-20.

- **D-001 (requested).** Save the original Mobalytics guide URL as part of the durable imported build record and expose it for future reference.
- **D-002 (approved).** Use the native export as the planner synchronization source and store all available variants locally. Retrieve the structured guide metadata alongside the native files for build details and filtering.
- **D-003 (approved).** Default to explicit refresh. The persisted local guide remains usable without network access and does not require a background polling interval.
- **D-004 (approved, revised).** Infer both weapon and armour preferences automatically for Mobalytics builds. The filter toggles and armour item category remain available. Manual attribute selection remains available for the standalone filter.
- **D-005 (approved).** Initial support includes both public featured and profile guide links. The importer retrieved three valid variants from a [public profile guide](https://mobalytics.gg/poe-2/profile/fubgun/builds/nerfed-0-2-lightning-spear-serpent-s-fury-deadeye) and six valid variants from the [Ice Shot leveling guide](https://mobalytics.gg/poe-2/builds/ice-shot-deadeye-leveling-guide), which has no PoB code.

The GraphQL API is undocumented and schema introspection is disabled. The featured guide, build variants, equipment fields including the third weapon set, attribute inputs and `exportToGame` were verified live against the [Cyclone guide](https://mobalytics.gg/poe-2/builds/cyclone-duelist-build-leveling-starter) on 2026-12-20. Public API responses may change, so schema failures must have observable error handling and cached builds must stay usable.

## Related files

- [MobalyticsService](../src/PoeLurker.Core/Services/MobalyticsService.cs)
- [BuildService](../src/PoeLurker.Core/Services/BuildService.cs), [Build](../src/PoeLurker.Core/Models/Build.cs) and [OfficialBuild](../src/PoeLurker.Core/Models/OfficialBuild.cs)
- [PathOfBuildingService](../src/PoeLurker.Core/Services/PathOfBuildingService.cs)
- [BuildSelectorView](../src/PoeLurker.UI/Views/BuildSelectorView.xaml), [BuildSelectorViewModel](../src/PoeLurker.UI/ViewModels/BuildSelectorViewModel.cs), [BuildViewModel](../src/PoeLurker.UI/ViewModels/BuildViewModel.cs), and [BuildDetailsViewModel](../src/PoeLurker.UI/ViewModels/BuildDetailsViewModel.cs)
- [Player](../src/PoeLurker.Core/Models/Player.cs), [PlayerService](../src/PoeLurker.Core/Services/PlayerService.cs), and [PlayerBankFile](../src/PoeLurker.Core/Models/PlayerBankFile.cs)
- [ItemBaseTypes](../src/PoeLurker.UI/Services/ItemBaseTypes.cs) and [ItemFilterService](../src/PoeLurker.UI/Services/ItemFilterService.cs)
- [Existing planner sync specification](spec-build-view-settings-button.md)
