import { defineConfig, passthroughImageService } from "astro/config";

// Only build.ts runs Astro: it also writes the headers, checks the result and puts it into upload/.
export default defineConfig({
  site: "https://umbrapen.com",
  output: "static",
  outDir: "./.built",
  trailingSlash: "never",
  // privacy.html, which Cloudflare serves at /privacy. Files with a hash in their name go into assets/.
  build: { format: "file", assets: "assets", inlineStylesheets: "never" },
  // Leaves out line breaks where no visitor would see them, and nothing else.
  compressHTML: true,
  // The pictures are finished files.
  image: { service: passthroughImageService() },
  devToolbar: { enabled: false },
  vite: {
    // 128 is Lightning CSS's Features.MediaRangeSyntax: `max-width` stays, where it would otherwise write `width<=`, which
    // older Safari ignores. Not `build.cssTarget`: for an older browser that would also rewrite every light-dark().
    css: { lightningcss: { include: 128 } },
    // Scripts stand in the page, so that the policy can allow each by its hash. Nothing else does: the policy forbids it.
    build: { assetsInlineLimit: (file) => file.endsWith(".js") },
  },
});
