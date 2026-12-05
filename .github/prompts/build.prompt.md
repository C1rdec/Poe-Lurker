---
agent: agent
description: Start the Poe-Lurker and Sign Poe-Lurker builds in AppVeyor.
---

1. Read `APPVEYOR_TOKEN` from the Windows machine environment with `[Environment]::GetEnvironmentVariable('APPVEYOR_TOKEN', 'Machine')`. If it is unset there, use `$env:APPVEYOR_TOKEN`. Keep the token in memory and use it only in the `Authorization: Bearer` header.
2. Use the AppVeyor API to start one build each for **Poe-Lurker** (`poe-lurker`) and **Sign Poe-Lurker** (`poe-lurker-jto06`). Send a JSON `POST` to `https://ci.appveyor.com/api/account/C1rdec/builds` for each project with `accountName` set to `C1rdec`, `projectSlug` set to the project's slug, and `branch` set to `main`. If a specific commit was requested, use its SHA as `commitId` for both builds.
3. Report each build's status and AppVeyor link. Do not create persistent triggers or change project settings.
