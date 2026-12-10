import { open } from "./browser/Dnet.NetWasm.TraceViewer.mjs";

try {
  const app = await open();
  app.start();
  document.documentElement.dataset.tvReady = "true";
} catch (error) {
  // NetWasm needs Chromium 137, Firefox 131 or Safari 18.4 (WebAssembly exnref and SIMD).
  document.getElementById("app").textContent = "This browser cannot run the trace viewer: " + error;
  document.documentElement.dataset.tvReady = "error";
  throw error;
}
