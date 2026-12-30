---
name: poe-lurker-deploy-sessions
description: Deploy or smoke-test the existing Poe Lurker Affix Lens sessions Worker on Cloudflare. Use for session server rollouts, deployment preflights, or verification of a deployed sessions Worker.
---

# Deploy the Affix Lens sessions Worker

Run commands from `poe-lurker-sessions/` in the Poe Lurker repo. The target is the existing `poe-lurker-sessions` Worker in [cloudflare.config.ts](../../../poe-lurker-sessions/cloudflare.config.ts). Verify the production URL against `ItemInspectionSessionsUrl` in [PoeLurker.UI.csproj](../../../src/PoeLurker.UI/PoeLurker.UI.csproj). A desktop release uses a separate workflow.

## Preflight

- Reuse installed dependencies when they match the lockfile. Run `npm ci` if installation is needed. Run `npm run check` and `npm test -- --run`, or use the equivalent local CLIs. On Windows with Node but no npm on PATH, use `./node_modules/.bin/cf.cmd workers types`, `./node_modules/.bin/vp.cmd check`, and `./node_modules/.bin/vp.cmd test`. Resolve failed checks before deploying. If Miniflare fails to open its temporary databases in a managed sandbox, request permission to rerun the same tests outside it.
- Run `cf deploy --dry-run` using the project CLI. In PowerShell, use `& ./node_modules/.bin/cf.cmd deploy --dry-run`. Confirm that it builds the expected Worker and bindings.

## Rollout

Deploy only when the user has authorized a live rollout. Use the existing Cloudflare login and preserve the deployed `INVITE_SECRET` so previously issued codes keep working. Leave `--secrets-file` unset for a routine rollout and avoid `--force`.

```powershell
& ./node_modules/.bin/cf.cmd deploy --message 'Describe the session server update' --durable-objects-code-update-mode deferred
```

Deferred Durable Object updates let active rooms adopt the new code after hibernation. If the deploy reports a target mismatch or a traffic conflict, resolve it before publishing. If the command outcome is uncertain, check the active deployment before retrying to avoid uploading another version.

## Verify

Record the Worker URL and current version ID from the deploy output. Set `$sessionOrigin` to that URL after verifying it against the desktop project default. Run these read-only requests:

```powershell
$invite = Invoke-WebRequest -Uri "$sessionOrigin/invite" -TimeoutSec 15 -SkipHttpErrorCheck
$socket = Invoke-WebRequest -Uri "$sessionOrigin/sessions/00000000-0000-0000-0000-000000000000/socket" -TimeoutSec 15 -SkipHttpErrorCheck
$invite.StatusCode
$invite.Content -match 'Open in Poe Lurker'
$socket.StatusCode
```

Expect HTTP 200, `True`, and HTTP 401 respectively. A 503 from the socket route warrants checking the deployed invite secret binding before reporting success. Report the version and the checks that passed. These checks verify public reachability and rejection of an unauthenticated connection. A live share-and-join test requires a separately authorized client session.
