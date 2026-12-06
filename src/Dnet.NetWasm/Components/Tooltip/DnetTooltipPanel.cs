using System.Globalization;
using System.Text;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Infrastructure;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Tooltip;

/// <summary>The tooltip bubble inside its overlay pane. Port of Dnet.Blazor's <c>DnetTooltipPanel</c>.</summary>
public sealed partial class DnetTooltipPanel
{
    private string tooltipId = null!;
    private string? style;

    /// <summary>The overlay that hosts the tooltip.</summary>
    public OverlayReference? Reference { get; set; }

    /// <summary>Custom content.</summary>
    public Slot? ContentChild { get; set; }

    /// <summary>The text.</summary>
    public string? Text { get; set; }

    /// <summary>Inline background.</summary>
    public string? TooltipColor { get; set; }

    /// <summary>Inline text colour.</summary>
    public string? TooltipForeground { get; set; }

    /// <summary>Extra classes.</summary>
    public string? TooltipClass { get; set; }

    /// <summary>Maximum width.</summary>
    public string? MaxWidth { get; set; }

    /// <summary>Maximum height.</summary>
    public string? MaxHeight { get; set; }

    partial void OnInit()
    {
        var id = (Reference ?? Use(DnetOverlay.CurrentReference))?.GetOverlayReferenceId() ?? 0;
        tooltipId = "dnet-tooltip-" + id.ToString(CultureInfo.InvariantCulture);
        var builder = new StringBuilder();
        DnetOverlay.Add(builder, "max-height", MaxHeight);
        DnetOverlay.Add(builder, "max-width", MaxWidth);
        DnetOverlay.Add(builder, "background", TooltipColor);
        DnetOverlay.Add(builder, "color", TooltipForeground);
        style = builder.Length > 0 ? builder.ToString() : null;
    }

    private string TooltipCssClass() => DnetClasses.Join("dnet-tooltip", string.IsNullOrEmpty(TooltipClass) ? null : TooltipClass);
}
