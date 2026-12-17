using Dnet.NetWasm.Components.Paginator;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

public class PaginatorTests
{
    [Fact]
    public void Range_label_and_page_ranges_follow_Dnet_Blazor()
    {
        var paginator = new Paginator();
        Assert.Equal(Tuple.Create(5, 5), paginator.GetRangePage(2, 5, 12));
        Assert.Equal(Tuple.Create(10, 2), paginator.GetRangePage(3, 5, 12));
        Assert.Equal("11 - 12 de 12", paginator.GetRangeLabel(3, 5, 12));
        Assert.Equal("0 de 0", paginator.GetRangeLabel(1, 5, 0));
        Assert.Equal("0 de 7", paginator.GetRangeLabel(1, 0, 7));
        Assert.Equal("1 - 5 of 7", new Paginator(new Localization.DnetLocalizer("en-US")).GetRangeLabel(1, 5, 7));
    }

    [Fact]
    public void Buttons_move_between_pages_and_report_them()
    {
        var reports = new List<string>();
        var total = new Signal<int>(12);
        using var r = TestRenderer.Render(new DnetPaginator
        {
            CurrentPage = 1, PageSize = 5, TotalItems = total,
            OnGoToFirstPage = p => reports.Add("first " + p), OnGoToPreviousPage = p => reports.Add("previous " + p),
            OnGoToNextPage = p => reports.Add("next " + p), OnGoToLastPage = p => reports.Add("last " + p),
        }, new Services().AddDnet());

        Assert.Equal("Paginación", r.Find("nav.dnet-paginator").GetAttribute("aria-label"));
        Assert.Equal("1", r.Find(".dnet-paginator-page-input").Value);
        Assert.Equal("de 3", r.FindAll(".dnet-paginator-page-container span")[1].Text);
        Assert.Equal("1 - 5 de 12", r.Find(".dnet-paginator-range-label").Text);
        Assert.True(r.Find(".dnet-paginator-navigation-first").HasAttribute("disabled"));
        Assert.True(r.Find(".dnet-paginator-navigation-previous").HasAttribute("disabled"));
        Assert.Equal("grey", r.Find(".dnet-paginator-navigation-first svg").GetAttribute("fill"));
        Assert.Equal("currentColor", r.Find(".dnet-paginator-navigation-next svg").GetAttribute("fill"));

        r.Click(r.Find(".dnet-paginator-navigation-next"));
        r.Click(r.Find(".dnet-paginator-navigation-last"));
        Scheduler.Flush();
        Assert.Equal("11 - 12 de 12", r.Find(".dnet-paginator-range-label").Text);
        Assert.True(r.Find(".dnet-paginator-navigation-next").HasAttribute("disabled"));
        r.Click(r.Find(".dnet-paginator-navigation-previous"));
        r.Click(r.Find(".dnet-paginator-navigation-first"));
        Scheduler.Flush();
        Assert.Equal(["next 2", "last 3", "previous 2", "first 1"], reports);

        // A new total from the parent keeps the page within range.
        r.Click(r.Find(".dnet-paginator-navigation-last"));
        total.Value = 4;
        Scheduler.Flush();
        Assert.Equal("1", r.Find(".dnet-paginator-page-input").Value);
        Assert.Equal("1 - 4 de 4", r.Find(".dnet-paginator-range-label").Text);
    }

    [Fact]
    public void A_typed_page_is_applied_after_a_pause_within_range() => SingleThread.Run(async () =>
    {
        var reports = new List<int>();
        using var r = TestRenderer.Render(new DnetPaginator
        {
            CurrentPage = 1, PageSize = 10, TotalItems = 95, OnGoToSpecificPage = reports.Add,
        }, new Services().AddDnet());
        var input = r.Find(".dnet-paginator-page-input");

        r.Input(input, "40");
        r.Dispatch(input, new DomEvent("keyup", key: "0"));
        for (var i = 0; i < 100 && reports.Count == 0; i++)
        {
            await Task.Delay(10);
            Scheduler.Flush();
        }

        Assert.Equal([10], reports);   // clamped to the last page
        Assert.Equal("10", input.Value);
        Assert.Equal("91 - 95 de 95", r.Find(".dnet-paginator-range-label").Text);
    });

    [Fact]
    public void Disabled_paginator_ignores_the_user()
    {
        var reports = new List<int>();
        using var r = TestRenderer.Render(new DnetPaginator
        {
            CurrentPage = 2, PageSize = 5, TotalItems = 20, Disabled = true, OnGoToNextPage = reports.Add,
        }, new Services().AddDnet());
        Assert.True(r.Find(".dnet-paginator-page-input").HasAttribute("disabled"));
        Assert.All(r.FindAll(".dnet-paginator-icon-button"), b => Assert.True(b.HasAttribute("disabled")));
        r.Click(r.Find(".dnet-paginator-navigation-next"));
        Scheduler.Flush();
        Assert.Empty(reports);
        Assert.Equal("6 - 10 de 20", r.Find(".dnet-paginator-range-label").Text);
    }

    // Not in Dnet.Blazor (ADR-0020).
    [Fact]
    public void Page_size_buttons_appear_only_when_sizes_are_given_and_report_the_choice()
    {
        using (var plain = TestRenderer.Render(new DnetPaginator { CurrentPage = 1, PageSize = 5, TotalItems = 12 }, new Services().AddDnet()))
        {
            Assert.Empty(plain.FindAll(".dnet-paginator-page-size"));
            Assert.Equal(2, plain.FindAll(".dnet-paginator-page-container span").Count);
        }

        var chosen = new List<int>();
        var size = new Signal<int>(25);
        var disabled = new Signal<bool>(false);
        using var r = TestRenderer.Render(new DnetPaginator
        {
            CurrentPage = 1, PageSize = size, TotalItems = 120, Disabled = disabled,
            // Sizes that are not positive or repeated are left out.
            PageSizeOptions = new(new List<int> { 10, 25, 25, 0, 50 }), PageSizeLabel = "Rows per page",
            OnPageSizeChanged = chosen.Add,
        }, new Services().AddDnet());
        var group = r.Find(".dnet-paginator-page-container .dnet-paginator-page-size");
        Assert.Equal("group", group.GetAttribute("role"));
        Assert.Equal("Rows per page", group.GetAttribute("aria-label"));
        var buttons = r.FindAll(".dnet-paginator-page-size button");
        Assert.Equal(["10", "25", "50"], buttons.Select(b => b.Text).ToArray());
        Assert.Equal(["false", "true", "false"], buttons.Select(b => b.GetAttribute("aria-pressed") ?? "").ToArray());
        Assert.Equal("dnet-paginator-page-size-option active", buttons[1].GetAttribute("class"));
        Assert.Equal("dnet-paginator-page-size-option", buttons[0].GetAttribute("class"));

        // The current size reports nothing; another one does, and the parent's new size becomes the pressed one.
        r.Click(buttons[1]);
        r.Click(buttons[2]);
        Scheduler.Flush();
        Assert.Equal([50], chosen);
        size.Value = 50;
        Scheduler.Flush();
        Assert.Equal(["false", "false", "true"], r.FindAll(".dnet-paginator-page-size button").Select(b => b.GetAttribute("aria-pressed") ?? "").ToArray());
        Assert.Equal("1 - 50 de 120", r.Find(".dnet-paginator-range-label").Text);

        disabled.Value = true;
        Scheduler.Flush();
        Assert.All(r.FindAll(".dnet-paginator-page-size button"), b => Assert.True(b.HasAttribute("disabled")));
        r.Click(r.FindAll(".dnet-paginator-page-size button")[0]);
        Scheduler.Flush();
        Assert.Equal([50], chosen);
    }
}
