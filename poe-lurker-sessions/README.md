# Affix Lens sessions

This Worker serves the invite page and synchronizes Affix Lens rooms. It uses two
SQLite-backed Durable Objects and the Workers rate-limit binding.

## Deploy

1. Set `INVITE_SECRET` as a Cloudflare Worker secret. Use at least 32 bytes of
   random secret material and keep the value stable for the lifetime of issued
   invites.
2. Run `npm ci`, `npm run check`, `npm test -- --run`, and `npm run deploy`
   from this directory. The Cloudflare configuration validates and embeds
   `../assets/Patrons` at build time.
3. Poe Lurker embeds the Worker URL from its project file. To use another
   deployment, pass `-p:ItemInspectionSessionsUrl=https://<worker>.workers.dev`
   when building or set `POE_LURKER_SESSIONS_URL` before launching. Use the same
   origin on host and guest installations.

In Streamer Mode, a Patron can select **Share Session** from the Item Inspector's
session menu, even with an empty inspector. Poe Lurker copies the join code and
also offers **Copy join code** in the menu. Guests can select **Join Session**
from the same menu and paste the code. Existing invite links also join through
Poe Lurker when Streamer Mode is enabled. Membership verification runs when hosting.

The `LIMITS` binding controls new allocations, connection limits, and retention.
Set `creationPaused` to pause new allocations while allowing existing rooms to
continue. Logs record creation attempts, quota rejections, accepted writes,
connection counts, and rejected connections.

Protocol 1 shares the advanced clipboard state and the affixes Affix Lens
currently renders. The Worker accepts revisioned edit and craft submissions,
including an optional current craft result. The desktop capture and refresh
flows use replacement submissions. The separate crafting feature will define
the craft-ready item schema and connect its edit and craft actions.

Before a public beta, perform the real Patreon and two-client Windows checks in
the [shared sessions spec](../spec/spec-item-inspector-shared-sessions.md).
