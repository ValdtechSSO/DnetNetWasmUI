using Dnet.NetWasm.Infrastructure;
using NetWasm.UI;

namespace Dnet.NetWasm.Components.ConnectedPanel;

/// <summary>The connected panel container. Port of Dnet.Blazor's <c>DnetConnectedFloatingPanel</c>.</summary>
public sealed partial class DnetConnectedFloatingPanel
{
    /// <summary>Extra classes.</summary>
    public string? ConnectedPanelClasses { get; set; }

    /// <summary>The content.</summary>
    public Slot? ChildContent { get; set; }

    private string ContainerClass() =>
        DnetClasses.Join("dnet-connected-panel-container", string.IsNullOrEmpty(ConnectedPanelClasses) ? null : ConnectedPanelClasses);
}
