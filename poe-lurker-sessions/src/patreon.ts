const identityUrl = new URL("https://www.patreon.com/api/oauth2/v2/identity");
identityUrl.searchParams.set("include", "memberships.campaign");
identityUrl.searchParams.set(
	"fields[member]",
	"currently_entitled_amount_cents,patron_status,is_free_trial",
);

interface Resource {
	type?: string;
	id?: string;
	attributes?: {
		currently_entitled_amount_cents?: number;
		patron_status?: string;
		is_free_trial?: boolean;
	};
	relationships?: { campaign?: { data?: Resource }; memberships?: { data?: Array<Resource> } };
}

export async function verifyPatron(
	token: string,
	allowlist: string,
): Promise<{ patron: string } | { code: string; status: number }> {
	try {
		const response = await fetch(identityUrl, {
			headers: {
				Authorization: "Bearer " + token,
				Accept: "application/vnd.api+json",
				"User-Agent": "PoeLurker-AffixLens/1.0",
			},
			redirect: "manual",
			signal: AbortSignal.timeout(8000),
		});
		if (response.status === 401 || response.status === 403) {
			return { code: "sign_in_required", status: 401 };
		}
		if (!response.ok) {
			console.warn("patreon_identity_http_error", response.status);
			return { code: "patreon_unavailable", status: 503 };
		}
		const { data, included } = await response.json<{
			data?: Resource;
			included?: Array<Resource>;
		}>();
		if (data?.type !== "user" || typeof data.id !== "string" || !/^[0-9]+$/.test(data.id)) {
			console.warn("patreon_identity_invalid_response");
			return { code: "patreon_unavailable", status: 503 };
		}
		if (allowlist.split(";").includes(data.id)) {
			return { patron: data.id };
		}

		const memberships = data.relationships?.memberships?.data;
		if (!Array.isArray(memberships)) {
			return { code: "sign_in_required", status: 401 };
		}
		const paid = included?.some(
			(member) =>
				member.type === "member" &&
				memberships.some((link) => link.type === "member" && link.id === member.id) &&
				member.relationships?.campaign?.data?.id === "3779584" &&
				(member.attributes?.currently_entitled_amount_cents ?? 0) > 0 &&
				member.attributes?.patron_status !== "declined_patron" &&
				member.attributes?.is_free_trial !== true,
		);
		return paid ? { patron: data.id } : { code: "ineligible", status: 403 };
	} catch {
		console.warn("patreon_identity_request_failed");
		return { code: "patreon_unavailable", status: 503 };
	}
}
