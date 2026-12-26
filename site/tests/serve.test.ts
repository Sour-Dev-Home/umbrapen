// The server that shows the finished folder on this PC: which files it hands out, and which it doesn't.
import assert from "node:assert/strict";
import { mkdirSync, rmSync, writeFileSync } from "node:fs";
import { request, type Server } from "node:http";
import type { AddressInfo } from "node:net";
import { join } from "node:path";
import { after, before, test } from "node:test";
import { serve } from "../lib/serve.ts";
import { emptyFolder } from "./copy.ts";

const outer = emptyFolder();
let server: Server;
before(async () => {
  const folder = join(outer, "upload");
  mkdirSync(folder);
  writeFileSync(join(folder, "index.html"), "start");
  writeFileSync(join(folder, "privacy.html"), "privacy");
  writeFileSync(join(folder, "404.html"), "not found");
  writeFileSync(join(folder, "_headers"), "/*\n  X-Test: yes\n\n/assets/*\n  X-Test: asset\n");
  writeFileSync(join(outer, "secret.html"), "secret");
  server = await serve(folder, 0);
});
after(() => {
  server?.closeAllConnections();
  server?.close();
  rmSync(outer, { recursive: true, force: true });
});

/** Sends the path as it is: fetch() would tidy "/../" away. */
const ask = (path: string) =>
  new Promise<string>((resolve, reject) => {
    const { port } = server.address() as AddressInfo;
    const signal = AbortSignal.timeout(5000);
    request({ host: "127.0.0.1", port, path, agent: false, signal }, (response) => {
      let body = "";
      response.setEncoding("utf8").on("data", (part: string) => (body += part));
      response.on("end", () => resolve(`${response.statusCode} ${body}`));
    })
      .on("error", reject)
      .end();
  });

test("it hands out the pages, with and without .html", async () => {
  for (const [path, answer] of [
    ["/", "200 start"],
    ["/privacy", "200 privacy"],
    ["/privacy.html?x=1", "200 privacy"],
    ["/missing", "404 not found"],
  ] as const)
    assert.equal(await ask(path), answer, path);
});

test("it hands out nothing that isn't a page of the folder", async () => {
  for (const path of ["/_headers", "/../secret.html", "/../secret", "/..\\secret.html", "/%2e%2e/secret.html", "//secret"])
    assert.equal(await ask(path), "404 not found", path);
});
