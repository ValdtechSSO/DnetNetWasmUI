using System;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Infrastructure;
using Dnet.NetWasm.Localization;
using NetWasm.UI;

namespace Dnet.NetWasm.Components.Dialog;

/// <summary>The Dnet dialog frame: title, close icon and content. Port of Dnet.Blazor's <c>DnetDialog</c>.</summary>
public sealed partial class DnetDialog
{
    private DnetLocalizer localizer = null!;

    /// <summary>The overlay that hosts the dialog.</summary>
    public OverlayReference? Reference { get; set; }

    /// <summary>The title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Extra classes for the container.</summary>
    public string DialogClass { get; set; } = string.Empty;

    /// <summary>Translates the title with the app's own catalog.</summary>
    public Func<string, string>? TextLocalizer { get; set; }

    internal string? LocalizedTitleKey { get; set; }

    /// <summary>The dialog content.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>Closes the dialog (the close icon does this).</summary>
    public void CloseDialog() => Reference?.Detach(CloseReason.Cancel);

    partial void OnInit() => localizer = DnetLocalization.Resolve();

    private string ContainerClass() => DnetClasses.Join("dnet-dialog-container", string.IsNullOrEmpty(DialogClass) ? null : DialogClass);

    private string TitleText() => LocalizedTitleKey is null ? TextLocalizer?.Invoke(Title) ?? Title : localizer[LocalizedTitleKey];
}
