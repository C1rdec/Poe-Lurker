---
name: poe-lurker-create-spec
description: Write a Poe Lurker specification for a feature, behavior change, or technical contract, with scoped requirements and observable acceptance criteria. Use for spec sheets and requirements documents. Use the plan skill for implementation sequencing.
---

# Create a Poe Lurker specification

Produce a Markdown specification that a reviewer can understand and an implementer can validate. Use the user's chosen destination or update the existing spec when requested. For a new repository spec without an established destination, use `spec/spec-<subject>.md`.

1. Read `.github/copilot-instructions.md`, the request, and any referenced artifacts. Select the relevant Poe Lurker domain skill and inspect only the affected entry points and direct callers. Use [`Lurker.sln`](../../../Lurker.sln) to confirm project boundaries when needed. Identify what the app does today and which new behavior the user agreed to.
2. Define the intended outcome, scope, and constraints. Distinguish decisions, proposed defaults, and open questions. State contracts for affected inputs, outputs, errors, configuration, or persistence. Add boundary cases when they affect observable behavior.
3. Assign stable `REQ-001` identifiers and link each requirement to observable `AC-001` acceptance criteria. Use Given/When/Then when it clarifies an interaction. Preserve existing IDs when updating a specification.
4. Describe how to validate the criteria in this checkout. For WPF behavior, include targeted Windows checks such as loading, visibility, focus, or DPI where relevant. Inspect the solution before naming test projects or automation. Use a manual check where the behavior requires a running app and no existing automation covers it.

Use this outline, omitting sections that add no information and preserving an established template when editing:

- Title and date in YAML frontmatter (`title`, `date_created`, optional `last_updated`).
- Overview and scope.
- Requirements and constraints.
- Interfaces and data contracts, with examples or edge cases where useful.
- Acceptance criteria and validation.
- Dependencies, rationale, and open decisions where relevant.
- Related code and documents using repository-relative links.

For overlays, inspect the `poe-lurker-wpf` skill and the concrete View/ViewModel pairs. Define the behavior per window when windows can show, hide, unload, or reopen independently. Apply the same domain-specific approach to builds, character state, loot filters, game integration, and releases when in scope.

If the user also requests a plan, pass the resulting requirements and acceptance IDs to [`poe-lurker-create-plan`](../poe-lurker-create-plan/SKILL.md). A spec-only request ends with the spec artifact and any unresolved decisions that affect it.

Adapted from [Awesome Copilot's Create Specification skill](https://github.com/github/awesome-copilot/blob/main/skills/create-specification/SKILL.md).
