using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Components.Tooltip.Infrastructure.Models;
using Dnet.NetWasm.Infrastructure;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Tooltip.Infrastructure.Models
{
    /// <summary>The options of a tooltip. Port of Dnet.Blazor's <c>TooltipConfig</c>.</summary>
    public sealed class TooltipConfig
    {
        /// <summary>The text.</summary>
        public string? Text { get; set; }
        /// <summary>Extra classes for the tooltip.</summary>
        public string? TooltipClass { get; set; }
        /// <summary>Inline background.</summary>
        public string? TooltipColor { get; set; }
        /// <summary>Inline text colour.</summary>
        public string? TooltipForeground { get; set; }
        /// <summary>Extra inline style for the pane.</summary>
        public string? PanelStyle { get; set; }
        /// <summary>The theme the tooltip keeps.</summary>
        public string? ThemeScope { get; set; }
        /// <summary>Pane width.</summary>
        public string? Width { get; set; }
        /// <summary>Pane height.</summary>
        public string? Height { get; set; }
        /// <summary>Pane minimum width.</summary>
        public string? MinWidth { get; set; }
        /// <summary>Pane minimum height.</summary>
        public string? MinHeight { get; set; }
        /// <summary>Maximum width.</summary>
        public string? MaxWidth { get; set; }
        /// <summary>Maximum height.</summary>
        public string? MaxHeight { get; set; }
        /// <summary>Milliseconds before showing.</summary>
        public int ShowDelay { get; set; }
        /// <summary>Milliseconds before hiding.</summary>
        public int HideDelay { get; set; }
    }
}

namespace Dnet.NetWasm.Components.Tooltip.Infrastructure.Interfaces
{
    /// <summary>Shows tooltips next to trigger elements. Port of Dnet.Blazor's <c>ITooltipService</c>.</summary>
    public interface ITooltipService
    {
        /// <summary>Shows a text tooltip for <paramref name="trigger"/> (the same trigger reuses its open tooltip).</summary>
        OverlayReference Show(TooltipConfig tooltipConfig, Element trigger);

        /// <summary>
        /// Shows a tooltip with custom content. Dnet.Blazor's <c>Show&lt;TComponent&gt;(config, parameters, trigger)</c>
        /// activates a component type; here the content is built by the caller.
        /// </summary>
        OverlayReference Show(TooltipConfig tooltipConfig, Func<Content> content, Element trigger);

        /// <summary>Hides a tooltip (after its HideDelay), or cancels one still waiting for its ShowDelay.</summary>
        void Close(OverlayResult overlayDataResult);

        /// <summary>Hides every tooltip now.</summary>
        void CloseAll();
    }
}

namespace Dnet.NetWasm.Components.Tooltip.Infrastructure.Services
{
    using Dnet.NetWasm.Components.Tooltip.Infrastructure.Interfaces;

    /// <summary>
    /// The default <see cref="ITooltipService"/>: a connected overlay with Dnet.Blazor's eight positions,
    /// no backdrop, closed by an outside pointer and repositioned on scroll. Tooltips never take focus.
    /// </summary>
    public sealed class TooltipService : ITooltipService
    {
        private readonly IOverlayService overlayService;
        private readonly Dictionary<int, OverlayReference> active = new();
        private readonly Dictionary<int, CancellationTokenSource> showTimers = new();
        private readonly Dictionary<int, CancellationTokenSource> hideTimers = new();
        private readonly Dictionary<int, TooltipConfig> configs = new();
        private readonly Dictionary<int, int> placeholderToReal = new();
        private readonly Dictionary<Element, int> byTrigger = new();
        private readonly Dictionary<int, Element> triggerById = new();
        private readonly ConditionalWeakTable<Element, Signal<string?>> describedBy = new();
        private int nextId;

        /// <summary>Creates the service over an overlay service.</summary>
        public TooltipService(IOverlayService overlayService) => this.overlayService = overlayService ?? throw new ArgumentNullException(nameof(overlayService));

        /// <inheritdoc />
        public OverlayReference Show(TooltipConfig tooltipConfig, Element trigger) => ShowInternal(null, tooltipConfig, trigger);

        /// <inheritdoc />
        public OverlayReference Show(TooltipConfig tooltipConfig, Func<Content> content, Element trigger) => ShowInternal(content, tooltipConfig, trigger);

        private OverlayReference ShowInternal(Func<Content>? content, TooltipConfig config, Element trigger)
        {
            if (config is null) throw new ArgumentNullException(nameof(config));
            if (trigger is null) throw new ArgumentNullException(nameof(trigger));

            if (byTrigger.TryGetValue(trigger, out var existing))
            {
                var activeId = placeholderToReal.TryGetValue(existing, out var real) ? real : existing;
                if (active.TryGetValue(activeId, out var open))
                {
                    CancelTimer(hideTimers, activeId);
                    return open;
                }

                RemoveTrigger(existing);
            }

            if (config.ShowDelay > 0)
            {
                var placeholderId = -(++nextId);
                var placeholder = new OverlayReference(placeholderId);
                configs[placeholderId] = config;
                AssociateTrigger(trigger, placeholderId);
                active[placeholderId] = placeholder;
                Schedule(showTimers, placeholderId, config.ShowDelay, () =>
                {
                    if (!active.ContainsKey(placeholderId)) return;
                    var reference = Open(content, config, trigger);
                    var realId = reference.GetOverlayReferenceId();
                    placeholderToReal[placeholderId] = realId;
                    active[realId] = reference;
                    RemoveTrigger(placeholderId);
                    AssociateTrigger(trigger, realId);
                    configs[realId] = config;
                    configs.Remove(placeholderId);
                    active.Remove(placeholderId);
                });
                return placeholder;
            }

            var result = Open(content, config, trigger);
            var id = result.GetOverlayReferenceId();
            active[id] = result;
            AssociateTrigger(trigger, id);
            configs[id] = config;
            return result;
        }

        /// <inheritdoc />
        public void Close(OverlayResult overlayDataResult)
        {
            if (overlayDataResult is null) return;
            var requested = overlayDataResult.OverlayReferenceId;
            if (showTimers.ContainsKey(requested))
            {
                CancelTimer(showTimers, requested);
                active.Remove(requested);
                configs.Remove(requested);
                placeholderToReal.Remove(requested);
                RemoveTrigger(requested);
                return;
            }

            var id = placeholderToReal.TryGetValue(requested, out var real) ? real : requested;
            if (!active.ContainsKey(id)) return;
            var hideDelay = configs.TryGetValue(id, out var config) ? config.HideDelay : 0;
            if (hideDelay > 0)
            {
                if (hideTimers.ContainsKey(id)) return;
                Schedule(hideTimers, id, hideDelay, () => CloseImmediate(id));
            }
            else
            {
                CloseImmediate(id);
            }
        }

        /// <inheritdoc />
        public void CloseAll()
        {
            foreach (var reference in new List<OverlayReference>(active.Values)) CloseImmediate(reference.GetOverlayReferenceId());
        }

        private void CloseImmediate(int id)
        {
            CancelTimer(showTimers, id);
            CancelTimer(hideTimers, id);
            if (!active.ContainsKey(id)) return;
            active.Remove(id);
            configs.Remove(id);
            RemoveTrigger(id);
            foreach (var pair in new List<KeyValuePair<int, int>>(placeholderToReal))
                if (pair.Value == id) placeholderToReal.Remove(pair.Key);
            overlayService.Detach(new OverlayResult { OverlayReferenceId = id, CloseReason = CloseReason.Cancel });
        }

        private OverlayReference Open(Func<Content>? content, TooltipConfig config, Element trigger)
        {
            var overlayConfig = new OverlayConfig
            {
                HasBackdrop = false,
                HasTransparentBackdrop = true,
                CloseOnOutsidePointer = true,
                ScrollStrategy = OverlayScrollStrategy.Reposition,
                Role = "tooltip",
                PositionStrategy = PositionStrategy.FlexibleConnectedTo,
                FlexibleConnectedPositionStrategyBuilder = new FlexibleConnectedPositionStrategyBuilder()
                    .WithViewportMargin(8)
                    .WithFlexibleDimensions(false)
                    .SetOrigin(trigger)
                    .WithPositions(Positions()),
                PanelClass = "dnet-tooltip-panel",
                PanelStyle = config.PanelStyle,
                ThemeScope = config.ThemeScope,
                Width = config.Width,
                Height = config.Height,
                MinHeight = config.MinHeight,
                MinWidth = config.MinWidth,
                MaxHeight = config.MaxHeight,
                MaxWidth = config.MaxWidth,
                ComponentType = ComponentType.ToolTip,
            };
            var reference = overlayService.Attach(r => new DnetTooltipPanel
            {
                Reference = r,
                Text = config.Text,
                TooltipClass = config.TooltipClass,
                TooltipColor = config.TooltipColor,
                TooltipForeground = config.TooltipForeground,
                MaxWidth = config.MaxWidth,
                MaxHeight = config.MaxHeight,
                ContentChild = content is null ? null : new Slot(content),
            }, overlayConfig);
            Describe(trigger, "dnet-tooltip-" + reference.GetOverlayReferenceId().ToString(System.Globalization.CultureInfo.InvariantCulture));
            reference.Detached += _ =>
            {
                Describe(trigger, null);
                // Closed by the container (outside pointer): forget it, so the trigger can show a new one.
                var closedId = reference.GetOverlayReferenceId();
                if (active.Remove(closedId))
                {
                    configs.Remove(closedId);
                    CancelTimer(hideTimers, closedId);
                    RemoveTrigger(closedId);
                }
            };
            return reference;
        }

        // Dnet.Blazor adds the tooltip id to the trigger's aria-describedby with JS; here the trigger gets a
        // reactive attribute the first time it is used, owned by the component that handles its events.
        private void Describe(Element trigger, string? tooltipId)
        {
            if (!describedBy.TryGetValue(trigger, out var signal))
            {
                signal = new Signal<string?>(null);
                describedBy.Add(trigger, signal);
                var bound = signal;
                trigger.Add(Attr("aria-describedby", () => bound.Value));
            }

            signal.Value = tooltipId;
        }

        private void AssociateTrigger(Element trigger, int id)
        {
            byTrigger[trigger] = id;
            triggerById[id] = trigger;
        }

        private void RemoveTrigger(int id)
        {
            if (!triggerById.TryGetValue(id, out var trigger)) return;
            triggerById.Remove(id);
            if (byTrigger.TryGetValue(trigger, out var associated) && associated == id) byTrigger.Remove(trigger);
        }

        private static void CancelTimer(Dictionary<int, CancellationTokenSource> timers, int id)
        {
            if (!timers.TryGetValue(id, out var cts)) return;
            cts.Cancel();
            cts.Dispose();
            timers.Remove(id);
        }

        private static async void Schedule(Dictionary<int, CancellationTokenSource> timers, int id, int delay, Action action)
        {
            var cts = new CancellationTokenSource();
            timers[id] = cts;
            try
            {
                await Task.Delay(delay, cts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (timers.TryGetValue(id, out var current) && ReferenceEquals(current, cts)) timers.Remove(id);
            Scheduler.Batch(action);
        }

        private static List<ConnectedPosition> Positions() =>
        [
            new() { OriginX = HorizontalConnectionPos.Start, OriginY = VerticalConnectionPos.Center, OverlayX = HorizontalConnectionPos.End, OverlayY = VerticalConnectionPos.Center, OffsetX = -8, PanelClass = ["dnet-tooltip-left"] },
            new() { OriginX = HorizontalConnectionPos.End, OriginY = VerticalConnectionPos.Center, OverlayX = HorizontalConnectionPos.Start, OverlayY = VerticalConnectionPos.Center, OffsetX = 8, PanelClass = ["dnet-tooltip-right"] },
            new() { OriginX = HorizontalConnectionPos.Center, OriginY = VerticalConnectionPos.Top, OverlayX = HorizontalConnectionPos.Center, OverlayY = VerticalConnectionPos.Bottom, OffsetY = -8, PanelClass = ["dnet-tooltip-above"] },
            new() { OriginX = HorizontalConnectionPos.Center, OriginY = VerticalConnectionPos.Bottom, OverlayX = HorizontalConnectionPos.Center, OverlayY = VerticalConnectionPos.Top, OffsetY = 8, PanelClass = ["dnet-tooltip-below"] },
            new() { OriginX = HorizontalConnectionPos.Start, OriginY = VerticalConnectionPos.Bottom, OverlayX = HorizontalConnectionPos.Start, OverlayY = VerticalConnectionPos.Top, OffsetX = -8, OffsetY = 8, PanelClass = ["dnet-tooltip-below", "dnet-tooltip-start"] },
            new() { OriginX = HorizontalConnectionPos.Start, OriginY = VerticalConnectionPos.Top, OverlayX = HorizontalConnectionPos.Start, OverlayY = VerticalConnectionPos.Bottom, OffsetX = -8, OffsetY = -8, PanelClass = ["dnet-tooltip-above", "dnet-tooltip-start"] },
            new() { OriginX = HorizontalConnectionPos.End, OriginY = VerticalConnectionPos.Bottom, OverlayX = HorizontalConnectionPos.Start, OverlayY = VerticalConnectionPos.Top, OffsetX = 8, OffsetY = 8, PanelClass = ["dnet-tooltip-below", "dnet-tooltip-end"] },
            new() { OriginX = HorizontalConnectionPos.End, OriginY = VerticalConnectionPos.Top, OverlayX = HorizontalConnectionPos.Start, OverlayY = VerticalConnectionPos.Bottom, OffsetX = 8, OffsetY = -8, PanelClass = ["dnet-tooltip-above", "dnet-tooltip-end"] },
        ];
    }
}

namespace Dnet.NetWasm.Components.Tooltip
{
    /// <summary>The tooltip bubble inside its overlay pane. Port of Dnet.Blazor's <c>DnetTooltipPanel</c>.</summary>
    public sealed class DnetTooltipPanel : Component
    {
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

        /// <inheritdoc />
        protected override Node Build()
        {
            var id = (Reference ?? Use(DnetOverlay.CurrentReference))?.GetOverlayReferenceId() ?? 0;
            var style = new System.Text.StringBuilder();
            DnetOverlay.Add(style, "max-height", MaxHeight);
            DnetOverlay.Add(style, "max-width", MaxWidth);
            DnetOverlay.Add(style, "background", TooltipColor);
            DnetOverlay.Add(style, "color", TooltipForeground);
            return Div(Id("dnet-tooltip-" + id.ToString(System.Globalization.CultureInfo.InvariantCulture)), Attr("role", "tooltip"),
                Class(DnetClasses.Join("dnet-tooltip", string.IsNullOrEmpty(TooltipClass) ? null : TooltipClass)),
                style.Length > 0 ? Attr("style", style.ToString()) : Spread(),
                Div(Class("dnet-tooltip-content"),
                    string.IsNullOrEmpty(Text) ? Spread() : Text(Text!),
                    ContentChild is null ? Spread() : ContentChild));
        }
    }
}
