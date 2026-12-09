using System;
using System.Collections.Generic;
using System.Linq;
using Dnet.NetWasm.Components.Tabs.Infrastructure.Models;
using Dnet.NetWasm.Infrastructure;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Tabs;

/// <summary>
/// Material-style tabs: a header of tab labels with keyboard navigation and scroll buttons when the
/// labels overflow, and the selected tab's content below. Port of Dnet.Blazor's <c>DnetTabGroup</c>
/// (same <c>mat-tab-*</c> markup). Measurements use the framework's <c>GetRect</c> instead of JS interop.
/// </summary>
public sealed partial class DnetTabGroup
{
    internal static readonly Context<DnetTabGroup?> Current = new("DnetTabGroup", null);

    private readonly Signal<IReadOnlyList<DnetTab>> tabs = new(Array.Empty<DnetTab>());
    private readonly Signal<int> selectedId = new(1);
    private readonly Signal<bool> showPagination = new(false);
    private readonly Signal<double> scrollDistance = new(0);
    private readonly Signal<bool> disableBefore = new(true);
    private readonly Signal<bool> disableAfter = new(true);
    private readonly Signal<string> transformX = new("0px");
    private readonly Dictionary<DnetTab, Element> labels = new();
    private Computed<IReadOnlyList<DnetTab>> ordered = null!;
    private Computed<IReadOnlyList<DnetTab?>> activeTab = null!;
    private Selector<int> isSelected = null!;
    private DnetLocalizer localizer = null!;

    /// <summary>The <see cref="DnetTab"/>s.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>The id of the tab to select; a later change selects that tab.</summary>
    public Prop<int> SelectedTabId { get; set; } = 0;

    /// <summary>Draws a border under the header.</summary>
    public Prop<bool> TabHeaderBorder { get; set; } = false;

    /// <summary>Raised after the user selects a tab.</summary>
    public Action<TabClikedEventData>? OnTabClicked { get; set; }

    /// <summary>The registered tabs.</summary>
    public List<DnetTab> GetTabs() => new(tabs.Peek());

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        var initial = SelectedTabId.Value;
        selectedId.Value = initial > 0 ? initial : 1;
        Provide(Current, this);

        new Effect(() =>
        {
            var requested = SelectedTabId.Value;
            var registered = tabs.Value;
            if (requested > 0 && registered.Any(t => t.Id == requested) && selectedId.Peek() != requested) selectedId.Value = requested;
        });

        ordered = new Computed<IReadOnlyList<DnetTab>>(() => tabs.Value.OrderBy(t => t.Order).ToList());
        activeTab = new Computed<IReadOnlyList<DnetTab?>>(() => new[] { tabs.Value.FirstOrDefault(t => t.Id == selectedId.Value) });
        isSelected = new Selector<int>(selectedId);
        OnMount(Measure);
    }

    private string LabelClass(DnetTab tab) => DnetClasses.Join("mat-tab-label mat-focus-indicator",
        DnetClasses.When(isSelected.Is(tab.Id), "mat-tab-label-active"),
        DnetClasses.When(tab.Disabled.Value, "mat-tab-disabled"));

    // The label element (measured, scrolled to and focused) and its inline style, applied on its own so that a
    // visible tab has no style attribute.
    private Content[] LabelExtras(DnetTab tab) => new[]
    {
        DnetAttributes.OnElement(element => labels[tab] = element),
        Spread(Style(() => tab.IsHidden.Value ? "display:none" : null)),
    };

    private static string PaginationClass(string side, bool disabled) =>
        "mat-tab-header-pagination " + side + (disabled ? " mat-tab-header-pagination-disabled" : "");

    private void Paginate(int direction)
    {
        var view = labelContainer.GetRect().Width;
        ScrollTo(scrollDistance.Peek() + direction * view / 3);
    }

    internal void AddTab(DnetTab tab)
    {
        var current = tabs.Peek();
        var id = 1;
        foreach (var t in current) id = Math.Max(id, t.Id + 1);
        tab.Id = id;
        tabs.Value = new List<DnetTab>(current) { tab };
    }

    internal void RemoveTab(DnetTab tab)
    {
        var remaining = tabs.Peek().Where(t => !ReferenceEquals(t, tab)).ToList();
        labels.Remove(tab);
        Scheduler.Batch(() =>
        {
            tabs.Value = remaining;
            if (selectedId.Peek() == tab.Id)
            {
                var replacement = remaining.OrderBy(t => t.Order).FirstOrDefault(t => !t.Disabled.Value);
                selectedId.Value = replacement?.Id ?? 0;
            }
        });
    }

    /// <summary>Selects <paramref name="tab"/> as a user click does, unless it is disabled.</summary>
    public void TabClicked(DnetTab tab)
    {
        if (tab is null) throw new ArgumentNullException(nameof(tab));
        if (tab.Disabled.Value) return;
        Scheduler.Batch(() =>
        {
            selectedId.Value = tab.Id;
            ScrollToLabel(tab);
        });
        OnTabClicked?.Invoke(new TabClikedEventData { TabId = tab.Id });
    }

    private void KeyDown(DnetTab tab, string key)
    {
        var candidates = tabs.Peek().Where(t => !t.Disabled.Value && !t.IsHidden.Value).OrderBy(t => t.Order).ToList();
        var index = candidates.IndexOf(tab);
        if (index < 0) return;
        DnetTab? next = key switch
        {
            "ArrowRight" or "ArrowDown" => candidates[(index + 1) % candidates.Count],
            "ArrowLeft" or "ArrowUp" => candidates[(index - 1 + candidates.Count) % candidates.Count],
            "Home" => candidates[0],
            "End" => candidates[candidates.Count - 1],
            "Enter" or " " => tab,
            _ => null,
        };
        if (next is null) return;
        TabClicked(next);
        if (labels.TryGetValue(next, out var element)) element.Focus();
    }

    // Dnet.Blazor measures once after the first render (scrollWidth of the list, container width).
    private void Measure()
    {
        var total = TotalLabelWidth();
        var containerWidth = labelContainer.GetRect().Width;
        var maxScroll = total - Math.Round(containerWidth);
        Scheduler.Batch(() =>
        {
            showPagination.Value = total > containerWidth;
            CheckScrollingControls(maxScroll);
        });
    }

    private double TotalLabelWidth()
    {
        double total = 0;
        foreach (var label in labels.Values) total += label.GetRect().Width;
        return total;
    }

    private double MaxScrollDistance() => TotalLabelWidth() - Math.Round(labelContainer.GetRect().Width);

    private void ScrollTo(double position)
    {
        var maxScroll = MaxScrollDistance();
        Scheduler.Batch(() =>
        {
            scrollDistance.Value = Math.Max(0, Math.Min(maxScroll, position));
            UpdateTransform();
            CheckScrollingControls(maxScroll);
        });
    }

    private void ScrollToLabel(DnetTab tab)
    {
        if (!labels.TryGetValue(tab, out var label)) return;
        var container = labelContainer.GetRect();
        var rect = label.GetRect();
        var total = TotalLabelWidth();
        var maxScroll = Math.Max(0, total - Math.Round(container.Width));
        // Offset inside the (translated) list = position relative to the container plus the scroll.
        var before = Math.Round(rect.Left - container.Left + scrollDistance.Peek());
        var after = before + Math.Round(rect.Width);
        var visibleBefore = scrollDistance.Peek();
        var visibleAfter = visibleBefore + container.Width;
        Scheduler.Batch(() =>
        {
            if (before < visibleBefore) scrollDistance.Value = Math.Max(0, Math.Min(maxScroll, scrollDistance.Peek() - (visibleBefore - before + 60)));
            else if (after > visibleAfter) scrollDistance.Value = Math.Max(0, Math.Min(maxScroll, scrollDistance.Peek() + (after - visibleAfter + 60)));
            UpdateTransform();
            CheckScrollingControls(maxScroll);
        });
    }

    private void CheckScrollingControls(double maxScroll)
    {
        var clampedMax = Math.Max(0, maxScroll);
        var distance = scrollDistance.Peek();
        disableBefore.Value = distance <= 0;
        disableAfter.Value = distance >= clampedMax;
    }

    // Dnet.Blazor writes $"-{Convert.ToInt32(distance)}px" after any scroll (so 0 becomes "-0px").
    private void UpdateTransform() => transformX.Value = "-" + Number((int)Math.Round(scrollDistance.Peek(), MidpointRounding.ToEven)) + "px";

    private static string Number(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
