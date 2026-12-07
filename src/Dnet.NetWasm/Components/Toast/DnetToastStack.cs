using System.Collections.Generic;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Toast.Infrastructure.Enums;
using Dnet.NetWasm.Components.Toast.Infrastructure.Models;
using Dnet.NetWasm.Components.Toast.Infrastructure.Services;
using NetWasm.UI;
using NetWasm.UI.Reactive;

namespace Dnet.NetWasm.Components.Toast;

/// <summary>A stack of toasts in one overlay, split into a polite and an assertive live region. Port of <c>DnetToastStack</c>.</summary>
public sealed partial class DnetToastStack
{
    internal ToastService Service { get; set; } = null!;
    internal ToastStackState State { get; set; } = null!;
    internal OverlayReference? Reference { get; set; }

    /// <summary>The stack width in px.</summary>
    public int Width { get; set; } = 392;

    private Computed<IReadOnlyList<ToastEntry>> polite = null!;
    private Computed<IReadOnlyList<ToastEntry>> assertive = null!;

    partial void OnInit()
    {
        var state = State;
        polite = new Computed<IReadOnlyList<ToastEntry>>(() => Filter(state.Visible.Value, true));
        assertive = new Computed<IReadOnlyList<ToastEntry>>(() => Filter(state.Visible.Value, false));
    }

    private string? WidthStyle() =>
        Width > 0 ? "--dnet-toast-width:" + Width.ToString(System.Globalization.CultureInfo.InvariantCulture) + "px" : null;

    private Slot? ContentOf(ToastEntry entry) =>
        entry.Content is { } content && Reference is { } reference ? new Slot(() => content(reference)) : null;

    private static IReadOnlyList<ToastEntry> Filter(IReadOnlyList<ToastEntry> entries, bool polite)
    {
        var list = new List<ToastEntry>();
        foreach (var e in entries) if ((e.ToastType is ToastType.Information or ToastType.Success) == polite) list.Add(e);
        return list;
    }

    internal static string PositionName(ToastPostion position) => position switch
    {
        ToastPostion.TopRight => "top-end",
        ToastPostion.TopCenter => "top-center",
        ToastPostion.TopLeft => "top-start",
        ToastPostion.BottomCenter => "bottom-center",
        ToastPostion.BottomLeft => "bottom-start",
        ToastPostion.LeftCenter => "left-center",
        ToastPostion.RightCenter => "right-center",
        _ => "bottom-end",
    };
}
