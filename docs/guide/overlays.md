# Overlays

Dialogs, toasts, tooltips, connected panels and floating panels render into one `DnetOverlay` placed in the root component
(see [Getting started](getting-started.md#start-the-app)). `AddDnet()` registers their services: `IDialogService`,
`IToastService`, `ITooltipService`, `IConnectedPanelService` and `IFloatingPanelService`. The page must load
`_content/Dnet.NetWasm/assets/dnet.mjs`: its custom elements trap focus inside modal overlays, return it to the trigger and lock
the page's scroll.

## Dialogs

Dnet.Blazor opens a component type with a parameter dictionary; without reflection, `Open` takes a function that builds the content
for its `OverlayReference`. Close it with `reference.Detach(reason)` or `IDialogService.Close(result)`, and read the result in
`reference.Close`. Escape and the backdrop close with `CloseReason.Cancel` unless `DialogConfig` says otherwise.

<!-- snippet: dialog -->
```csharp
void Confirm()
{
    var reference = dialogs.Open(r => Div(Id("example-dialog-body"),
        P("Archive the project? You can restore it later."),
        new DnetButton
        {
            Variant = DnetButtonVariant.Outlined, Attributes = [Id("example-dialog-cancel")],
            OnClick = () => r.Detach(CloseReason.Cancel), ChildContent = new Slot(() => Text("Cancel")),
        },
        new DnetButton
        {
            Attributes = [Id("example-dialog-ok")],
            OnClick = () => dialogs.Close(new OverlayResult { OverlayReferenceId = r.GetOverlayReferenceId(), CloseReason = CloseReason.Ok, ComponentData = "archived" }),
            ChildContent = new Slot(() => Text("Archive")),
        }),
        new DialogConfig { Title = "Archive project", Width = "420px", Height = "auto" });

    reference.Close += closed => result.Value = closed.CloseReason == CloseReason.Ok ? "Project " + closed.ComponentData : "Cancelled";
}
```
<!-- /snippet -->

## Toasts

<!-- snippet: toast -->
```csharp
void Notify() => toasts.Show(new ToastConfig
{
    Title = "Saved",
    Text = "Your changes are stored.",
    ToastType = ToastType.Success,
    ToastPostion = ToastPostion.BottomRight,
    Duration = 5000,
});
```
<!-- /snippet -->

Toasts stack per position, close on their timer (`Duration`, or `null` to stay), and take up to two actions (`ToastConfig.Actions`).

## Tooltips

`ITooltipService.Show` opens a tooltip next to a trigger element, with text or any content (`Show(config, () => content, trigger)`),
after `ShowDelay`. Close it when the pointer or focus leaves.

<!-- snippet: tooltip -->
```csharp
OverlayReference? tip = null;
Element help = null!;
help = Button(Id("example-help"), Type("button"), "?",
    On("mouseenter", () => tip = tooltips.Show(new TooltipConfig { Text = "Projects stay archived for 30 days.", ShowDelay = 300 }, help)),
    On("mouseleave", () =>
    {
        if (tip is not null) tooltips.Close(new OverlayResult { OverlayReferenceId = tip.GetOverlayReferenceId() });
        tip = null;
    }));
```
<!-- /snippet -->

## Connected and floating panels

`IConnectedPanelService.Open(content, trigger, config)` places a panel below the trigger, or above it when there is no room;
`IFloatingPanelService.Show(content, config)` opens a panel above the page, placed by its `FloatingPanelConfig`. Both take content
functions like dialogs. Their options and events: [docs/api](../api/README.md) (namespaces
`…ConnectedPanel` and `…FloatingPanel`).
