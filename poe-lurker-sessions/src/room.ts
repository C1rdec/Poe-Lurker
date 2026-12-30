import { DurableObject } from "cloudflare:workers";
import {
	error,
	maxPayload,
	object,
	uuid,
	validSnapshot,
	validUpdate,
	version,
} from "./protocol.ts";
import type { Item, Snapshot } from "./protocol.ts";

interface State extends Record<string, SqlStorageValue> {
	snapshot: string;
	idle: number;
	expires: number;
	window: number;
	writes: number;
}

export class SessionRoom extends DurableObject<Env> {
	private sql = this.ctx.storage.sql;

	constructor(ctx: DurableObjectState, env: Env) {
		super(ctx, env);
		this.sql.exec(
			"CREATE TABLE IF NOT EXISTS room (id INTEGER PRIMARY KEY, snapshot TEXT, idle INTEGER, expires INTEGER, window INTEGER, writes INTEGER)",
		);
		this.sql.exec("CREATE TABLE IF NOT EXISTS accepted (id TEXT PRIMARY KEY, revision INTEGER)");
		this.ctx.setWebSocketAutoResponse(new WebSocketRequestResponsePair("ping", "pong"));
	}

	async initialize(roomId: string, deadline: number, expires: number, item: Item | null) {
		const state = this.state();
		if (state) {
			return state.idle > Date.now();
		}
		if (deadline <= Date.now()) {
			return false;
		}

		const idle = Math.min(expires, Date.now() + this.env.LIMITS.idleMs);
		const snapshot: Snapshot = { version, roomId, revision: 0, item, craftResult: null };
		// Schedule cleanup before inserting the row. Input gates serialize storage access.
		await this.ctx.storage.setAlarm(idle);
		this.sql.exec(
			"INSERT OR IGNORE INTO room VALUES (1, ?, ?, ?, 0, 0)",
			JSON.stringify(snapshot),
			idle,
			expires,
		);
		return true;
	}

	isLive() {
		const state = this.state();
		return !!state && state.idle > Date.now();
	}

	fetch() {
		const state = this.state();
		const now = Date.now();
		if (!state || state.idle <= now) {
			return error("expired", 410);
		}
		const clients = this.ctx
			.getWebSockets()
			.filter((socket) => socket.readyState === WebSocket.OPEN);
		if (clients.length >= this.env.LIMITS.connections) {
			return error("room_full", 429);
		}
		const snapshot: unknown = JSON.parse(state.snapshot);
		if (!validSnapshot(snapshot)) {
			return error("stored_schema_unsupported", 409);
		}
		const pair = new WebSocketPair();
		this.ctx.acceptWebSocket(pair[1]);
		this.refreshIdle(state, now);
		this.send(pair[1], { type: "snapshot", snapshot });
		console.log("session_connections", clients.length + 1);
		return new Response(null, { status: 101, webSocket: pair[0] });
	}

	webSocketMessage(socket: WebSocket, message: string | ArrayBuffer) {
		const now = Date.now();
		const throttle: unknown = socket.deserializeAttachment();
		const second = Math.floor(now / 1000);
		const count =
			object(throttle) && throttle.second === second && typeof throttle.count === "number"
				? throttle.count + 1
				: 1;
		socket.serializeAttachment({ second, count });
		if (count > this.env.LIMITS.socketMessagesPerSecond) {
			socket.close(1008, "rate_limited");
			return;
		}

		const state = this.state();
		if (!state || state.idle <= now) {
			socket.close(4001, "expired");
			return;
		}
		let update: unknown;
		try {
			if (
				typeof message === "string" &&
				message.length <= maxPayload &&
				new TextEncoder().encode(message).byteLength <= maxPayload
			) {
				update = JSON.parse(message);
			}
		} catch {
			// The validation response below also covers malformed JSON.
		}
		if (!validUpdate(update)) {
			const updateId =
				object(update) && typeof update.updateId === "string" && uuid.test(update.updateId)
					? update.updateId
					: undefined;
			this.send(socket, { type: "error", code: "invalid_update", updateId });
			return;
		}

		const snapshot: unknown = JSON.parse(state.snapshot);
		if (!validSnapshot(snapshot)) {
			socket.close(4002, "stored_schema_unsupported");
			return;
		}
		const accepted = this.sql
			.exec<{ revision: number }>("SELECT revision FROM accepted WHERE id = ?", update.updateId)
			.toArray()[0];
		if (accepted) {
			this.send(socket, {
				type: "ack",
				updateId: update.updateId,
				revision: accepted.revision,
				snapshot,
			});
			return;
		}
		if (update.expectedRevision !== snapshot.revision) {
			this.send(socket, { type: "conflict", updateId: update.updateId, snapshot });
			return;
		}
		if (snapshot.item === null && update.kind !== "replace") {
			this.send(socket, { type: "error", code: "invalid_update", updateId: update.updateId });
			return;
		}
		const writes = state.window === second ? state.writes : 0;
		if (
			writes >= this.env.LIMITS.roomWritesPerSecond ||
			snapshot.revision >= this.env.LIMITS.roomWrites
		) {
			this.send(socket, { type: "error", code: "room_write_limit", updateId: update.updateId });
			return;
		}
		const next: Snapshot = {
			...snapshot,
			revision: snapshot.revision + 1,
			item: update.item,
			craftResult: update.kind === "craft" ? (update.craftResult ?? null) : null,
		};
		const serializedSnapshot = JSON.stringify(next);
		this.ctx.storage.transactionSync(() => {
			this.sql.exec(
				"UPDATE room SET snapshot = ?, idle = ?, window = ?, writes = ? WHERE id = 1",
				serializedSnapshot,
				Math.min(state.expires, now + this.env.LIMITS.idleMs),
				second,
				writes + 1,
			);
			this.sql.exec("INSERT INTO accepted VALUES (?, ?)", update.updateId, next.revision);
		});

		this.send(socket, {
			type: "ack",
			updateId: update.updateId,
			revision: next.revision,
			snapshot: next,
		});
		const broadcast = `{"type":"snapshot","snapshot":${serializedSnapshot}}`;
		for (const peer of this.ctx.getWebSockets()) {
			if (peer !== socket) {
				this.send(peer, broadcast);
			}
		}
		console.log("session_write_accepted");
	}

	webSocketClose(socket: WebSocket) {
		const open = this.ctx
			.getWebSockets()
			.filter((peer) => peer !== socket && peer.readyState === WebSocket.OPEN);
		console.log("session_connections", open.length);
	}

	async alarm() {
		const state = this.state();
		if (state && state.idle > Date.now()) {
			await this.ctx.storage.setAlarm(state.idle);
			return;
		}
		for (const socket of this.ctx.getWebSockets()) {
			socket.close(4001, "expired");
		}
		this.ctx.storage.transactionSync(() => {
			this.sql.exec("DELETE FROM room");
			this.sql.exec("DELETE FROM accepted");
		});
	}

	private state() {
		return this.sql
			.exec<State>("SELECT snapshot, idle, expires, window, writes FROM room WHERE id = 1")
			.toArray()[0];
	}

	private refreshIdle(state: State, now: number) {
		this.sql.exec(
			"UPDATE room SET idle = ? WHERE id = 1",
			Math.min(state.expires, now + this.env.LIMITS.idleMs),
		);
	}

	private send(socket: WebSocket, message: object | string) {
		if (socket.readyState === WebSocket.OPEN) {
			try {
				socket.send(typeof message === "string" ? message : JSON.stringify(message));
			} catch {
				// The connection can close between the state check and the send.
			}
		}
	}
}
