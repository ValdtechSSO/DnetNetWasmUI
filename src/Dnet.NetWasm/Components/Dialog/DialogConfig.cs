using System;

namespace Dnet.NetWasm.Components.Dialog.Infrastructure.Models
{
    /// <summary>The options of a dialog. Port of Dnet.Blazor's <c>DialogConfig</c> (same defaults).</summary>
    public sealed class DialogConfig
    {
        /// <summary>The title.</summary>
        public string? Title { get; set; }
        /// <summary>Translates the title with the app's own catalog; read inside a binding, so it follows language changes.</summary>
        public Func<string, string>? TextLocalizer { get; set; }
        internal string? LocalizedTitleKey { get; set; }
        /// <summary>Extra classes for the dialog container.</summary>
        public string? DialogClass { get; set; }
        /// <summary>The overlay id, once open.</summary>
        public int OverlayReferenceId { get; set; }
        /// <summary>Extra classes for the pane.</summary>
        public string? PanelClass { get; set; }
        /// <summary>Extra inline style for the pane.</summary>
        public string? PanelStyle { get; set; }
        /// <summary>The theme the dialog keeps (<c>data-dnet-theme</c> on its host).</summary>
        public string? ThemeScope { get; set; }
        /// <summary>Whether a backdrop is shown.</summary>
        public bool HasBackdrop { get; set; } = true;
        /// <summary>A transparent backdrop.</summary>
        public bool HasTransparentBackdrop { get; set; }
        /// <summary>Clicking the backdrop does not close.</summary>
        public bool DisableBackdropClick { get; set; }
        /// <summary>Escape closes the dialog.</summary>
        public bool CloseOnEscape { get; set; } = true;
        /// <summary>Tab stays inside the dialog.</summary>
        public bool TrapFocus { get; set; } = true;
        /// <summary>Focus returns to the trigger on close.</summary>
        public bool RestoreFocus { get; set; } = true;
        /// <summary>The element to focus first.</summary>
        public string? InitialFocusSelector { get; set; }
        /// <summary>Extra classes for the backdrop.</summary>
        public string? BackdropClass { get; set; }
        /// <summary>Pane width.</summary>
        public string Width { get; set; } = "100%";
        /// <summary>Pane height.</summary>
        public string Height { get; set; } = "100%";
        /// <summary>Pane minimum width.</summary>
        public string? MinWidth { get; set; }
        /// <summary>Pane minimum height.</summary>
        public string? MinHeight { get; set; }
        /// <summary>Pane maximum width.</summary>
        public string? MaxWidth { get; set; }
        /// <summary>Pane maximum height.</summary>
        public string? MaxHeight { get; set; }
    }

    /// <summary>Options passed to dialog content (Dnet.Blazor's <c>ContentOptions&lt;TItem&gt;</c>).</summary>
    public sealed class ContentOptions<TItem>
    {
        /// <summary>The overlay id.</summary>
        public int OverlayReferenceId { get; set; }
        /// <summary>The options.</summary>
        public TItem? Options { get; set; }
    }
}
