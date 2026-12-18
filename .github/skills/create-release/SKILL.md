---
name: create-release
description: Create a Poe Lurker release through the AppVeyor build and signing workflow, then write release notes to the generated GitHub draft. Use only for explicit requests to create a release.
---

Follow the shared [create-release prompt](../../../.github/prompts/create-release.prompt.md). Run the [release script](../../../.github/scripts/release-build.ps1) to start both jobs, wait for packaging, and verify the draft. Use its JSON summary for the release notes. After an interruption, read the receipt in `.tmp/release-build/` for the existing AppVeyor build IDs and any verified draft ID.
