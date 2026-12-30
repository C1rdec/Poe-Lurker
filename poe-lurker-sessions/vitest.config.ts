import { cloudflareTest } from "@cloudflare/vitest-plugin";
import { defineConfig } from "vite-plus";

export default defineConfig({
	plugins: [
		cloudflareTest({
			config: true,
			miniflare: { bindings: { INVITE_SECRET: "local-test-key-for-affix-lens-only" } },
		}),
	],
});
