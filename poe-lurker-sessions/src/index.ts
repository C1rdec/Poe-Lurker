import { error, readCreateRequest, uuid } from "./protocol.ts";
import { verifyPatron } from "./patreon.ts";

export { SessionRoom } from "./room.ts";
export { SessionQuota } from "./quota.ts";

const encoder = new TextEncoder();
const credentialPattern = /^([0-9]{13})\.([A-Za-z0-9_-]{43})$/;

function signingKey(secret: string) {
	return crypto.subtle.importKey(
		"raw",
		encoder.encode(secret),
		{ name: "HMAC", hash: "SHA-256" },
		false,
		["sign", "verify"],
	);
}

async function credential(secret: string, room: string, expires: number) {
	const signature = await crypto.subtle.sign(
		"HMAC",
		await signingKey(secret),
		encoder.encode(room + "." + expires),
	);
	return (
		expires +
		"." +
		btoa(String.fromCharCode(...new Uint8Array(signature)))
			.replaceAll("+", "-")
			.replaceAll("/", "_")
			.replace(/=$/, "")
	);
}

async function checkCredential(secret: string, room: string, token: string) {
	const match = credentialPattern.exec(token);
	if (!match) {
		return "invalid_invite";
	}
	const [, expiry, signature] = match;
	const bytes = Uint8Array.from(
		atob(signature.replaceAll("-", "+").replaceAll("_", "/") + "="),
		(c) => c.charCodeAt(0),
	);
	if (
		!(await crypto.subtle.verify(
			"HMAC",
			await signingKey(secret),
			bytes,
			encoder.encode(room + "." + expiry),
		))
	) {
		return "invalid_invite";
	}
	return Number(expiry) <= Date.now() ? "expired" : null;
}

const invitePage = `<!doctype html>
<html lang="en">
<head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Affix Lens session</title>
<style>
body{color-scheme:dark;background:#0c0b0e;color:#eee8f3;font:1rem system-ui;margin:12vh auto;padding:24px;max-width:36rem}
a{color:#c7beff} input{display:block;width:100%;box-sizing:border-box;margin:8px 0;padding:10px} button{padding:8px 12px}
</style></head>
<body><main><h1>Join an Affix Lens session</h1>
<p id="invalid">Open the full invite link to get the join code.</p>
<div id="invite" hidden><p><a id="open">Open in Poe Lurker</a></p>
<label for="code">Or paste this code into Affix Lens on Windows</label>
<input id="code" readonly><button id="copy" type="button">Copy code</button> <span role="status" id="status"></span></div>
<script src="/invite.js" defer></script></main></body></html>`;

const inviteScript = `
const code = location.hash.slice(1);
if (/^[0-9a-f-]{36}\\.[0-9]{13}\\.[A-Za-z0-9_-]{43}$/.test(code)) {
	document.querySelector("#invalid").hidden = true;
	document.querySelector("#invite").hidden = false;
	document.querySelector("#open").href = "poelurker://affix-lens/" + code;
	const input = document.querySelector("#code");
	input.value = code;
	document.querySelector("#copy").onclick = async () => {
		try {
			await navigator.clipboard.writeText(code);
			document.querySelector("#status").textContent = "Copied";
		} catch {
			input.select();
		}
	};
}
`;

export default {
	async fetch(request: Request, env, ctx) {
		const url = new URL(request.url);
		if (request.method === "GET" && (url.pathname === "/invite" || url.pathname === "/invite.js")) {
			const script = url.pathname.endsWith(".js");
			return new Response(script ? inviteScript : invitePage, {
				headers: {
					"Content-Type": script ? "text/javascript; charset=utf-8" : "text/html; charset=utf-8",
					"Content-Security-Policy":
						"default-src 'none'; script-src 'self'; style-src 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'",
					"Referrer-Policy": "no-referrer",
					"Cache-Control": "no-store",
					"X-Content-Type-Options": "nosniff",
				},
			});
		}

		const socket = /^\/sessions\/([^/]+)\/socket$/.exec(url.pathname);
		if (socket && uuid.test(socket[1]) && request.method === "GET") {
			const room = socket[1];
			const token = request.headers.get("Authorization")?.replace(/^Bearer /, "") ?? "";
			if (!env.INVITE_SECRET || env.INVITE_SECRET.length < 32) {
				return error("unavailable", 503);
			}
			const rejected = await checkCredential(env.INVITE_SECRET, room, token);
			if (rejected) {
				console.log("session_connection_rejected", rejected);
				return error(rejected, rejected === "expired" ? 410 : 401);
			}
			if (request.headers.get("Upgrade")?.toLowerCase() !== "websocket") {
				return error("upgrade_required", 426);
			}
			// A new internal request keeps the credential out of the Durable Object.
			const response = await ctx.exports.SessionRoom.getByName(room).fetch(
				new Request("https://room.internal/socket", {
					headers: { Upgrade: "websocket" },
				}),
			);
			if (response.status !== 101) {
				console.log("session_connection_rejected", response.status);
			}
			return response;
		}

		if (url.pathname !== "/sessions" || request.method !== "POST") {
			return error("not_found", 404);
		}
		if (url.protocol !== "https:") {
			return error("https_required", 400);
		}
		console.log("session_creation_attempt");
		const key = request.headers.get("CF-Connecting-IP") ?? "local";
		if (!(await env.CREATION_RATE.limit({ key })).success) {
			return error("rate_limited", 429);
		}
		if (!env.INVITE_SECRET || env.INVITE_SECRET.length < 32) {
			return error("unavailable", 503);
		}
		const auth = request.headers.get("Authorization");
		if (!auth?.startsWith("Bearer ") || auth.length < 8 || auth.length > 4096) {
			return error("sign_in_required", 401);
		}
		const body = await readCreateRequest(request);
		if (!body) {
			return error("invalid_request", 400);
		}

		const identity = await verifyPatron(auth.slice(7), env.PATRONS);
		if (!("patron" in identity)) {
			return error(identity.code, identity.status);
		}

		const quota = ctx.exports.SessionQuota.getByName("global");
		for (let attempt = 0; attempt < 2; attempt++) {
			const result = await quota.reserve(identity.patron, body.requestId);
			if (!("reservation" in result)) {
				return error(result.code, result.status);
			}
			const { roomId, deadline, expires } = result.reservation;
			const ready = await ctx.exports.SessionRoom.getByName(roomId).initialize(
				roomId,
				deadline,
				expires,
				body.item,
			);
			if (ready) {
				await quota.confirm(identity.patron, roomId);
				const token = await credential(env.INVITE_SECRET, roomId, expires);
				const code = roomId + "." + token;
				return Response.json(
					{ roomId, code, invite: url.origin + "/invite#" + code },
					{
						headers: { "Cache-Control": "no-store" },
					},
				);
			}
			await quota.retire(identity.patron, roomId);
			if (result.repeated) {
				return error("expired", 410);
			}
		}
		return error("unavailable", 503);
	},
} satisfies ExportedHandler<Env>;
