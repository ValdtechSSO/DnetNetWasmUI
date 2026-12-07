using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Dialog.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Dialog.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Components.Toast.Infrastructure.Enums;
using Dnet.NetWasm.Components.Toast.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Toast.Infrastructure.Models;
using Dnet.NetWasm.Components.Tooltip.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Tooltip.Infrastructure.Models;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Examples;

public sealed class OverlaysExample : Component
{
    protected override Node Build()
    {
        var dialogs = Inject<IDialogService>();
        var toasts = Inject<IToastService>();
        var tooltips = Inject<ITooltipService>();
        var result = new Signal<string>("Nothing confirmed yet");

        // <snippet name="dialog">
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
        // </snippet>

        // <snippet name="toast">
        void Notify() => toasts.Show(new ToastConfig
        {
            Title = "Saved",
            Text = "Your changes are stored.",
            ToastType = ToastType.Success,
            ToastPostion = ToastPostion.BottomRight,
            Duration = 5000,
        });
        // </snippet>

        // <snippet name="tooltip">
        OverlayReference? tip = null;
        Element help = null!;
        help = Button(Id("example-help"), Type("button"), "?",
            On("mouseenter", () => tip = tooltips.Show(new TooltipConfig { Text = "Projects stay archived for 30 days.", ShowDelay = 300 }, help)),
            On("mouseleave", () =>
            {
                if (tip is not null) tooltips.Close(new OverlayResult { OverlayReferenceId = tip.GetOverlayReferenceId() });
                tip = null;
            }));
        // </snippet>

        return Section(
            new DnetButton { Attributes = [Id("example-dialog-open")], OnClick = Confirm, ChildContent = new Slot(() => Text("Archive…")) },
            new DnetButton { Variant = DnetButtonVariant.Outlined, Attributes = [Id("example-toast")], OnClick = Notify, ChildContent = new Slot(() => Text("Save")) },
            help,
            P(Id("example-dialog-result"), Text(() => result.Value)));
    }
}
