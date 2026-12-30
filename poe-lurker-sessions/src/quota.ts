import { DurableObject, exports } from "cloudflare:workers";

const dayMs = 86_400_000;

interface Reservation extends Record<string, SqlStorageValue> {
	roomId: string;
	deadline: number;
	expires: number;
}

export class SessionQuota extends DurableObject<Env> {
	private sql = this.ctx.storage.sql;

	constructor(ctx: DurableObjectState, env: Env) {
		super(ctx, env);
		this.sql.exec(
			"CREATE TABLE IF NOT EXISTS reservations (roomId TEXT PRIMARY KEY, patron TEXT, request TEXT, day INTEGER, deadline INTEGER, expires INTEGER, active INTEGER, pending INTEGER, UNIQUE(patron, request))",
		);
		this.sql.exec(
			"CREATE UNIQUE INDEX IF NOT EXISTS one_active_room ON reservations (patron) WHERE active = 1",
		);
	}

	async reserve(
		patron: string,
		requestId: string,
	): Promise<{ reservation: Reservation; repeated: boolean } | { code: string; status: number }> {
		const now = Date.now();
		const day = Math.floor(now / dayMs);
		const limits = this.env.LIMITS;
		const result = this.ctx.storage.transactionSync(() => {
			const previous = this.sql
				.exec<Reservation>(
					"SELECT roomId, deadline, expires FROM reservations WHERE patron = ? AND request = ?",
					patron,
					requestId,
				)
				.toArray()[0];
			if (previous) {
				return { reservation: previous, repeated: true };
			}
			this.sql.exec(
				"UPDATE reservations SET active = 0 WHERE patron = ? AND expires <= ?",
				patron,
				now,
			);
			const active = this.sql
				.exec<Reservation>(
					"SELECT roomId, deadline, expires FROM reservations WHERE patron = ? AND active = 1",
					patron,
				)
				.toArray()[0];
			if (active) {
				return { reservation: active, repeated: false };
			}
			if (limits.creationPaused) {
				return { code: "creation_paused", status: 503 };
			}

			const daily = this.sql
				.exec<{ total: number; personal: number | null }>(
					"SELECT COUNT(*) AS total, SUM(patron = ?) AS personal FROM reservations WHERE day = ?",
					patron,
					day,
				)
				.one();
			if (daily.total >= limits.globalDaily || (daily.personal ?? 0) >= limits.patronDaily) {
				console.log("session_quota_rejected");
				return { code: "quota_reached", status: 429 };
			}

			const reservation = {
				roomId: crypto.randomUUID(),
				deadline: now + limits.reservationMs,
				expires: now + limits.lifetimeMs,
			};
			this.sql.exec(
				"INSERT INTO reservations VALUES (?, ?, ?, ?, ?, ?, 1, 1)",
				reservation.roomId,
				patron,
				requestId,
				day,
				reservation.deadline,
				reservation.expires,
			);
			return { reservation, repeated: false };
		});
		if ("reservation" in result && result.reservation) {
			await this.scheduleSweep();
		}
		return result;
	}

	confirm(patron: string, roomId: string) {
		this.sql.exec(
			"UPDATE reservations SET pending = 0 WHERE patron = ? AND roomId = ?",
			patron,
			roomId,
		);
	}

	retire(patron: string, roomId: string) {
		this.sql.exec(
			"UPDATE reservations SET active = 0, pending = 0 WHERE patron = ? AND roomId = ?",
			patron,
			roomId,
		);
	}

	async alarm() {
		const now = Date.now();
		const day = Math.floor(now / dayMs);
		this.sql.exec("DELETE FROM reservations WHERE day < ? AND expires <= ?", day, now);
		const missed = this.sql
			.exec<{ patron: string; roomId: string }>(
				"SELECT patron, roomId FROM reservations WHERE pending = 1 AND deadline <= ?",
				now,
			)
			.toArray();
		for (const { patron, roomId } of missed) {
			if (await exports.SessionRoom.getByName(roomId).isLive()) {
				this.confirm(patron, roomId);
			} else {
				// Release the active slot. Retain the day's allocation and request ID for idempotency.
				this.retire(patron, roomId);
			}
		}
		await this.scheduleSweep();
	}

	private async scheduleSweep() {
		const next = this.sql
			.exec<{ count: number; deadline: number | null }>(
				"SELECT COUNT(*) AS count, MIN(CASE WHEN pending = 1 THEN deadline END) AS deadline FROM reservations",
			)
			.one();
		if (next.count === 0) {
			return;
		}
		const midnight = (Math.floor(Date.now() / dayMs) + 1) * dayMs;
		const scheduled = Math.min(midnight, Math.max(Date.now() + 1000, next.deadline ?? midnight));
		const current = await this.ctx.storage.getAlarm();
		if (current === null || current > scheduled) {
			await this.ctx.storage.setAlarm(scheduled);
		}
	}
}
