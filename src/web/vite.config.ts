import { fileURLToPath, URL } from "node:url";
import tailwindcss from "@tailwindcss/vite";
import react from "@vitejs/plugin-react";
import { defineConfig } from "vitest/config";

export default defineConfig({
  plugins: [react(), tailwindcss()],
  resolve: {
    alias: {
      "@": fileURLToPath(new URL("./src", import.meta.url)),
    },
  },
  server: {
    // The backend (dotnet watch) listens here; see src/MyBetterRenault.Api/Properties/launchSettings.json.
    proxy: {
      "/api": "http://127.0.0.1:5080",
      // The blocked screen links to it.
      "/health": "http://127.0.0.1:5080",
    },
  },
  test: {
    globals: true,
    environment: "jsdom",
    setupFiles: ["./src/test/setup.ts"],
    restoreMocks: true,
  },
});
