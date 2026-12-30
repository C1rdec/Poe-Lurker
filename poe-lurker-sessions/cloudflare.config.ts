import { readFileSync } from "node:fs";
import { URL } from "node:url";
import { bindings, defineConfig, exports } from "cf/config";
import * as entrypoint from "./src/index.ts" with { type: "cf-worker" };

const patrons = readFileSync(new URL("../assets/Patrons", import.meta.url), "utf8").trim();
if (patrons !== "" && !/^[0-9]+(?:;[0-9]+)*$/.test(patrons)) {
	throw new Error("assets/Patrons must contain exact semicolon-separated Patreon IDs.");
}

const limits = {
	creationPaused: false,
	patronDaily: 5,
	globalDaily: 100,
	connections: 8,
	idleMs: 2 * 60 * 60 * 1000,
	lifetimeMs: 24 * 60 * 60 * 1000,
	reservationMs: 60 * 1000,
	socketMessagesPerSecond: 12,
	roomWritesPerSecond: 6,
	roomWrites: 4096,
};

if (limits.reservationMs >= Math.min(limits.idleMs, limits.lifetimeMs)) {
	throw new Error("The reservation timeout must be shorter than both room expiry limits.");
}

export default defineConfig({
	worker: {
		name: "poe-lurker-sessions",
		compatibilityDate: "2026-12-17",
		entrypoint,
		observability: {
			logs: { enabled: true, invocationLogs: false },
			traces: { enabled: false },
		},
		env: {
			PATRONS: bindings.text(patrons),
			INVITE_SECRET: bindings.secret(),
			CREATION_RATE: bindings.rateLimit({ namespace: "1001", simple: { limit: 20, period: 60 } }),
			LIMITS: bindings.json(limits),
		},
		exports: {
			SessionRoom: exports.durableObject({ storage: "sqlite" }),
			SessionQuota: exports.durableObject({ storage: "sqlite" }),
		},
	},
});
