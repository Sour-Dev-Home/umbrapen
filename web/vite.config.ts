import { defineConfig } from "vite";

export default defineConfig({
  // This computer only (ADR 0011: nothing listens on the network yet). Never pass --host.
  server: { host: "localhost" },
  preview: { host: "localhost" },
  // Vite's preload polyfill calls fetch, and the page must hold no network code.
  build: { modulePreload: { polyfill: false } },
});
