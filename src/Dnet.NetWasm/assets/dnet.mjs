// Dnet's renderer-independent browser behaviour, the counterpart of Dnet.Blazor's dnet-blazor.js entry:
// light-DOM custom elements. The spoiler and pill-tabs files are Dnet.Blazor's, unchanged; the overlay
// behaviours port the focus trap and scroll block of Dnet.Blazor's dnet-overlay.js (ADR-0008); the admin
// layout's storage element ports the localStorage part of Dnet.Blazor's dnet-admin-dashboard-interop.js (ADR-0012); the
// grid's behaviour element ports blg-interop.js (ADR-0013); the virtualization element ports ASP.NET Core's Virtualize.ts (ADR-0016).
import "../Components/Spoiler/dnet-spoiler.js";
import "../Components/PillTabs/dnet-pill-tabs.js";
import "../Components/Overlay/dnet-overlay-behaviors.js";
import "../Components/AdminLayout/dnet-admin-layout.js";
import "../Components/Grid/dnet-blgrid.js";
import "../Components/Virtualize/dnet-virtualize.js";

// NetWasm.UI 0.21 listener flags are unconditional. Cancel only the defaults requested
// by the focused control, before its C# handler can change the set of handled keys.
document.addEventListener("keydown", event => {
    const keys = event.target.getAttribute?.("data-dnet-prevent-keys");
    if (keys && !event.isComposing && keys.split("|").includes(event.key)) event.preventDefault();
}, true);
