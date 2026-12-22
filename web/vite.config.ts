import { defineConfig } from "vite";

export default defineConfig({
  // This computer only (ADR 0011: the agent's listener is what serves other devices). Never pass --host.
  server: { host: "localhost" },
  preview: { host: "localhost" },
  // Vite's preload polyfill calls fetch, and the page's only traffic is its own WebSocket.
  build: { modulePreload: { polyfill: false } },
});
