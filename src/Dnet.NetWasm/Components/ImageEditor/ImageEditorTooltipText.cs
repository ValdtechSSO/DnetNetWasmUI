using Dnet.NetWasm.Localization;

namespace Dnet.NetWasm.Components.ImageEditor;

/// <summary>The localized text of an image editor tooltip; it follows language changes. Port of Dnet.Blazor's <c>ImageEditorTooltipText</c>.</summary>
public sealed partial class ImageEditorTooltipText
{
    private DnetLocalizer localizer = DnetLocalizer.SpanishFallback;

    /// <summary>The catalog key of the text, such as <c>ImageEditor.RotateLeft</c>.</summary>
    public string ResourceKey { get; set; } = string.Empty;

    partial void OnInit() => localizer = DnetLocalization.Resolve();
}
