---
title: Native build-aware Poe Lurker loot filter
date_created: 2026-12-21
last_updated: 2026-12-21
status: Proposed
---

# Native build-aware Poe Lurker loot filter

## Overview

Poe Lurker will generate a complete Path of Exile 2 item filter using its own item database, league economy snapshot, character configuration and build information. The filter will adapt to campaign progression, endgame farming preferences and changing market values. A player can select it from the existing loot filter interface and apply it directly to the game.

The existing NeverSink integration provides a benchmark for coverage, visual hierarchy and strictness. The native filter must work independently of downloaded NeverSink filter files.

### Current behavior

- `ItemFilterService` downloads a NeverSink filter selected by strictness and style, then prepends custom rules, economy highlights and build rules.
- `ItemBaseTypes` loads the bundled item catalog and can infer preferred weapons and armour attributes from imported builds. It already generates area-level-dependent weapon rules.
- The economy snapshot publisher has five tiers and includes all valid positive prices in its supported categories. `Poe2NinjaService` still selects items worth at least 10 Divine Orbs for the existing valuable-item highlight.
- `ItemFilterFiles` atomically writes `Poe-Lurker.filter` in the PoE 2 user directory. `GameSession` can apply it while the game is running and refresh it automatically in town or hideout.
- Per-character selections and additional rules are stored in `Player`. Pending selections support character creation and automatic discovery.

## Scope

The complete native filter covers currency, gold, uniques, equipment, crafting bases, gems, flasks, charms, endgame materials, miscellaneous league items and unknown drops. It includes built-in profiles, multiple visual tiers, build-aware filtering, economy refresh, per-character persistence and the existing custom-rule editor.

The specification covers PoE 2. Support for PoE 1, a visual clone of FilterBlade, trade searches per drop, live inventory comparisons, cloud synchronization and automatic pickup are outside its scope.

## Requirements

### Source selection and profiles

- **REQ-001** Native Poe Lurker is an independent filter source alongside NeverSink. Selecting it must not require a NeverSink download. Existing characters without a stored source continue using their existing NeverSink strictness and style.
- **REQ-002** Native filters offer Automatic, Campaign, Early Endgame, Farming, High Efficiency and SSF profiles. Automatic uses area-level conditions for campaign and endgame behavior. The other profiles select the policies described below. The selected profile is persisted per character and can be changed without importing a build.
- **REQ-003** The native filter settings expose a minimum economic value, build-aware equipment preference, an option to preserve crafting materials, and visual style. A reset restores the selected profile defaults. Applying settings follows the existing filter apply interaction, with validation and feedback when generation fails.

### Economy

- **REQ-004** Publish a versioned filter-economy snapshot containing the league, publication timestamp, conversion rates, category coverage and item price records. Use the five-tier contract defined below, retaining all eligible positive prices across supported exchange and stash categories. Reclassify existing cached prices using the revised thresholds when migrating from the previous six-tier snapshot. Preserve compatibility for existing consumers of the high-value snapshot and Divine rates.
- **REQ-005** Assign market tiers from a finite, positive unit price in a common currency. Convert stackable items using supported in-game stack-size conditions when a stack can cross an economic threshold. Group only items whose filter-visible conditions and presentation are equivalent.
- **REQ-006** Use the selected character's known league when it is available. If the league cannot be determined, expose an explicit league selection and show the snapshot league in the UI. Never use a different league's prices to hide items. In SSF, market prices may offer visual information but never be the sole reason to hide a useful item.
- **REQ-007** Handle uniques sharing a base type conservatively. An unidentified unique that could be valuable must remain visible with a distinct inspection cue. Where pricing is specific to corruption, level, variant or other attributes, use those conditions only when supported by the official filter language. In the absence of a reliable distinction, keep the plausible valuable drop visible.
- **REQ-008** Missing prices, insufficient category coverage, nonfinite values, insufficient market evidence and failed requests must never classify items as worthless. Use the last valid matching-league snapshot if available and identify its age. Above the proposed stale-data limit, fall back to conservative bundled rules for visibility. Keep the existing 10-Divine highlight behavior available as an optional NeverSink customization.

### Item knowledge and character progression

- **REQ-009** Maintain a versioned PoE 2 item catalog containing exact base names, classes, required levels, attribute requirements and applicable equipment metadata. Validate generator inputs against supported PoE 2 filter conditions and known game vocabulary. Any additional quality, crafting or progression metadata required by the generator must be explicit and maintained with the catalog.
- **REQ-010** The campaign filter shows appropriate weapons, armour, gems, jewelry, charms, flasks and useful currency. It progressively suppresses obsolete equipment as stronger bases become available. Use `AreaLevel` rules so progression works in game even when Poe Lurker has no current character level. Protect quest items and economically valuable drops from obsolete-equipment rules.
- **REQ-011** When a build is linked, infer weapon classes, armour attribute preferences and explicitly identifiable required unique bases using existing build data. Respect manual overrides. Without a build, allow standalone preferences or use neutral equipment progression. Incomplete build information must degrade to neutral filtering for the affected equipment slots.
- **REQ-012** Endgame filtering classifies equipment by base usefulness, relevant item-level bands, rarity, build relevance, crafting potential and known high-value exceptions. Use supported conditions for identified modifiers, quality, sockets, corruption and exceptional properties. Maintain curated rules for valuable bases that cannot be evaluated reliably from market data.
- **REQ-013** Include category policies for endgame gems, jewelry, jewels, runes, soul cores, essences, omens, catalysts, fragments, waystones, tablets, relics, currency, gold, league items and other supported loot. Rules for consumables, crafting inputs and progression resources must support profile-specific visibility floors independent of market tier.
- **REQ-014** Protect always-visible and quest-critical items using supported game conditions. Unknown or recently introduced items remain visible with an inspection cue. Only cataloged, eligible and confidently unwanted items may be hidden by a final equipment or category rule. A broad catch-all hide is prohibited.

### Presentation and rule ordering

- **REQ-015** Native visual tiers have consistent font size, text/background/border colors, optional alert sounds, minimap icons and beams. The default Divine tier uses NeverSink's red-on-white Divine Orb presentation and matching alert. Economy tiers use no yellow labels, beams or minimap icons, preserving the game's existing item-rarity color cues. Present distinct visual cues for build-relevant equipment, valuable items, ambiguous uniques and unknown items. Changes to style alter presentation while preserving the profile's visibility decisions and the exclusion of yellow from economy tiers.
- **REQ-016** Generate deterministic, ordered, valid PoE 2 filter text. Use specific rules before broad hide rules and `Continue` only for deliberate decoration. Generated defaults obey the precedence in the data contracts below. Existing explicit custom rules retain their override semantics, including the ability to intentionally hide an item.
- **REQ-017** Keep the existing additional-rule editor, completion and custom sound behavior. Show native generator version, economy league, age, and save/apply state in the existing filter controls. Native-only preferences appear when the native source is selected. Existing NeverSink styles and selections remain independently available.

### Persistence, refresh and game integration

- **REQ-018** Persist native source and preferences per character. Respect existing pending-state semantics for first launch and New Character. Automatic discovery transfers intentionally pending settings to the detected character. Manual selection restores that character's own source/profile/settings and does not inherit pending values.
- **REQ-019** Reuse the existing file write and game application path. Generate the entire filter before replacing the active file atomically. An invalid input, generation failure, or write failure leaves the last valid file available and reports the operation as unsuccessful. Retry on a subsequent user action or eligible refresh.
- **REQ-020** Regenerate when the player applies changes, changes the active character/build, or a newer compatible economy/catalog version is available. Automatic application honors the existing foreground, town/hideout, area-loaded and refresh-rate checks. Capture and recheck active character and effective configuration around asynchronous work. Concurrent or canceled work must not replace a newer character's filter or apply stale output.
- **REQ-021** Track effective configuration and generated content independently of a NeverSink URL/version. Do not issue an unnecessary write or reload for unchanged effective output. After a failed application, retain enough state to retry without misrepresenting the filter as applied.
- **REQ-022** Support a complete bundled baseline when the network is unavailable on first use. A player can select Native, generate, and apply a valid filter offline. Show the unavailable economy state and apply conservative item visibility until a matching, usable snapshot becomes available.

## Data and behavior contracts

### Profile defaults (proposed)

| Profile | Equipment behavior | Economy and progression behavior |
| --- | --- | --- |
| Automatic | Campaign policy below area level 65, early endgame policy from 65 | Preserve progression resources and use appropriate value threshold |
| Campaign | Broadly show useful upgrades and build-compatible bases | Retain leveling currencies, gems and consumables |
| Early Endgame | Show relevant rare equipment and viable crafting bases | Retain waystones, crafting inputs and valuable drops |
| Farming | Focus on high-value bases and selected build upgrades | Hide low-value eligible drops; show chosen endgame materials |
| High Efficiency | Show exceptional equipment and selected bases only | Higher minimum value; retain configured progression items |
| SSF | Show useful build upgrades and crafting opportunities | Preserve useful resources regardless of trade price |

Campaign/endgame boundary and profile thresholds are tunable defaults. Explicit profiles still retain protective campaign rules for important progression drops when revisiting low-level areas.

### Value tiers

Thresholds are inclusive. Convert Exalted Orb thresholds using the matching snapshot's exchange rate. The five default tiers below are shared by the publisher and native filter generator.

| Tier | Minimum price | Default presentation |
| --- | --- | --- |
| Exceptional | 10 Divine | Large purple label, prominent sound, beam and icon |
| High (Divine) | 1 Divine | Red text and border on white, NeverSink Divine Orb alert, red beam and star |
| Valuable | 10 Exalted | Teal label and moderate sound |
| Regular | 1 Exalted | Standard visible label |
| Low | Below 1 Exalted | Reduced label or hidden according to profile and category |

The Divine tier uses the default NeverSink PoE 2 Strict currency presentation for Divine Orb (v1.0.1a). Use font size 45, opaque red text and border (RGB 255, 0, 0), and an opaque white background (RGB 255, 255, 255). Use in-game alert sound ID 6 at volume 300, a red beam and a size-0 red star minimap icon. These values are bundled native style defaults, with no NeverSink download required. See the [reference currency rule](https://raw.githubusercontent.com/NeverSinkDev/NeverSink-Filter-for-PoE2/main/NeverSink%27s%20filter%202%20-%203-STRICT.filter).

The existing snapshot tier key `High` denotes the Divine tier. Remove the `Useful` tier key. Prices previously assigned to `Useful` or priced between 10 and 20 Exalted are classified again using the new boundaries. For example, when a Divine Orb is worth more than 10 Exalted, a price of 5 Exalted falls into Regular and a price of 10 Exalted falls into Valuable.

Evaluate the tiers from Exceptional through Low in the listed priority order, using the snapshot's Divine-to-Exalted conversion. If exchange rates cause thresholds to cross, the highest-priority qualifying tier wins. A missing or invalid conversion cannot be treated as a zero price.

### Inputs and outputs

| Input | Contract |
| --- | --- |
| Item catalog | Version, distinct exact base names, classes, required levels, attribute requirements and category metadata |
| Filter economy snapshot | Schema version, league ID, UTC publication timestamp, conversion rates, covered categories and price records |
| Price record | Category, exact base type where identifiable, name, price in Divine Orbs, optional variant/corruption/listing count and supported observable predicates |
| Character settings | Source, native profile, league override, threshold, style, build preference, crafting preference and custom rules |
| Build context | Available weapon classes, preferred attributes, identifiable target unique bases and explicit overrides; optional |

Output is one complete, valid `Poe-Lurker.filter` file. Its header identifies generator version, catalog version, profile and economy snapshot version or offline state. Rule generation uses stable ordering and invariant numeric formatting. A record that cannot be mapped to valid game syntax is omitted from economic hide decisions and handled by conservative category rules.

### Generated rule precedence

1. User-authored custom rules, retaining explicit override behavior.
2. Quest and always-visible items, protected progression exceptions, exceptionally valuable items and ambiguous potentially valuable uniques.
3. Build target and high-value crafting rules.
4. Currency, league rewards and other category-specific value/visibility rules.
5. Campaign and endgame equipment policies, including controlled decorations and area-level conditions.
6. Profile-specific hide rules constrained to known eligible types.
7. Visible fallback for unknown or unclassified items.

This ordering protects value before broad exclusions. Specific generated rules may be refined within a layer when required by game semantics. Any terminal generated hide must be preceded by all applicable protections.

### Offline and refresh policy (proposed)

- Use the existing hourly full-economy publishing job and existing rates publishing schedule.
- A usable snapshot is schema-compatible, complete for its declared categories and from the selected league.
- After 24 hours without fresh data, display a stale status and suspend economic hiding based on the snapshot until refreshed. Static profile rules remain usable.
- Persist the latest valid snapshot for offline recovery. Invalid or partial downloads must not replace it.

## Acceptance criteria and validation

| Criteria | Requirements | Observable result |
| --- | --- | --- |
| AC-001 | REQ-001, REQ-022 | On a new installation or with networking disabled, select Native and generate a valid filter without downloading NeverSink. An existing character with a saved NeverSink selection still uses it. |
| AC-002 | REQ-002, REQ-003 | Switching among profiles, changing a threshold or style and resetting defaults produces the corresponding effective settings and enables Apply when appropriate. Reopen the character and verify persistence. |
| AC-003 | REQ-004, REQ-005 | Given a fixture containing items priced below, exactly at and above each of the five thresholds, the snapshot and generated rules classify them identically. With 100 Exalted per Divine, 5 Exalted is Regular and 10 Exalted is Valuable; after refreshing a six-tier snapshot, no items have a Useful tier. A low-unit-value stack crossing a supported threshold is highlighted accordingly. Existing high-value and rate consumers still read their data. |
| AC-004 | REQ-006, REQ-008 | When the snapshot is missing, stale, malformed, belongs to another league or lacks a category, no item becomes hidden solely due to that fact. The UI shows its effective league/data status. |
| AC-005 | REQ-007 | Given expensive and inexpensive unique variants sharing one base, the generated filter keeps the ambiguous drop visible. A variant-specific condition is used only when supported by the game. |
| AC-006 | REQ-009, REQ-010 | Validate every generated base type/class against the catalog. In campaign area fixtures below and above an upgrade boundary, relevant weapon/flask bases remain visible and obsolete ordinary equipment is suppressed. Important drops survive the transition. |
| AC-007 | REQ-011 | Link a bow-oriented build and then a different weapon build. The generated preferences follow the active build and respect a manual override. Clearing the build uses standalone or neutral settings. |
| AC-008 | REQ-012, REQ-013 | In endgame fixtures, a valuable crafting base and a high-value league reward survive strict equipment filtering. A low-value ordinary base is suppressed in High Efficiency, while SSF retains configured crafting resources. |
| AC-009 | REQ-014, REQ-016 | An unknown item, quest item, ambiguous unique and high-value ordinary base survive all generated fallback and hide rules. A user-authored explicit override still takes priority. |
| AC-010 | REQ-015, REQ-017 | Given a Divine Orb, verify the default style uses the specified red text and border, white background, alert sound 6 at volume 300, red beam and red star. A 10-Exalted drop uses the teal Valuable presentation. Economy tiers contain no yellow visual treatments. Compare two native styles using identical item fixtures and verify visibility is identical while visual/audio presentation changes. Native settings, the editor and version/data state are available in the existing filter interface. |
| AC-011 | REQ-018 | Exercise first launch, New Character, automatic discovery, manual switching and restart. Pending settings transfer only on eligible discovery; each existing character restores its own selection and rules. |
| AC-012 | REQ-019, REQ-021 | Inject generation, write and apply failures. The last valid file remains usable, unpublished changes stay pending and retry succeeds. Identical generated content avoids redundant reloads. |
| AC-013 | REQ-020 | Switch characters during a delayed economy request and refresh repeatedly in town/hideout. Only the final active character's filter is committed/applied and duplicate automatic reloads are suppressed. No automatic game application occurs outside eligible conditions. |
| AC-014 | REQ-005, REQ-016, REQ-019 | With representative campaign, farming, strict and SSF outputs, load each in the PoE 2 client without a syntax error. Verify the expected label, beam, sound and visibility for representative drops. |

### Validation in this checkout

- Add targeted generator, normalization, filtering precedence and failure tests to `tests/PoeLurker.Core.Tests`. Use deterministic fixtures for league rates, catalog coverage, timestamps and ambiguous bases.
- Exercise the economy publisher with fixture responses for complete refresh, HTTP 304, league changes and malformed/missing categories. Verify legacy snapshot and rates contracts.
- Build and run the existing solution checks on Windows.

  ```powershell
  dotnet restore Lurker.sln -r win-x64
  dotnet build Lurker.sln -c Release --no-restore
  dotnet test Lurker.sln -c Release --no-build --no-restore
  ```

- Use the existing WPF rendering workflow for the affected Build Details controls. Manually verify visibility, keyboard focus, editor undo/completion behavior, independent source preferences, window reopening and usable layout at 100% and 150% DPI. There is no dedicated UI test project.
- Manually load native files in the actual PoE 2 client and exercise character switching and eligible automatic application. Text inspection alone cannot establish game parser compatibility.

## Dependencies and open decisions

- The economy publisher implements the five-tier classification and includes prices below 10 Divine Orbs. Confirm category coverage, league identities and market reliability thresholds before enabling strict economic hiding.
- The native item catalog needs maintained neutral base-quality rankings, crafting exceptions and progression policies. NeverSink's published filter demonstrates why this domain data matters. The generator must have independently maintained rules with updates for new leagues.
- Decide profile defaults, the remaining palette and sounds, and which categories deserve independent visibility floors after inspecting real league data. The five market tier thresholds, default Divine presentation and teal Valuable presentation are specified above.
- Decide how supported economy league IDs map to character state, including SSF and leagues without published prices. The initial explicit override must work without automatic league discovery.
- The companion `PoeLurker.Patreon` package owns the existing economy API. If its public snapshot contract changes, publish a compatible package before updating the application dependency.
- The official item filter language provides visibility and decoration predicates. It can distinguish only data exposed through those predicates. Price estimates for variants and unidentified equipment must account for that constraint.

## Related code and references

- [ItemFilterService](../src/PoeLurker.UI/Services/ItemFilterService.cs)
- [ItemBaseTypes](../src/PoeLurker.UI/Services/ItemBaseTypes.cs) and [ItemData.json](../src/PoeLurker.UI/Assets/Filter/ItemData.json)
- [FilterText](../src/PoeLurker.Core/Services/FilterText.cs) and [ItemFilterFiles](../src/PoeLurker.Core/Services/ItemFilterFiles.cs)
- [Player](../src/PoeLurker.Core/Models/Player.cs) and [PlayerService](../src/PoeLurker.Core/Services/PlayerService.cs)
- [BuildDetailsViewModel](../src/PoeLurker.UI/ViewModels/BuildDetailsViewModel.cs) and [BuildDetailsView](../src/PoeLurker.UI/Views/BuildDetailsView.xaml)
- [BuildViewModel](../src/PoeLurker.UI/ViewModels/BuildViewModel.cs) and [GameSession](../src/PoeLurker.UI/Services/GameSession.cs)
- [Economy workflow](../.github/workflows/poe2-economy.yml) and [snapshot publisher](../.github/scripts/update-poe2-economy.py)
- [Core tests](../tests/PoeLurker.Core.Tests/PoeLurker.Core.Tests.csproj)
- [NeverSink PoE 2 filter repository](https://github.com/NeverSinkDev/NeverSink-Filter-for-PoE2)
- [Official Path of Exile filter syntax](https://www.pathofexile.com/item-filter/about)
