// Whether Umbrapen is out, read from settings.ts and checked.
import { Refused } from "./refused.ts";

export interface Release {
  released: boolean;
  /** The app comes as a test version, so Apple sends us crash logs and usage data. */
  testflight: boolean;
  microsoftStore: string;
  appStore: string;
}

const STORES = {
  microsoftStore: /^https:\/\/apps\.microsoft\.com\/detail\/[\w./?=&-]+$/,
  appStore: /^https:\/\/(apps\.apple\.com|testflight\.apple\.com\/join)\/[\w./?=&-]+$/,
};

export function readRelease(settings: Record<string, unknown>): Release {
  const { released, microsoftStore, appStore, ...others } = settings;
  if (typeof released !== "boolean" || typeof microsoftStore !== "string" || typeof appStore !== "string" || Object.keys(others).length) {
    throw new Refused("settings.ts must hold released (true or false), microsoftStore and appStore, and nothing else");
  }
  const links = { microsoftStore, appStore };
  for (const name of ["microsoftStore", "appStore"] as const) {
    if (released && !STORES[name].test(links[name])) {
      throw new Refused(`released is true, but ${name} in settings.ts isn't a link into that store`);
    }
  }
  return { released, testflight: released && appStore.includes("//testflight."), ...links };
}
