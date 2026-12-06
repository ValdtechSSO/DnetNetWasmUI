using System;
using System.Collections.Generic;
using Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Infrastructure;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Models
{
    /// <summary>The options of a connected panel. Port of Dnet.Blazor's <c>ConnectedPanelConfig</c>.</summary>
    public sealed class ConnectedPanelConfig
    {
        /// <summary>Extra classes for the panel container.</summary>
        public string? ConnectedPanelClasses { get; set; }
        /// <summary>Extra inline style for the pane.</summary>
        public string? PanelStyle { get; set; }
        /// <summary>The theme the panel keeps.</summary>
        public string? ThemeScope { get; set; }
        /// <summary>The overlay id, once open.</summary>
        public int OverlayReferenceId { get; set; }
        /// <summary>Whether a backdrop is shown.</summary>
        public bool HasBackdrop { get; set; } = true;
        /// <summary>A transparent backdrop.</summary>
        public bool HasTransparentBackdrop { get; set; } = true;
        /// <summary>Clicking the backdrop does not close.</summary>
        public bool DisableBackdropClick { get; set; }
        /// <summary>Escape closes the panel.</summary>
        public bool CloseOnEscape { get; set; } = true;
        /// <summary>Without a backdrop, a pointer down outside closes the panel.</summary>
        public bool CloseOnOutsidePointer { get; set; } = true;
        /// <summary>Extra backdrop classes.</summary>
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
}

namespace Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Interfaces
{
    /// <summary>Opens a panel attached to a trigger. Port of Dnet.Blazor's <c>IConnectedPanelService</c>.</summary>
    public interface IConnectedPanelService
    {
        /// <summary>Opens the panel, or closes it when it is open (returns null then).</summary>
        OverlayReference? ToggleMenu(Func<OverlayReference, Content> content, Element menuTrigger, ConnectedPanelConfig? connectedPanelConfig = null);

        /// <summary>Opens the panel below (or above) the trigger. The content is built here instead of a component Type.</summary>
        OverlayReference Open(Func<OverlayReference, Content> content, Element menuTrigger, ConnectedPanelConfig? connectedPanelConfig = null);

        /// <summary>Closes a panel.</summary>
        void Close(OverlayResult overlayDataResult);

        /// <summary>Closes the last opened panel.</summary>
        void Close();
    }
}

namespace Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Services
{
    using Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Interfaces;

    /// <summary>The default <see cref="IConnectedPanelService"/>: Dnet.Blazor's four connected positions.</summary>
    public sealed class ConnectedPanelService : IConnectedPanelService
    {
        private readonly IOverlayService overlayService;
        private bool isOpen;
        private OverlayReference? menuReference;

        /// <summary>Creates the service over an overlay service.</summary>
        public ConnectedPanelService(IOverlayService overlayService) => this.overlayService = overlayService ?? throw new ArgumentNullException(nameof(overlayService));

        /// <inheritdoc />
        public OverlayReference? ToggleMenu(Func<OverlayReference, Content> content, Element menuTrigger, ConnectedPanelConfig? connectedPanelConfig = null)
        {
            if (!isOpen)
            {
                var reference = Open(content, menuTrigger, connectedPanelConfig);
                isOpen = true;
                return reference;
            }

            Close();
            return null;
        }

        /// <inheritdoc />
        public OverlayReference Open(Func<OverlayReference, Content> content, Element menuTrigger, ConnectedPanelConfig? connectedPanelConfig = null)
        {
            if (content is null) throw new ArgumentNullException(nameof(content));
            if (menuTrigger is null) throw new ArgumentNullException(nameof(menuTrigger));
            var config = connectedPanelConfig ?? new ConnectedPanelConfig();
            var positions = new List<ConnectedPosition>
            {
                new() { OriginX = HorizontalConnectionPos.Start, OriginY = VerticalConnectionPos.Bottom, OverlayX = HorizontalConnectionPos.Start, OverlayY = VerticalConnectionPos.Top },
                new() { OriginX = HorizontalConnectionPos.Start, OriginY = VerticalConnectionPos.Top, OverlayX = HorizontalConnectionPos.Start, OverlayY = VerticalConnectionPos.Bottom },
                new() { OriginX = HorizontalConnectionPos.End, OriginY = VerticalConnectionPos.Bottom, OverlayX = HorizontalConnectionPos.End, OverlayY = VerticalConnectionPos.Top },
                new() { OriginX = HorizontalConnectionPos.End, OriginY = VerticalConnectionPos.Top, OverlayX = HorizontalConnectionPos.End, OverlayY = VerticalConnectionPos.Bottom },
            };
            var overlayConfig = new OverlayConfig
            {
                HasBackdrop = config.HasBackdrop,
                HasTransparentBackdrop = config.HasTransparentBackdrop,
                DisableBackdropClick = config.DisableBackdropClick,
                CloseOnEscape = config.CloseOnEscape,
                CloseOnOutsidePointer = !config.HasBackdrop && config.CloseOnOutsidePointer,
                ScrollStrategy = OverlayScrollStrategy.Reposition,
                PositionStrategy = PositionStrategy.FlexibleConnectedTo,
                Width = config.Width,
                Height = config.Height,
                PanelStyle = config.PanelStyle,
                ThemeScope = config.ThemeScope,
                FlexibleConnectedPositionStrategyBuilder = new FlexibleConnectedPositionStrategyBuilder()
                    .WithLockedPosition().WithViewportMargin(8).SetOrigin(menuTrigger).WithFlexibleDimensions(false).WithPositions(positions),
                ComponentType = ComponentType.ConnectedPanel,
            };
            menuReference = overlayService.Attach(r => new DnetConnectedFloatingPanel
            {
                ConnectedPanelClasses = config.ConnectedPanelClasses,
                ChildContent = new Slot(() => content(r)),
            }, overlayConfig);
            config.OverlayReferenceId = menuReference.GetOverlayReferenceId();
            menuReference.Close += _ => isOpen = false;
            return menuReference;
        }

        /// <inheritdoc />
        public void Close()
        {
            isOpen = false;
            if (menuReference is null) return;
            overlayService.Detach(new OverlayResult { OverlayReferenceId = menuReference.GetOverlayReferenceId(), CloseReason = CloseReason.Cancel });
        }

        /// <inheritdoc />
        public void Close(OverlayResult overlayDataResult)
        {
            isOpen = false;
            overlayService.Detach(overlayDataResult);
        }
    }
}

namespace Dnet.NetWasm.Components.ConnectedPanel
{
    /// <summary>The connected panel container. Port of Dnet.Blazor's <c>DnetConnectedFloatingPanel</c>.</summary>
    public sealed class DnetConnectedFloatingPanel : Component
    {
        /// <summary>Extra classes.</summary>
        public string? ConnectedPanelClasses { get; set; }

        /// <summary>The content.</summary>
        public Slot? ChildContent { get; set; }

        /// <inheritdoc />
        protected override Node Build() =>
            Div(Class(DnetClasses.Join("dnet-connected-panel-container", string.IsNullOrEmpty(ConnectedPanelClasses) ? null : ConnectedPanelClasses)),
                ChildContent is null ? Spread() : ChildContent);
    }
}
