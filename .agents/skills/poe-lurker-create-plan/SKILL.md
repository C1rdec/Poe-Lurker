---
name: poe-lurker-create-plan
description: Write an executable Poe Lurker implementation plan from a feature request or specification, with file-level tasks, dependencies, and verification. Use for plans and technical breakdowns.
---

# Create a Poe Lurker implementation plan

Produce a Markdown plan that a developer or agent can execute from the repository. Use the user's chosen destination or update the existing plan when requested. For a new repository plan without an established destination, use `plan/<purpose>-<subject>-1.md`, such as `plan/feature-overlay-capture-1.md`.

1. Read `.github/copilot-instructions.md`, the accepted spec or request, and any relevant domain skill. If the user asks for both artifacts, use [`poe-lurker-create-spec`](../poe-lurker-create-spec/SKILL.md) first. Verify affected paths, symbols, and entry points in the checkout. Mark proposed files and symbols as new.
2. Break the work into phases with measurable exit checks. For each `TASK-001` entry, give the intended change, affected path or symbol, prerequisite tasks when present, and a verification step. Group independently executable work where it helps. Keep tasks as small as practical for the change.
3. Reference existing `REQ-` and `AC-` IDs against the tasks that satisfy them. Declare each task or phase ID once. Resolve routine implementation choices from existing code, and identify genuinely open decisions with their impact on the affected tasks.
4. Verify paths, task dependencies, and acceptance coverage. Use the SDK pinned in `global.json` and inspect `Lurker.sln` before naming test commands or projects. Include targeted Windows WPF manual checks for visual or lifecycle behavior when appropriate. Label checks proposed by the plan and record actual completion only when verified.

Use this outline, scaled to the scope of the work:

- YAML frontmatter with `goal`, `date_created`, and `status` (default `Planned`).
- Outcome, scope, and source specification or request.
- Ordered phases with task IDs and exit checks. Use a task table when it helps scan dependencies or status.
- Verification tied to the acceptance criteria, including build and manual checks as applicable.
- Open decisions, dependencies, or follow-up work that affect delivery.

For WPF changes, follow the `poe-lurker-wpf` and Caliburn conventions. Place tasks at the existing View, ViewModel, or service boundary and plan verification through the normal entry point. When a change crosses into character state, builds, filters, game integration, or releases, use those skills for the affected boundaries.

A plan-only request ends with the plan artifact and any decisions that block execution. Implementation and external work tracking require their own authorization from the request.

Adapted from [Awesome Copilot's Create Implementation Plan skill](https://github.com/github/awesome-copilot/blob/main/skills/create-implementation-plan/SKILL.md).
