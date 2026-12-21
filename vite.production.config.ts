import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import { cloudflare } from "@cloudflare/vite-plugin";

// Keep the regular npm test/dev build on wrangler.jsonc. Use this explicit
// config when building the live app.riftpulse.me Worker and its asset bundle.
export default defineConfig({
  plugins: [
    react(),
    cloudflare({
      configPath: "wrangler.production.jsonc",
      viteEnvironment: { name: "worker" },
    }),
  ],
  environments: {
    worker: { build: { sourcemap: true } },
  },
});
