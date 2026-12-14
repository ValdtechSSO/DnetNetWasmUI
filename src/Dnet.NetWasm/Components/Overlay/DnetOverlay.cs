using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Infrastructure;
using NetWasm.UI;
using NetWasm.UI.Dom;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Overlay;

/// <summary>
/// The overlay container: place one in the app's root layout, as Dnet.Blazor's sample places
/// <c>&lt;DnetOverlay BaseZindex="1100" /&gt;</c> in its MainLayout. It renders every overlay the app's
/// <see cref="IOverlayService"/> attaches with Dnet.Blazor's markup (<c>cdk-overlay-container</c>,
/// backdrops, hosts and panes), places them globally or next to an origin, and closes them on Escape,
/// outside pointer, backdrop click and scroll as configured.
/// </summary>
/// <remarks>
/// Focus trapping and document scroll blocking need the page outside the app root; they come from
/// <c>_content/Dnet.NetWasm/assets/dnet.mjs</c> (<c>&lt;dnet-focus-trap&gt;</c>, <c>&lt;dnet-scroll-block&gt;</c>,
/// ADR-0008). Outside-pointer detection hit-tests the pointer against the panes' rectangles.
/// </remarks>
public sealed partial class DnetOverlay
{
    /// <summary>The overlay currently being built, for content that needs its reference.</summary>
    public static readonly Context<OverlayReference?> CurrentReference = new("DnetOverlayReference", null);

    private readonly Dictionary<int, Element> panes = new();
    private OverlayService service = null!;
    private IReadOnlySignal<IReadOnlyList<OverlayEntry>> entries = null!;
    private Computed<IReadOnlyList<OverlayEntry>> withBackdrop = null!;

    /// <summary>The z-index the overlays stack from.</summary>
    public int BaseZindex { get; set; }

    /// <summary>The device class for the current window width (≤768 mobile, ≤1024 tablet).</summary>
    public DeviceType GetDeviceType() => service.DeviceType(service.WindowWidth.Peek());

    /// <summary>The container element.</summary>
    public Element GetElement() => container;

    partial void OnInit()
    {
        service = Inject<IOverlayService>() as OverlayService
            ?? throw new InvalidOperationException("DnetOverlay needs the OverlayService that AddDnet() registers.");
        service.BaseZindex = BaseZindex;
        var all = service.Entries;
        entries = all;
        withBackdrop = new Computed<IReadOnlyList<OverlayEntry>>(() =>
        {
            var list = new List<OverlayEntry>();
            foreach (var e in all.Value) if (e.Config.HasBackdrop) list.Add(e);
            return list;
        });

        OnMount(() => service.WindowWidth.Value = Viewport().Width);
        OnWindow("resize", _ => service.WindowWidth.Value = Viewport().Width, ListenerFlags.Passive);

        // Escape and outside pointer act on the topmost overlay that asks for them, as Dnet.Blazor does.
        var anyEscape = new Computed<bool>(() =>
        {
            foreach (var e in all.Value) if (e.Config.CloseOnEscape) return true;
            return false;
        });
        var anyOutside = new Computed<bool>(() =>
        {
            foreach (var e in all.Value) if (e.Config.CloseOnOutsidePointer) return true;
            return false;
        });
        new Effect(() =>
        {
            if (anyEscape.Value) OnDocument("keydown", e => { if (e.Key == "Escape") CloseTopmost(c => c.CloseOnEscape); });
        });
        new Effect(() =>
        {
            if (anyOutside.Value) OnDocument("pointerdown", OutsidePointer);
        });
    }

    private static bool AnyBlocks(IReadOnlyList<OverlayEntry> list)
    {
        foreach (var e in list) if (e.Config.ScrollStrategy == OverlayScrollStrategy.Block) return true;
        return false;
    }

    private List<OverlayEntry> FromTop()
    {
        var list = new List<OverlayEntry>(service.Snapshot());
        list.Sort((a, b) => b.Config.LastZindex.CompareTo(a.Config.LastZindex));
        return list;
    }

    private void CloseTopmost(Func<OverlayConfig, bool> predicate)
    {
        foreach (var e in FromTop())
        {
            if (!predicate(e.Config)) continue;
            service.Detach(new OverlayResult { OverlayReferenceId = e.Id, CloseReason = CloseReason.Cancel });
            return;
        }
    }

    private void OutsidePointer(DomEvent e)
    {
        foreach (var entry in FromTop())
        {
            if (panes.TryGetValue(entry.Id, out var pane))
            {
                var r = pane.GetRect();
                if (e.ClientX >= r.Left && e.ClientX <= r.Right && e.ClientY >= r.Top && e.ClientY <= r.Bottom) return;
            }

            if (!entry.Config.CloseOnOutsidePointer) continue;
            service.Detach(new OverlayResult { OverlayReferenceId = entry.Id, CloseReason = CloseReason.Cancel });
            return;
        }
    }

    // A backdrop's look is fixed when it is added, as Dnet.Blazor renders it once.
    private string BackdropClass(OverlayEntry entry)
    {
        var config = entry.Config;
        var desktop = service.DeviceType(service.WindowWidth.Peek()) == DeviceType.Desktop;
        return DnetClasses.Join("cdk-overlay-backdrop cdk-overlay-backdrop-showing",
            DnetClasses.When(config.HasTransparentBackdrop && desktop, "cdk-overlay-transparent-backdrop"),
            DnetClasses.When(!config.HasTransparentBackdrop || !desktop, "cdk-overlay-dark-backdrop"),
            string.IsNullOrEmpty(config.BackdropClass) ? null : config.BackdropClass);
    }

    private static string BackdropStyle(OverlayEntry entry)
    {
        var z = entry.BackdropZindex.ToString(CultureInfo.InvariantCulture);
        return entry.BackdropHidden ? "opacity: 0; z-index: " + z : "z-index: " + z;
    }

    private void BackdropClicked(OverlayEntry entry)
    {
        if (!entry.Config.DisableBackdropClick)
            service.BackdropClicked(new OverlayResult { CloseReason = CloseReason.Cancel, OverlayReferenceId = entry.Id });
    }

    private Node Host(OverlayEntry entry)
    {
        var config = entry.Config;
        var device = service.DeviceType(service.WindowWidth.Peek());
        ApplyDeviceStrategy(config, device);
        var connected = config.PositionStrategy == PositionStrategy.FlexibleConnectedTo;
        var hostStyle = new Signal<string?>(connected ? null : GlobalHostStyle(config));
        // A connected pane stays hidden until it has been measured and placed (Dnet.Blazor shows it unplaced
        // until its first OnAfterRender measurement completes).
        var paneStyle = new Signal<string?>(connected ? "visibility:hidden;" : GlobalPaneStyle(config, device));
        var positionClasses = new Signal<string?>(null);
        // Dnet.Blazor's host starts with class="" and gets its class after its first render, so a connected pane
        // is first measured at its natural size against the container, not squeezed into the 1px bounding box.
        var hostClass = new Signal<string?>(connected ? null : "cdk-global-overlay-wrapper");
        var id = Number(entry.Id);
        Provide(CurrentReference, entry.Reference);   // for components built inside the content

        var pane = Div(Id("cdk-overlay-pane-" + id), Attr("data-dnet-overlay-id", id),
            // A configuration update (Dnet.Blazor's RequestConfigurationUpdate) re-renders the pane's ARIA too.
            config.Role is not null ? Attr("role", config.Role) : Spread(),
            Attr("aria-label", () => { _ = entry.ConfigurationVersion.Value; return config.AriaLabel; }),
            Attr("aria-labelledby", () => { _ = entry.ConfigurationVersion.Value; return config.AriaLabelledBy; }),
            Attr("aria-describedby", () => { _ = entry.ConfigurationVersion.Value; return config.AriaDescribedBy; }),
            config.AriaLive is not null ? Attr("aria-live", config.AriaLive) : Spread(),
            config.AriaMultiSelectable ? Attr("aria-multiselectable", "true") : Spread(),
            config.AriaAtomic ? Attr("aria-atomic", "true") : Spread(),
            config.AriaModal ? Attr("aria-modal", "true") : Spread(),
            config.Direction is not null ? Attr("dir", config.Direction) : Spread(),
            config.TrapFocus ? Attr("tabindex", "-1") : Spread(),
            Class(() => DnetClasses.Join("cdk-overlay-pane",
                string.IsNullOrEmpty(config.PanelClass) ? null : config.PanelClass,
                ComponentClass(config, device),
                positionClasses.Value)),
            Attr("style", () => paneStyle.Value),
            entry.Content(entry.Reference));
        panes[entry.Id] = pane;
        OnCleanup(() => panes.Remove(entry.Id));

        // A configuration update (UpdateSize) re-applies the styles.
        var configured = 0;
        new Effect(() =>
        {
            _ = entry.ConfigurationVersion.Value;
            if (configured++ == 0) return;
            if (config.PositionStrategy == PositionStrategy.FlexibleConnectedTo) OnMount(Reposition);
            else
            {
                Scheduler.Batch(() =>
                {
                    hostStyle.Value = GlobalHostStyle(config);
                    paneStyle.Value = GlobalPaneStyle(config, service.DeviceType(service.WindowWidth.Peek()));
                });
            }
        });

        if (connected)
        {
            // Measure after the pane is in the document, then whenever it, the window or the request changes.
            new Effect(() =>
            {
                _ = entry.PositionVersion.Value;
                _ = service.WindowWidth.Value;
                OnMount(Reposition);
            });
            OnResize(pane, _ => Reposition());
        }

        if (config.ScrollStrategy == OverlayScrollStrategy.Reposition && connected)
        {
            OnWindow("scroll", _ => Reposition(), ListenerFlags.Capture | ListenerFlags.Passive);
        }
        else if (config.ScrollStrategy == OverlayScrollStrategy.Close)
        {
            OnWindow("scroll", e =>
            {
                if (e.Inside && !config.CloseOnOverlayScroll) return;
                service.Detach(new OverlayResult { OverlayReferenceId = entry.Id, CloseReason = CloseReason.Cancel });
            }, ListenerFlags.Capture | ListenerFlags.Passive, within: pane);
        }

        return Div(Id("cdk-overlay-host-" + id),
            config.ThemeScope is not null ? Attr("data-dnet-theme", config.ThemeScope) : Spread(),
            Attr("class", () => hostClass.Value),
            Attr("style", () => hostStyle.Value),
            pane,
            config.TrapFocus
                ? El("dnet-focus-trap", Attr("hidden", ""), Attr("data-target", "cdk-overlay-pane-" + id),
                    config.InitialFocusSelector is not null ? Attr("data-initial-focus", config.InitialFocusSelector) : Spread(),
                    Attr("data-restore-focus", config.RestoreFocus ? "true" : "false"))
                : Spread());

        void Reposition()
        {
            if (!panes.ContainsKey(entry.Id)) return;
            // A pane that is not laid out yet (its row is still being inserted) measures 0×0: placing it from that
            // would pick the wrong position for a frame. Its resize observer runs again once it has a size.
            var paneRect = pane.GetRect();
            if (paneRect.Width <= 0 && paneRect.Height <= 0) return;
            var position = ConnectedLayout.Compute(config, paneRect, container.GetRect());
            if (position is null) return;
            Scheduler.Batch(() =>
            {
                paneStyle.Value = position.PaneStyle;
                hostStyle.Value = position.HostStyle;
                hostClass.Value = "cdk-overlay-connected-position-bounding-box";
                positionClasses.Value = position.PanelClasses;
            });
        }
    }

    // Dnet.Blazor's mobile/tablet behaviour: panels open centred; other overlays use their global placement.
    private static void ApplyDeviceStrategy(OverlayConfig config, DeviceType device)
    {
        if (device == DeviceType.Desktop) return;
        switch (config.ComponentType)
        {
            case ComponentType.Select:
            case ComponentType.Dialog:
            case ComponentType.Autocomplete:
            case ComponentType.FloatingDoubleList:
            case ComponentType.ConnectedPanel:
            case ComponentType.DatePicker:
            case ComponentType.DatePickerWeek:
            case ComponentType.TimePicker:
                config.PositionStrategy = PositionStrategy.Global;
                config.GlobalPositionStrategy = new GlobalPositionStrategyBuilder().CenterVertically("").CenterHorizontally("");
                break;
            case ComponentType.ToolTip:
                break;
            default:
                config.PositionStrategy = PositionStrategy.Global;
                break;
        }
    }

    private static string? ComponentClass(OverlayConfig config, DeviceType device)
    {
        if (device != DeviceType.Mobile) return null;
        return config.ComponentType switch
        {
            ComponentType.Select => "dnet-select-mobile",
            ComponentType.Dialog => "dnet-dialog-mobile",
            ComponentType.Autocomplete => "dnet-autocomplete-mobile",
            ComponentType.FloatingDoubleList => "dnet-floatingdoubleList-mobile",
            ComponentType.ConnectedPanel => "dnet-connectedpanel-mobile",
            ComponentType.DatePicker => "dnet-datepicker-mobile",
            ComponentType.DatePickerWeek => "dnet-datepickerWeek-mobile",
            ComponentType.TimePicker => "dnet-timepicker-mobile",
            ComponentType.FloatingPanel => "dnet-floatingpanel-mobile",
            _ => null,
        };
    }

    private static bool Flush(string? size, string? max, string full, string fullViewport) =>
        (size == full || size == fullViewport) && (string.IsNullOrEmpty(max) || max == full || max == fullViewport);

    internal static string GlobalHostStyle(OverlayConfig config)
    {
        var g = config.GlobalPositionStrategy;
        var justify = Flush(config.Width, config.MaxWidth, "100%", "100vw") ? "flex-start" : g.GetJustifyContent();
        var align = Flush(config.Height, config.MaxHeight, "100%", "100vh") ? "flex-start" : g.GetAlignItems();
        var sb = new StringBuilder();
        Add(sb, "justify-content", justify);
        Add(sb, "align-items", align);
        Add(sb, "z-index", config.HostZindex?.ToString(CultureInfo.InvariantCulture) ?? "");
        return sb.ToString();
    }

    internal static string GlobalPaneStyle(OverlayConfig config, DeviceType device)
    {
        var g = config.GlobalPositionStrategy;
        string? width = config.Width, height = config.Height;
        if (device == DeviceType.Mobile)
        {
            (width, height) = config.ComponentType switch
            {
                ComponentType.Select or ComponentType.Dialog or ComponentType.Autocomplete or ComponentType.FloatingDoubleList => ("95%", "65dvh"),
                ComponentType.ConnectedPanel or ComponentType.DatePicker or ComponentType.DatePickerWeek or ComponentType.TimePicker => ("95%", (string?)null),
                ComponentType.FloatingPanel => ("100%", (string?)null),
                _ => ((string?)null, (string?)null),
            };
        }

        var sb = new StringBuilder("pointer-events:auto;");
        Add(sb, "position", "static");
        Add(sb, "visibility", "visible");
        Add(sb, "margin-left", Flush(config.Width, config.MaxWidth, "100%", "100vw") ? "0" : g.GetLeftOffset());
        Add(sb, "margin-top", Flush(config.Height, config.MaxHeight, "100%", "100vh") ? "0" : g.GetTopOffset());
        Add(sb, "margin-bottom", g.GetBottomOffset());
        Add(sb, "margin-right", g.GetRightOffset());
        Add(sb, "width", width);
        Add(sb, "height", height);
        Add(sb, "min-height", config.MinHeight);
        Add(sb, "min-width", config.MinWidth);
        Add(sb, "max-width", config.MaxWidth);
        Add(sb, "max-height", config.MaxHeight);
        Add(sb, "margin-top", config.MarginTop);
        Add(sb, "margin-bottom", config.MarginBottom);
        Add(sb, "z-index", config.PanelZindex?.ToString(CultureInfo.InvariantCulture));
        var style = sb.ToString();
        return string.IsNullOrWhiteSpace(config.PanelStyle) ? style : style + ";" + config.PanelStyle;
    }

    internal static void Add(StringBuilder sb, string property, string? value)
    {
        if (string.IsNullOrEmpty(value)) return;
        sb.Append(property).Append(':').Append(value).Append(';');
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>The styles of a connected overlay for one placement.</summary>
internal sealed class ConnectedLayoutResult
{
    internal string PaneStyle { get; set; } = "";
    internal string HostStyle { get; set; } = "";
    internal string? PanelClasses { get; set; }
}

/// <summary>
/// Dnet.Blazor's flexible connected placement (DnetOverlayPane.GetFlexibleStyles and
/// DnetOverlayHost.SetBoundingBoxStyles), as pure functions of the measured rectangles.
/// </summary>
internal static class ConnectedLayout
{
    internal static ConnectedLayoutResult? Compute(OverlayConfig config, Rect paneRect, Rect containerRect)
    {
        var builder = config.FlexibleConnectedPositionStrategyBuilder;
        var origin = builder.GetOriginRect();
        if (origin is null || builder.Positions().Count == 0) return null;
        return Compute(config, origin, paneRect, containerRect);
    }

    internal static ConnectedLayoutResult Compute(OverlayConfig config, ClientRect origin, Rect paneRect, Rect containerRect)
    {
        var builder = config.FlexibleConnectedPositionStrategyBuilder;
        var margin = builder.ViewportMargin();
        var viewport = new ClientRect
        {
            Top = margin, Left = margin,
            Right = containerRect.Width - margin, Bottom = containerRect.Height - margin,
            Width = containerRect.Width - 2 * margin, Height = containerRect.Height - 2 * margin,
        };
        var overlay = new ClientRect { Width = paneRect.Width, Height = paneRect.Height };

        ConnectedPosition? chosen = null;
        Point? chosenOrigin = null;
        OverlayFit? fallbackFit = null;
        ConnectedPosition? fallback = null;
        Point? fallbackOrigin = null;
        foreach (var position in builder.Positions())
        {
            var originPoint = OriginPoint(origin, position, builder.IsRtl());
            var overlayPoint = OverlayPoint(originPoint, overlay, position, builder.IsRtl());
            var fit = builder.GetOverlayFit(overlayPoint, overlay, viewport, position);
            if (fit.IsCompletelyWithinViewport)
            {
                chosen = position;
                chosenOrigin = originPoint;
                break;
            }

            if (fallbackFit is not null && !(fallbackFit.VisibleArea < fit.VisibleArea)) continue;
            fallbackFit = fit;
            fallback = position;
            fallbackOrigin = originPoint;
        }

        chosen ??= fallback!;
        chosenOrigin ??= fallbackOrigin!;
        return new ConnectedLayoutResult
        {
            PaneStyle = PaneStyle(config, chosenOrigin, chosen, origin, overlay, containerRect),
            HostStyle = HostStyle(config, chosenOrigin, chosen, viewport),
            PanelClasses = chosen.PanelClass is { Count: > 0 } classes ? string.Join(" ", classes) : null,
        };
    }

    internal static Point OriginPoint(ClientRect origin, ConnectedPosition pos, bool rtl)
    {
        double x;
        if (pos.OriginX == HorizontalConnectionPos.Center) x = origin.Left + origin.Width / 2;
        else
        {
            var startX = rtl ? origin.Right : origin.Left;
            var endX = rtl ? origin.Left : origin.Right;
            x = pos.OriginX == HorizontalConnectionPos.Start ? startX : endX;
        }

        var y = pos.OriginY == VerticalConnectionPos.Center ? origin.Top + origin.Height / 2
            : pos.OriginY == VerticalConnectionPos.Top ? origin.Top : origin.Bottom;
        return new Point { X = x, Y = y };
    }

    internal static Point OverlayPoint(Point originPoint, ClientRect overlay, ConnectedPosition pos, bool rtl)
    {
        var startX = pos.OverlayX == HorizontalConnectionPos.Center ? -overlay.Width / 2
            : pos.OverlayX == HorizontalConnectionPos.Start ? (rtl ? -overlay.Width : 0)
            : (rtl ? 0 : -overlay.Width);
        var startY = pos.OverlayY == VerticalConnectionPos.Center ? -overlay.Height / 2
            : pos.OverlayY == VerticalConnectionPos.Top ? 0 : -overlay.Height;
        return new Point { X = originPoint.X + startX, Y = originPoint.Y + startY };
    }

    private static string PaneStyle(OverlayConfig config, Point originPoint, ConnectedPosition position, ClientRect origin, ClientRect overlay, Rect containerRect)
    {
        var builder = config.FlexibleConnectedPositionStrategyBuilder;
        var exact = builder.HasExactPosition();
        var sb = new StringBuilder();
        if (exact)
        {
            var point = OverlayPoint(originPoint, overlay, position, builder.IsRtl());
            var y = point.Y + (position.OffsetY ?? 0) - containerRect.Top;
            if (position.OverlayY == VerticalConnectionPos.Bottom)
                DnetOverlay.Add(sb, "bottom", Px(containerRect.Height - (Math.Floor(y) + overlay.Height)));
            else
                DnetOverlay.Add(sb, "top", Px(Math.Floor(y)));

            var x = point.X + (position.OffsetX ?? 0);
            var right = builder.IsRtl() ? position.OverlayX != HorizontalConnectionPos.End : position.OverlayX == HorizontalConnectionPos.End;
            if (right) DnetOverlay.Add(sb, "right", Px(containerRect.Width - (x + overlay.Width)));
            else DnetOverlay.Add(sb, "left", Px(x));
        }
        else
        {
            DnetOverlay.Add(sb, "position", "static");
        }

        if (builder.GetOffsetX() != 0 || builder.GetOffsetY() != 0)
            DnetOverlay.Add(sb, "transform", "translate(" + Num(builder.GetOffsetX()) + "px, " + Num(builder.GetOffsetY()) + "px)");

        var originWidth = Px(origin.Width);
        var selection = config.ComponentType is ComponentType.Autocomplete or ComponentType.Select;
        var width = selection && string.IsNullOrEmpty(config.Width) ? originWidth : config.Width;
        DnetOverlay.Add(sb, "pointer-events", "auto");
        DnetOverlay.Add(sb, "visibility", "visible");
        DnetOverlay.Add(sb, "width", width);
        DnetOverlay.Add(sb, "height", config.Height);
        DnetOverlay.Add(sb, "min-height", config.MinHeight);
        DnetOverlay.Add(sb, "min-width", string.IsNullOrEmpty(config.MinWidth) ? originWidth : config.MinWidth);
        if (exact) DnetOverlay.Add(sb, "max-width", config.MaxWidth);
        if (exact) DnetOverlay.Add(sb, "max-height", config.MaxHeight);
        DnetOverlay.Add(sb, "margin-top", config.MarginTop);
        DnetOverlay.Add(sb, "margin-bottom", config.MarginBottom);
        DnetOverlay.Add(sb, "z-index", config.PanelZindex?.ToString(CultureInfo.InvariantCulture));
        return sb.ToString();
    }

    private static string HostStyle(OverlayConfig config, Point origin, ConnectedPosition position, ClientRect viewport)
    {
        var builder = config.FlexibleConnectedPositionStrategyBuilder;
        var z = config.HostZindex?.ToString(CultureInfo.InvariantCulture);
        var sb = new StringBuilder();
        if (builder.HasExactPosition())
        {
            DnetOverlay.Add(sb, "top", "0px");
            DnetOverlay.Add(sb, "left", "0px");
            DnetOverlay.Add(sb, "width", "100%");
            DnetOverlay.Add(sb, "height", "100%");
            DnetOverlay.Add(sb, "z-index", z);
            return sb.ToString();
        }

        var margin = builder.ViewportMargin();
        var rtl = builder.IsRtl();
        double height, top = 0, bottom = 0;
        if (position.OverlayY == VerticalConnectionPos.Top)
        {
            top = origin.Y;
            height = viewport.Height - top + margin;
        }
        else if (position.OverlayY == VerticalConnectionPos.Bottom)
        {
            bottom = viewport.Height - origin.Y + margin * 2;
            height = viewport.Height - bottom + margin;
        }
        else
        {
            var smallest = Math.Min(viewport.Bottom - origin.Y + viewport.Top, origin.Y);
            height = smallest * 2;
            top = origin.Y - smallest;
        }

        var boundedRight = (position.OverlayX == HorizontalConnectionPos.Start && !rtl) || (position.OverlayX == HorizontalConnectionPos.End && rtl);
        var boundedLeft = (position.OverlayX == HorizontalConnectionPos.End && !rtl) || (position.OverlayX == HorizontalConnectionPos.Start && rtl);
        double width, left = 0, right = 0;
        if (boundedLeft)
        {
            right = viewport.Width - origin.X + margin;
            width = origin.X - margin;
        }
        else if (boundedRight)
        {
            left = origin.X;
            width = viewport.Right - origin.X;
        }
        else
        {
            var smallest = Math.Min(viewport.Right - origin.X + viewport.Left, origin.X);
            width = smallest * 2;
            left = origin.X - smallest;
        }

        DnetOverlay.Add(sb, "height", Px(height));
        DnetOverlay.Add(sb, "top", Px(top));
        DnetOverlay.Add(sb, "bottom", Px(bottom));
        DnetOverlay.Add(sb, "width", Px(width));
        DnetOverlay.Add(sb, "left", Px(left));
        DnetOverlay.Add(sb, "right", Px(right));
        DnetOverlay.Add(sb, "z-index", z);
        DnetOverlay.Add(sb, "align-items", position.OverlayX == HorizontalConnectionPos.Center ? "center"
            : position.OverlayX == HorizontalConnectionPos.End ? "flex-end" : "flex-start");
        DnetOverlay.Add(sb, "justify-content", position.OverlayY == VerticalConnectionPos.Center ? "center"
            : position.OverlayY == VerticalConnectionPos.Bottom ? "flex-end" : "flex-start");
        DnetOverlay.Add(sb, "max-height", config.MaxHeight);
        DnetOverlay.Add(sb, "max-width", config.MaxWidth);
        return sb.ToString();
    }

    private static string Px(double value) => Num(value) + "px";

    private static string Num(double value) => value.ToString(CultureInfo.InvariantCulture);
}
