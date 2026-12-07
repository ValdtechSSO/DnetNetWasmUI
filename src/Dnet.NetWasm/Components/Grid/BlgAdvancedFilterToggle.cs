using System;
using System.Collections.Generic;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Infrastructure.Models.SearchModels.FilterModels;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Grid;

/// <summary>
/// A column header's advanced filter button: it opens a <see cref="BlgAdvancedFilterPanel"/> beside it and applies or resets the
/// column's filter when the panel closes. Port of Dnet.Blazor's <c>BlgAdvancedFilterToggle</c>.
/// </summary>
public sealed partial class BlgAdvancedFilterToggle
{
    private readonly Signal<bool> isOpen = new(false);
    private DnetLocalizer localizer = null!;
    private IOverlayService overlays = null!;
    private Func<string?>? themeScope;
    private OverlayReference? menuReference;

    /// <summary>The column's filter, edited in place.</summary>
    public AdvancedFilterModel? FilterData { get; set; }

    /// <summary>The column is filtered (the button shows the filtered image).</summary>
    public Prop<bool> IsFiltered { get; set; } = false;

    /// <summary>The operator a reset gives back to a text column.</summary>
    public FilterOperator DefaultAdvancedFilterOperator { get; set; }

    /// <summary>Raised with true when the filter is applied, false when it is reset.</summary>
    public Action<bool>? OnFilter { get; set; }

    /// <summary>The format used to display date values.</summary>
    public string? DateFormat { get; set; }

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        overlays = Inject<IOverlayService>();
        themeScope = Use(global::Dnet.NetWasm.Components.Theme.DnetThemeScope.Current);
        OnCleanup(() =>
        {
            if (menuReference != null) menuReference.Close -= CloseFilter;
        });
    }

    private void HandleKeyDown(DomEvent e)
    {
        if (e.Key is "Enter" or " ") ToggleMenu();
    }

    private void ToggleMenu()
    {
        if (!isOpen.Peek())
        {
            AttachMenu();
            isOpen.Value = true;
        }
        else
        {
            DetachMenu();
        }
    }

    private void AttachMenu()
    {
        var positions = new List<ConnectedPosition>
        {
            new() { OriginX = HorizontalConnectionPos.Start, OriginY = VerticalConnectionPos.Bottom, OverlayX = HorizontalConnectionPos.Start, OverlayY = VerticalConnectionPos.Top },
            new() { OriginX = HorizontalConnectionPos.Start, OriginY = VerticalConnectionPos.Top, OverlayX = HorizontalConnectionPos.Start, OverlayY = VerticalConnectionPos.Bottom },
            new() { OriginX = HorizontalConnectionPos.End, OriginY = VerticalConnectionPos.Bottom, OverlayX = HorizontalConnectionPos.End, OverlayY = VerticalConnectionPos.Top },
            new() { OriginX = HorizontalConnectionPos.End, OriginY = VerticalConnectionPos.Top, OverlayX = HorizontalConnectionPos.End, OverlayY = VerticalConnectionPos.Bottom },
        };
        var config = new OverlayConfig
        {
            HasBackdrop = true,
            HasTransparentBackdrop = true,
            // Lets a theme dim the page behind the panel on desktop too.
            BackdropClass = "blg-adv-filter-backdrop",
            PositionStrategy = PositionStrategy.FlexibleConnectedTo,
            // Narrow screens show every panel as a global one; this one is centred there like the others.
            GlobalPositionStrategy = new GlobalPositionStrategyBuilder().CenterHorizontally("").CenterVertically(""),
            FlexibleConnectedPositionStrategyBuilder = new FlexibleConnectedPositionStrategyBuilder()
                .WithLockedPosition().WithViewportMargin(8).SetOrigin(menuTrigger).WithFlexibleDimensions(false).WithPositions(positions),
            ThemeScope = themeScope?.Invoke(),
        };
        var filterData = FilterData!;
        var dateFormat = DateFormat;
        menuReference = overlays.Attach(reference => new BlgAdvancedFilterPanel { FilterData = filterData, DateFormat = dateFormat, Reference = reference }.Render(), config);
        menuReference.Close += CloseFilter;
    }

    private void DetachMenu()
    {
        isOpen.Value = false;
        overlays.Detach(new OverlayResult { OverlayReferenceId = menuReference!.GetOverlayReferenceId(), CloseReason = CloseReason.Cancel });
    }

    private void CloseFilter(OverlayResult result)
    {
        isOpen.Value = false;
        if (result.CloseReason == CloseReason.Ok)
        {
            OnFilter?.Invoke(true);
        }
        else if (result.ComponentData is true)
        {
            var filterData = FilterData!;
            filterData.Operator = DefaultAdvancedFilterOperator;
            filterData.AdditionalOperator = FilterOperator.None;
            filterData.Value = filterData.AdditionalValue = "";
            filterData.Condition = FilterCondition.None;
            OnFilter?.Invoke(false);
        }
    }
}
