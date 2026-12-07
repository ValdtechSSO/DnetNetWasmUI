// <snippet name="app-mjs">
import { open } from "/browser/Dnet.NetWasm.Examples.mjs";

const app = await open();
app.start();
// </snippet>
document.documentElement.dataset.examplesReady = "true";
