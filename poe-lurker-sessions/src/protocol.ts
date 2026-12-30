export const version = 1;
export const maxPayload = 64 * 1024;
export const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/;

export interface Item {
	// Advanced clipboard text preserves the modifiers and flags available to Affix Lens.
	schemaVersion: 1;
	game: "poe1" | "poe2";
	dataVersion: "clipboard-1";
	baseType: string;
	itemLevel: number;
	rarity: string;
	clipboardText: string;
	title: string;
	affixes: Array<{
		text: string;
		kind: string;
		tier: string;
		isNew: boolean;
		modifierIndex: number | null;
	}>;
}

export interface CraftResult {
	action: string;
	summary: string;
}

export interface Snapshot {
	version: number;
	roomId: string;
	revision: number;
	item: Item | null;
	craftResult: CraftResult | null;
}

export interface Update {
	version: number;
	updateId: string;
	expectedRevision: number;
	kind: "replace" | "edit" | "craft";
	item: Item;
	craftResult?: CraftResult | null;
}

interface CreateRequest {
	version: number;
	requestId: string;
	item: Item | null;
}

type WireKey =
	| keyof Item
	| keyof Item["affixes"][number]
	| keyof CraftResult
	| keyof Snapshot
	| keyof Update
	| keyof CreateRequest
	| "count"
	| "second"
	| "snapshot"
	| "type";
// The boundary narrows each field separately before accepting a protocol message.
// oxlint-disable-next-line quality/no-unsafe-dictionary-type
type WireFields = { [Property in WireKey]?: unknown };

export function object(value: unknown): value is WireFields {
	return value !== null && typeof value === "object" && !Array.isArray(value);
}

function bounded(value: unknown, max: number, min = 1): value is string {
	return typeof value === "string" && value.length >= min && value.length <= max;
}

function integer(value: unknown, max: number): value is number {
	return typeof value === "number" && Number.isSafeInteger(value) && value >= 0 && value <= max;
}

export function validItem(value: unknown): value is Item {
	return (
		object(value) &&
		value.schemaVersion === 1 &&
		value.dataVersion === "clipboard-1" &&
		(value.game === "poe1" || value.game === "poe2") &&
		bounded(value.baseType, 256) &&
		integer(value.itemLevel, 200) &&
		bounded(value.rarity, 32) &&
		bounded(value.clipboardText, 32_768) &&
		bounded(value.title, 512) &&
		Array.isArray(value.affixes) &&
		value.affixes.length <= 128 &&
		value.affixes.every(
			(affix: unknown) =>
				object(affix) &&
				bounded(affix.text, 1024) &&
				bounded(affix.kind, 32, 0) &&
				bounded(affix.tier, 32, 0) &&
				typeof affix.isNew === "boolean" &&
				(affix.modifierIndex === null || integer(affix.modifierIndex, 1024)),
		)
	);
}

export function validUpdate(value: unknown): value is Update {
	return (
		object(value) &&
		value.version === version &&
		bounded(value.updateId, 36) &&
		uuid.test(value.updateId) &&
		integer(value.expectedRevision, Number.MAX_SAFE_INTEGER) &&
		validItem(value.item) &&
		(((value.kind === "replace" || value.kind === "edit") &&
			(value.craftResult === null || value.craftResult === undefined)) ||
			(value.kind === "craft" && validCraftResult(value.craftResult)))
	);
}

function validCraftResult(value: unknown): value is CraftResult {
	return object(value) && bounded(value.action, 128) && bounded(value.summary, 4096);
}

export function validSnapshot(value: unknown): value is Snapshot {
	return (
		object(value) &&
		value.version === version &&
		typeof value.roomId === "string" &&
		uuid.test(value.roomId) &&
		integer(value.revision, Number.MAX_SAFE_INTEGER) &&
		((value.item === null && value.revision === 0 && value.craftResult === null) ||
			(validItem(value.item) &&
				(value.craftResult === null || validCraftResult(value.craftResult))))
	);
}

export function error(code: string, status: number): Response {
	return Response.json({ code }, { status, headers: { "Cache-Control": "no-store" } });
}

export async function readCreateRequest(request: Request): Promise<CreateRequest | null> {
	const reader = request.body?.getReader();
	if (!reader) {
		return null;
	}
	const decoder = new TextDecoder("utf-8", { fatal: true });
	let input = "";
	let size = 0;
	try {
		for (;;) {
			const chunk = await reader.read();
			if (chunk.done) {
				const body: unknown = JSON.parse(input + decoder.decode());
				if (
					!object(body) ||
					body.version !== version ||
					typeof body.requestId !== "string" ||
					!uuid.test(body.requestId) ||
					(body.item !== null && !validItem(body.item))
				) {
					return null;
				}
				return { version, requestId: body.requestId, item: body.item };
			}
			const value: unknown = chunk.value;
			if (!ArrayBuffer.isView(value)) {
				return null;
			}
			size += value.byteLength;
			if (size > maxPayload) {
				await reader.cancel();
				return null;
			}
			input += decoder.decode(value, { stream: true });
		}
	} catch {
		return null;
	} finally {
		reader.releaseLock();
	}
}
