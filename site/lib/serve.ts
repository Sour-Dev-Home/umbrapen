// Shows the finished folder on this PC as Cloudflare does, as far as docs/website.md knows it: /privacy, 404.html and the
// headers of `_headers`. `astro preview` wouldn't send those.
import { readFileSync } from "node:fs";
import { createServer, type Server } from "node:http";
import { extname, join } from "node:path";
import { filesIn } from "./check.ts";
import { rule } from "./headers.ts";

const KINDS: Record<string, string> = {
  ".css": "text/css; charset=utf-8",
  ".html": "text/html; charset=utf-8",
  ".ico": "image/x-icon",
  ".png": "image/png",
  ".svg": "image/svg+xml",
  ".txt": "text/plain; charset=utf-8",
  ".webp": "image/webp",
  ".woff2": "font/woff2",
};

/** The headers for one address: those of `/*`, changed by those of `/assets/*`. */
export function headersFor(headers: string, address: string): Record<string, string> {
  const sent = new Map(rule(headers, "/*").set);
  if (address.startsWith("/assets/")) {
    const { set, removed } = rule(headers, "/assets/*");
    for (const name of removed) sent.delete(name);
    // Cloudflare joins a header that two rules set.
    for (const [name, value] of set) sent.set(name, sent.has(name) ? `${sent.get(name)}, ${value}` : value);
  }
  return Object.fromEntries(sent);
}

/** Answers this PC alone. */
export function serve(folder: string, port: number): Promise<Server> {
  // The path always comes from this list, never from the request.
  const files = new Map(filesIn(folder).map((name) => [name, join(folder, name)]));
  files.delete("_headers");
  const headers = readFileSync(join(folder, "_headers"), "utf8");
  const server = createServer((request, response) => {
    const address = request.url!.split("?")[0]!;
    const name = address === "/" ? "index.html" : address.slice(1);
    const found = files.get(name) ?? files.get(`${name}.html`);
    const file = found ?? join(folder, "404.html");
    response.writeHead(found ? 200 : 404, { "Content-Type": KINDS[extname(file)], ...headersFor(headers, address) });
    response.end(readFileSync(file));
  });
  return new Promise((resolve, reject) => {
    server.once("error", reject);
    server.listen(port, "127.0.0.1", () => resolve(server));
  });
}
