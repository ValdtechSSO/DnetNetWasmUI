using System;
using System.Collections.Generic;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Infrastructure;
using NetWasm.UI;
using NetWasm.UI.Reactive;

namespace Dnet.NetWasm.Components.FloatingPanel;

/// <summary>The floating panel container. Port of Dnet.Blazor's <c>DnetFloatingPanel</c>.</summary>
public sealed partial class DnetFloatingPanel
{
    private Computed<IReadOnlyList<Func<OverlayReference, Content>>> items = null!;

    /// <summary>Extra classes.</summary>
    public string FloatingPanelClass { get; set; } = string.Empty;

    internal IReadOnlySignal<Func<OverlayReference, Content>>? Content { get; set; }

    internal OverlayReference? Reference { get; set; }

    partial void OnInit()
    {
        var content = Content;
        // A new content factory (UpdateContent) rebuilds the content, as DynamicComponent does for a new Type.
        items = new Computed<IReadOnlyList<Func<OverlayReference, Content>>>(() =>
            content is null ? Array.Empty<Func<OverlayReference, Content>>() : new[] { content.Value });
    }

    private string ContainerClass() =>
        DnetClasses.Join("dnet-floating-panel-container", string.IsNullOrEmpty(FloatingPanelClass) ? null : FloatingPanelClass);
}
