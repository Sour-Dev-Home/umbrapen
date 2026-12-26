// The pages of text: PRIVACY.md and SUPPORT.md from the repository's folder, and every Markdown file in site/texts/.
import { readFileSync, readdirSync } from "node:fs";
import { join } from "node:path";
import { convert, MAIL, type Converted, type Place } from "./convert.ts";
import { Refused } from "./refused.ts";

export interface Text extends Converted {
  /** The address without its slash, so `privacy` for /privacy. */
  id: string;
  title: string;
  description: string;
}

// They are read on GitHub too, where a description at the top would show. So theirs stand here.
const IN_REPOSITORY = [
  { file: "PRIVACY.md", id: "privacy", description: "What Umbrapen and this website store and send, and how to delete it." },
  { file: "SUPPORT.md", id: "support", description: "How to get help with Umbrapen, and what to write." },
];
const FOLDER = "site/texts";
/** Everything in site/ that isn't a file. Those with a dot, node_modules and upload are made by programs. */
const FOLDERS = ["lib", "public", "publish", "src", "tests", "texts", "node_modules", "upload", ".astro", ".built", ".tests", ".wrangler"];
const TAKEN = ["index", "404", "assets", ...IN_REPOSITORY.map(({ id }) => id)];

const read = (repository: string, file: string) => readFileSync(join(repository, file), "utf8").replaceAll("\r\n", "\n");

/** A text of the site's own begins with `---`, one line `description: ...` and `---`. */
function readOwn(repository: string, name: string) {
  const file = `${FOLDER}/${name}`;
  const id = name.replace(/\.md$/, "");
  if (!/^[a-z0-9]+(-[a-z0-9]+)*\.md$/.test(name) || TAKEN.includes(id)) {
    throw new Refused(`${file}: its name can't be an address. Use small letters, digits and “-”, and a name that isn't taken`);
  }
  const parts = /^---\ndescription: (\S.*)\n---\n([^]*)$/.exec(read(repository, file));
  if (!parts) throw new Refused(`${file}: must begin with “---”, one line “description: ...” and “---”`);
  return { file, id, description: parts[1]!, markdown: parts[2]! };
}

/** The texts' own file names. Windows would also read `site/Texts/`, Linux wouldn't, and neither reads `site/text/`. */
function ownNames(repository: string): string[] {
  const folders = readdirSync(join(repository, "site"), { withFileTypes: true }).filter((entry) => !entry.isFile());
  for (const { name } of folders) {
    if (!FOLDERS.includes(name)) throw new Refused(`site/${name}: a folder that isn't known. Texts belong in ${FOLDER}/, written like this`);
  }
  return folders.some(({ name }) => name === "texts") ? readdirSync(join(repository, FOLDER)).sort() : [];
}

export function readTexts(repository: string): Text[] {
  const own = ownNames(repository);
  const texts = [
    ...IN_REPOSITORY.map((text) => ({ ...text, markdown: read(repository, text.file) })),
    ...own.map((name) => readOwn(repository, name)),
  ];
  const place: Place = { repository, pages: Object.fromEntries(texts.map(({ file, id }) => [file, `/${id}`])) };
  return texts.map(({ file, id, description, markdown }) => {
    try {
      const converted = convert(markdown, place);
      if (converted.heading.includes("<")) throw new Refused("its “# ” heading must be plain words");
      return { id, title: `${converted.heading.replaceAll("&amp;", "&")}: Umbrapen`, description, ...converted };
    } catch (why) {
      if (why instanceof Refused) throw new Refused(`${file}: ${why.message}`);
      throw why;
    }
  });
}

/** The address to write to: the first one in SUPPORT.md. */
export function supportMail(repository: string): string {
  const found = MAIL.exec(read(repository, "SUPPORT.md"));
  if (!found) throw new Refused("SUPPORT.md names no address to write to");
  return found[0];
}
