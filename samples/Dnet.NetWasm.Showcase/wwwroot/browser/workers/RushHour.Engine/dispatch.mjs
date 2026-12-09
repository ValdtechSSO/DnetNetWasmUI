// Instantiate the C# module inside the dedicated worker. Queue the first request while WASM loads.
import { open } from "./RushHour.Engine.mjs";
const ready = open();
self.onmessage = async ({ data }) => {
    try {
        self.postMessage((await ready).advance(...data));
    } catch (error) {
        self.postMessage({ error: error.message });
    }
};
