import { exports } from "cloudflare:workers";
import { evictDurableObject, runDurableObjectAlarm, runInDurableObject } from "cloudflare:test";
import { afterEach, beforeEach, expect, it, vi } from "vite-plus/test";
import { object, validSnapshot } from "../src/protocol.ts";
import type { Item, Snapshot, Update } from "../src/protocol.ts";

const host = "https://example.com";
const fetchWorker = (url: string, init?: RequestInit) => exports.default.fetch(url, init);
const item: Item = {
	schemaVersion: 1,
	game: "poe2",
	dataVersion: "clipboard-1",
	baseType: "Iron Ring",
	itemLevel: 60,
	rarity: "Rare",
	clipboardText: "Rarity: Rare\nIron Ring",
	title: "Iron Ring",
	affixes: [],
};

const patreon = vi.fn<typeof fetch>();

function identity(id: string, cents = 500, status = "active_patron", campaign = "3779584") {
	patreon.mockImplementationOnce(async (url, options) => {
		expect(String(url)).toMatch(/^https:\/\/www\.patreon\.com\/api\/oauth2\/v2\/identity\?/);
		expect(new Headers(options?.headers).get("Authorization")).toBe("Bearer test-oauth");
		return Response.json({
			data: {
				type: "user",
				id,
				relationships: { memberships: { data: [{ type: "member", id: "member" }] } },
			},
			included: [
				{
					type: "member",
					id: "member",
					attributes: { currently_entitled_amount_cents: cents, patron_status: status },
					relationships: { campaign: { data: { id: campaign } } },
				},
			],
		});
	});
}

beforeEach(() => {
	patreon.mockReset();
	patreon.mockRejectedValue(new Error("Unexpected Patreon request"));
	vi.stubGlobal("fetch", patreon);
});

afterEach(() => {
	vi.unstubAllGlobals();
});

async function create(requestId: string = crypto.randomUUID(), initial: Item | null = item) {
	return fetchWorker(host + "/sessions", {
		method: "POST",
		headers: { Authorization: "Bearer test-oauth", "CF-Connecting-IP": crypto.randomUUID() },
		body: JSON.stringify({ version: 1, requestId, item: initial }),
	});
}

async function createRoom(id: string, initial: Item | null = item) {
	identity(id);
	const response = await create(undefined, initial);
	expect(response.status).toBe(200);
	return response.json<{ roomId: string; code: string; invite: string }>();
}

interface Frame {
	type: string;
	revision?: number;
	snapshot?: Snapshot;
}

function open(room: { roomId: string; code: string }) {
	return fetchWorker(host + "/sessions/" + room.roomId + "/socket", {
		headers: { Authorization: "Bearer " + room.code.slice(37), Upgrade: "websocket" },
	});
}

async function connect(room: { roomId: string; code: string }) {
	const response = await open(room);
	expect(response.status).toBe(101);
	const socket = response.webSocket!;
	const queue: Array<Frame> = [];
	let waiter: ((frame: Frame) => void) | undefined;
	socket.addEventListener("message", (event) => {
		if (typeof event.data !== "string") {
			throw new Error("expected a text frame");
		}
		const data: unknown = JSON.parse(event.data);
		if (!object(data) || typeof data.type !== "string") {
			throw new Error("invalid session frame");
		}
		const frame: Frame = {
			type: data.type,
			revision: typeof data.revision === "number" ? data.revision : undefined,
			snapshot: validSnapshot(data.snapshot) ? data.snapshot : undefined,
		};
		if (waiter) {
			const resolve = waiter;
			waiter = undefined;
			resolve(frame);
		} else {
			queue.push(frame);
		}
	});
	socket.accept();
	return {
		socket,
		next: () => {
			const frame = queue.shift();
			return frame
				? Promise.resolve(frame)
				: new Promise<Frame>((resolve) => {
						waiter = resolve;
					});
		},
	};
}

it("serves a passive invite page and restricts credentials to their own room", async () => {
	const room = await createRoom("100");
	expect(new URL(room.invite).hash).toBe("#" + room.code);
	const response = await fetchWorker(host + "/invite");
	expect(await response.text()).toContain("Open in Poe Lurker");
	expect(response.headers.get("Referrer-Policy")).toBe("no-referrer");
	expect((await open({ ...room, roomId: crypto.randomUUID() })).status).toBe(401);
	const client = await connect(room);
	expect(await client.next()).toMatchObject({ type: "snapshot", snapshot: { revision: 0, item } });
	client.socket.close();
});

it("checks campaign, paid entitlement, allowlisted identities, and Patreon failures", async () => {
	identity("101", 0, "active_patron");
	expect(await (await create()).json()).toEqual({ code: "ineligible" });
	identity("101", 500, "declined_patron");
	expect((await create()).status).toBe(403);
	identity("101", 500, "active_patron", "other");
	expect((await create()).status).toBe(403);
	identity("101", 500, "former_patron");
	expect((await create()).status).toBe(200);
	identity("32375850", 0, "former_patron");
	expect((await create()).status).toBe(200);

	for (const [status, code] of [
		[401, "sign_in_required"],
		[503, "patreon_unavailable"],
	] as const) {
		patreon.mockResolvedValueOnce(Response.json({}, { status }));
		expect(await (await create()).json()).toEqual({ code });
	}
});

it("reuses a single reservation across concurrent creation and preserves its seed", async () => {
	for (let i = 0; i < 3; i++) {
		identity("102");
	}
	const requestId = crypto.randomUUID();
	const responses = await Promise.all([create(requestId), create(requestId), create()]);
	const rooms = await Promise.all(
		responses.map((response) => response.json<{ roomId: string; code: string }>()),
	);
	expect(rooms.map((room) => room.roomId)).toEqual(Array(3).fill(rooms[0].roomId));
	const client = await connect(rooms[0]);
	expect((await client.next()).snapshot?.item).toEqual(item);
	client.socket.close();
});

it("starts with an empty snapshot and broadcasts the first inspected item", async () => {
	const room = await createRoom("120", null);
	const a = await connect(room);
	const b = await connect(room);
	const empty = { revision: 0, item: null, craftResult: null };
	expect(await a.next()).toMatchObject({ type: "snapshot", snapshot: empty });
	expect(await b.next()).toMatchObject({ type: "snapshot", snapshot: empty });

	const update: Update = {
		version: 1,
		updateId: crypto.randomUUID(),
		expectedRevision: 0,
		kind: "replace",
		item,
	};
	a.socket.send(JSON.stringify({ ...update, updateId: crypto.randomUUID(), kind: "edit" }));
	expect(await a.next()).toMatchObject({ type: "error" });

	a.socket.send(JSON.stringify(update));
	const populated = { revision: 1, item, craftResult: null };
	expect(await a.next()).toMatchObject({ type: "ack", snapshot: populated });
	expect(await b.next()).toMatchObject({ type: "snapshot", snapshot: populated });
	a.socket.close();
	b.socket.close();
});

it("commits one racing update and acknowledges replay after reconnect and eviction", async () => {
	const room = await createRoom("103");
	const a = await connect(room);
	const b = await connect(room);
	await a.next();
	await b.next();
	const first: Update = {
		version: 1,
		updateId: crypto.randomUUID(),
		expectedRevision: 0,
		kind: "craft",
		item: { ...item, title: "Crafted Ring" },
		craftResult: { action: "test craft", summary: "Crafted" },
	};
	const second: Update = {
		...first,
		updateId: crypto.randomUUID(),
		kind: "replace",
		item,
		craftResult: null,
	};
	a.socket.send(JSON.stringify(first));
	b.socket.send(JSON.stringify(second));
	const messages = await Promise.all([a.next(), b.next()]);
	const loser = messages[0].type === "ack" ? b : a;
	const winner = loser === b ? first : second;
	expect((await loser.next()).type).toBe("conflict");
	expect(messages.map((message) => message.snapshot?.revision)).toEqual([1, 1]);
	a.socket.close();
	b.socket.close();

	await evictDurableObject(exports.SessionRoom.getByName(room.roomId), { webSockets: "close" });
	const reconnect = await connect(room);
	expect((await reconnect.next()).snapshot).toMatchObject({
		revision: 1,
		item: winner.item,
		craftResult: winner.craftResult,
	});
	reconnect.socket.send(JSON.stringify(winner));
	expect(await reconnect.next()).toMatchObject({
		type: "ack",
		revision: 1,
		snapshot: { revision: 1 },
	});
	reconnect.socket.send(
		JSON.stringify({ ...second, updateId: crypto.randomUUID(), expectedRevision: 1 }),
	);
	expect(await reconnect.next()).toMatchObject({
		type: "ack",
		revision: 2,
		snapshot: { craftResult: null },
	});
	reconnect.socket.close();
});

it("releases abandoned active reservations without refunding daily allocation slots", async () => {
	const quota = exports.SessionQuota.getByName("global");
	const patron = "105";
	const firstId = crypto.randomUUID();
	const attempt = await quota.reserve(patron, firstId);
	if (!("reservation" in attempt)) {
		throw new Error("expected a reservation");
	}

	await runInDurableObject(quota, (_, state) => {
		state.storage.sql.exec("UPDATE reservations SET deadline = 0 WHERE patron = ?", patron);
	});
	expect(await runDurableObjectAlarm(quota)).toBe(true);
	const retry = await quota.reserve(patron, firstId);
	expect(retry).toMatchObject({
		repeated: true,
		reservation: { roomId: attempt.reservation.roomId },
	});

	for (let i = 0; i < 4; i++) {
		const result = await quota.reserve(patron, crypto.randomUUID());
		if (!("reservation" in result)) {
			throw new Error("expected a reservation");
		}
		expect(result.reservation.roomId).not.toBe(attempt.reservation.roomId);
		await quota.retire(patron, result.reservation.roomId);
	}
	expect(await quota.reserve(patron, crypto.randomUUID())).toEqual({
		code: "quota_reached",
		status: 429,
	});
});

it("rate limits creation before Patreon and caps connections", async () => {
	const room = await createRoom("106");
	const clients = await Promise.all(Array.from({ length: 8 }, () => connect(room)));
	expect((await open(room)).status).toBe(429);
	for (const client of clients) {
		client.socket.close();
	}

	const ip = "203.0.113.42";
	for (let i = 0; i < 20; i++) {
		const response = await fetchWorker(host + "/sessions", {
			method: "POST",
			headers: { "CF-Connecting-IP": ip },
		});
		expect(response.status).toBe(401);
	}
	const blocked = await fetchWorker(host + "/sessions", {
		method: "POST",
		headers: { "CF-Connecting-IP": ip, Authorization: "Bearer blocked" },
	});
	expect(await blocked.json()).toEqual({ code: "rate_limited" });
	expect(patreon).toHaveBeenCalledTimes(1);
});

it("removes an expired snapshot and rejects the room's still-signed invite", async () => {
	const room = await createRoom("104");
	const stub = exports.SessionRoom.getByName(room.roomId);
	await runInDurableObject(stub, (_, state) => {
		state.storage.sql.exec("UPDATE room SET idle = 0");
	});
	expect(await runDurableObjectAlarm(stub)).toBe(true);
	expect((await open(room)).status).toBe(410);
	const records = await runInDurableObject(stub, (_, state) =>
		state.storage.sql.exec("SELECT * FROM room").toArray(),
	);
	expect(records).toEqual([]);
});
