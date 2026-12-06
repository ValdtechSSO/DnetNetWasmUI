using System;
using System.Collections.Generic;
using System.Globalization;
using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Enums;
using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Infrastructure;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Enums
{
    /// <summary>Where a floating panel appears (the spelling is Dnet.Blazor's).</summary>
    public enum FloatingPanelPostion
    {
        /// <summary>Top right.</summary>
        TopRight = 1,
        /// <summary>Top centre.</summary>
        TopCenter = 2,
        /// <summary>Top left.</summary>
        TopLeft = 3,
        /// <summary>Bottom right (default).</summary>
        BottomRight = 4,
        /// <summary>Bottom centre.</summary>
        BottomCenter = 5,
        /// <summary>Bottom left.</summary>
        BottomLeft = 6,
        /// <summary>Left, vertically centred.</summary>
        LeftCenter = 7,
        /// <summary>Right, vertically centred.</summary>
        RightCenter = 8,
    }
}

namespace Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Models
{
    /// <summary>The options of a floating panel. Port of Dnet.Blazor's <c>FloatingPanelConfig</c>.</summary>
    public sealed class FloatingPanelConfig
    {
        /// <summary>Extra classes for the panel container.</summary>
        public string? FloatingPanelClass { get; set; }
        /// <summary>Extra classes for the pane.</summary>
        public string? PanelClass { get; set; }
        /// <summary>Extra inline style for the pane.</summary>
        public string? PanelStyle { get; set; }
        /// <summary>The theme the panel keeps.</summary>
        public string? ThemeScope { get; set; }
        /// <summary>Whether a backdrop is shown.</summary>
        public bool HasBackdrop { get; set; } = true;
        /// <summary>A transparent backdrop.</summary>
        public bool HasTransparentBackdrop { get; set; }
        /// <summary>Clicking the backdrop does not close.</summary>
        public bool DisableBackdropClick { get; set; }
        /// <summary>Escape closes the panel.</summary>
        public bool CloseOnEscape { get; set; } = true;
        /// <summary>Without a backdrop, a pointer down outside closes the panel.</summary>
        public bool CloseOnOutsidePointer { get; set; } = true;
        /// <summary>The pane role.</summary>
        public string? Role { get; set; }
        /// <summary>The pane aria-label.</summary>
        public string? AriaLabel { get; set; }
        /// <summary>The pane aria-labelledby.</summary>
        public string? AriaLabelledBy { get; set; }
        /// <summary>The pane aria-describedby.</summary>
        public string? AriaDescribedBy { get; set; }
        /// <summary>The pane aria-live.</summary>
        public string? AriaLive { get; set; }
        /// <summary>The pane aria-atomic.</summary>
        public bool AriaAtomic { get; set; }
        /// <summary>Keeps Tab inside the panel.</summary>
        public bool TrapFocus { get; set; }
        /// <summary>Returns focus on close.</summary>
        public bool RestoreFocus { get; set; } = true;
        /// <summary>The element to focus first.</summary>
        public string? InitialFocusSelector { get; set; }
        /// <summary>Extra backdrop classes.</summary>
        public string? BackdropClass { get; set; }
        /// <summary>Width in px (full viewport width when null).</summary>
        public int? Width { get; set; }
        /// <summary>Height in px (full viewport height when null).</summary>
        public int? Height { get; set; }
        /// <summary>Extra distance from the vertical edge for some positions.</summary>
        public int Margin { get; set; }
        /// <summary>The position.</summary>
        public FloatingPanelPostion Postion { get; set; } = FloatingPanelPostion.BottomRight;
        /// <summary>Left offset in px.</summary>
        public int? OffsetLeft { get; set; } = 0;
        /// <summary>Right offset in px.</summary>
        public int? OffsetRight { get; set; } = 0;
        /// <summary>Top offset in px.</summary>
        public int? OffsetTop { get; set; } = 0;
        /// <summary>Bottom offset in px.</summary>
        public int? OffsetBottom { get; set; } = 0;
    }
}

namespace Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Interfaces
{
    /// <summary>Shows a panel placed against a viewport edge. Port of Dnet.Blazor's <c>IFloatingPanelService</c>.</summary>
    public interface IFloatingPanelService
    {
        /// <summary>Shows the panel; the content is built here instead of a component Type. <see cref="OverlayReference.UpdateContent"/> replaces it.</summary>
        OverlayReference Show(Func<OverlayReference, Content> content, FloatingPanelConfig floatingPanelConfig);

        /// <summary>Closes a panel.</summary>
        void Close(OverlayResult overlayDataResult);
    }
}

namespace Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Services
{
    using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Interfaces;

    /// <summary>The default <see cref="IFloatingPanelService"/> (global placement, document scroll blocked).</summary>
    public sealed class FloatingPanelService : IFloatingPanelService
    {
        private readonly IOverlayService overlayService;

        /// <summary>Creates the service over an overlay service.</summary>
        public FloatingPanelService(IOverlayService overlayService) => this.overlayService = overlayService ?? throw new ArgumentNullException(nameof(overlayService));

        /// <inheritdoc />
        public OverlayReference Show(Func<OverlayReference, Content> content, FloatingPanelConfig floatingPanelConfig)
        {
            if (content is null) throw new ArgumentNullException(nameof(content));
            var c = floatingPanelConfig ?? throw new ArgumentNullException(nameof(floatingPanelConfig));
            string Px(int? value) => (value > 0 ? value!.Value : 0).ToString(CultureInfo.InvariantCulture) + "px";
            string PxPlus(int? value, int margin) => ((value > 0 ? value!.Value : 0) + margin).ToString(CultureInfo.InvariantCulture) + "px";
            var g = new GlobalPositionStrategyBuilder();
            switch (c.Postion)
            {
                case FloatingPanelPostion.BottomCenter: g.Bottom(PxPlus(c.OffsetBottom, c.Margin)); g.CenterHorizontally(""); break;
                case FloatingPanelPostion.BottomRight: g.Bottom(PxPlus(c.OffsetBottom, c.Margin)); g.Right(Px(c.OffsetRight)); break;
                case FloatingPanelPostion.BottomLeft: g.Bottom(Px(c.OffsetBottom)); g.Left(Px(c.OffsetLeft)); break;
                case FloatingPanelPostion.TopCenter: g.Top(Px(c.OffsetTop)); g.CenterHorizontally(""); break;
                case FloatingPanelPostion.TopRight: g.Top(PxPlus(c.OffsetTop, c.Margin)); g.Right(Px(c.OffsetRight)); break;
                case FloatingPanelPostion.TopLeft: g.Top(PxPlus(c.OffsetTop, c.Margin)); g.Left(Px(c.OffsetLeft)); break;
                case FloatingPanelPostion.LeftCenter: g.Left(Px(c.OffsetLeft)); g.CenterVertically(""); break;
                case FloatingPanelPostion.RightCenter: g.Right(Px(c.OffsetRight)); g.CenterVertically(""); break;
            }

            var overlayConfig = new OverlayConfig
            {
                HasBackdrop = c.HasBackdrop,
                HasTransparentBackdrop = c.HasTransparentBackdrop,
                DisableBackdropClick = c.DisableBackdropClick,
                CloseOnEscape = c.CloseOnEscape,
                CloseOnOutsidePointer = !c.HasBackdrop && c.CloseOnOutsidePointer,
                ScrollStrategy = OverlayScrollStrategy.Block,
                Role = c.Role,
                AriaLabel = c.AriaLabel,
                AriaLabelledBy = c.AriaLabelledBy,
                AriaDescribedBy = c.AriaDescribedBy,
                AriaLive = c.AriaLive,
                AriaAtomic = c.AriaAtomic,
                TrapFocus = c.TrapFocus,
                RestoreFocus = c.RestoreFocus,
                InitialFocusSelector = c.InitialFocusSelector,
                BackdropClass = c.BackdropClass,
                Width = c.Width is null ? "100vw" : c.Width.Value.ToString(CultureInfo.InvariantCulture) + "px",
                Height = c.Height is null ? "100vh" : c.Height.Value.ToString(CultureInfo.InvariantCulture) + "px",
                PanelClass = c.PanelClass,
                PanelStyle = c.PanelStyle,
                ThemeScope = c.ThemeScope,
                GlobalPositionStrategy = g,
                ComponentType = ComponentType.FloatingPanel,
            };
            var current = new Signal<Func<OverlayReference, Content>>(content);
            var reference = overlayService.Attach(r => new DnetFloatingPanel { FloatingPanelClass = c.FloatingPanelClass ?? string.Empty, Content = current, Reference = r }, overlayConfig);
            reference.SetContentUpdater(next => current.Value = next);
            return reference;
        }

        /// <inheritdoc />
        public void Close(OverlayResult overlayDataResult) => overlayService.Detach(overlayDataResult);
    }
}

namespace Dnet.NetWasm.Components.FloatingPanel
{
    /// <summary>The floating panel container. Port of Dnet.Blazor's <c>DnetFloatingPanel</c>.</summary>
    public sealed class DnetFloatingPanel : Component
    {
        /// <summary>Extra classes.</summary>
        public string FloatingPanelClass { get; set; } = string.Empty;

        internal IReadOnlySignal<Func<OverlayReference, Content>>? Content { get; set; }

        internal OverlayReference? Reference { get; set; }

        /// <inheritdoc />
        protected override Node Build()
        {
            var content = Content;
            var reference = Reference;
            // A new content factory (UpdateContent) rebuilds the content, as DynamicComponent does for a new Type.
            var items = new Computed<IReadOnlyList<Func<OverlayReference, Content>>>(() =>
                content is null ? Array.Empty<Func<OverlayReference, Content>>() : new[] { content.Value });
            return Div(Class(DnetClasses.Join("dnet-floating-panel-container", string.IsNullOrEmpty(FloatingPanelClass) ? null : FloatingPanelClass)),
                Each(items, f => f, f => Div(Style("display: contents"), Attr("data-dnet-host", "floating-panel-content"), f(reference!))));
        }
    }
}
