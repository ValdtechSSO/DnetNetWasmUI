import { open } from "/browser/Dnet.NetWasm.Showcase.mjs";

try {
  const app = await open();
  app.start();
  document.documentElement.dataset.showcaseReady = "true";
} catch (error) {
  // NetWasm needs Chromium 137, Firefox 131 or Safari 18.4 (WebAssembly exnref and SIMD).
  document.getElementById("app").textContent = "This browser cannot run the showcase: " + error;
  document.documentElement.dataset.showcaseReady = "error";
  throw error;
}
