import { open } from "/browser/Dnet.NetWasm.Minimal.mjs";

const app = await open();
app.start();
document.documentElement.dataset.ready = "true";
