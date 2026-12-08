import { open } from "./browser/Dnet.NetWasm.Showcase.mjs";

// .NET's local time follows TZ (B-18). The deployment ships the zone data (NetWasmTimeZoneMode=Full in the project);
// the program is told the browser's zone, as Blazor WebAssembly does, so DateTime.Now is the user's local time.
function browserTimeZone() {
  try {
    return Intl.DateTimeFormat().resolvedOptions().timeZone || undefined;
  } catch {
    return undefined;
  }
}

async function openWithLocalTime() {
  const zone = browserTimeZone();
  if (zone === undefined) return open();
  try {
    return await open({ environment: { TZ: zone } });
  } catch (error) {
    // A zone the data does not know (a browser-specific alias): run in UTC rather than not at all.
    if (!String(error?.message ?? error).includes("time zone data")) throw error;
    console.warn(`Time zone '${zone}' is not in the deployment's data; dates use UTC.`);
    return open();
  }
}

try {
  const app = await openWithLocalTime();
  app.start();
  document.documentElement.dataset.showcaseReady = "true";
} catch (error) {
  // NetWasm needs Chromium 137, Firefox 131 or Safari 18.4 (WebAssembly exnref and SIMD).
  document.getElementById("app").textContent = "This browser cannot run the showcase: " + error;
  document.documentElement.dataset.showcaseReady = "error";
  throw error;
}
