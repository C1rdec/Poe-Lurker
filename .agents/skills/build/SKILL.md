---
name: build
description: Run the Poe Lurker AppVeyor build and signing workflow, then write release notes to the generated GitHub draft. Use for an explicit Poe Lurker release build request.
---

Follow the shared [build prompt](../../../.github/prompts/build.prompt.md). Run the [release script](../../../.github/scripts/release-build.ps1) to start both jobs, wait for packaging, and verify the draft. Use its JSON summary for the release notes. After an interruption, read the receipt in `.tmp/release-build/` for the existing AppVeyor build IDs and any verified draft ID.
