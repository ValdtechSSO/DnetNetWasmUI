using Dnet.NetWasm.Components.Virtualize;

namespace Dnet.NetWasm.UnitTests;

public class VirtualizeTests
{
    private sealed class Host(Func<Node> build) : Component
    {
        protected override Node Build() => build();
    }

    private static TestRenderer Render(Func<Node> build) => TestRenderer.Render(new Host(build), new Services().AddDnet());

    private static List<int> Numbers(int count) => Enumerable.Range(0, count).ToList();

    private static Node Row(int i) => Div(Class("row"), Attr("data-index", i.ToString()), "Item " + i);

    private static void Report(TestRenderer r, string message, int host = 0) =>
        r.Dispatch(r.FindAll("dnet-virtualize")[host], new DomEvent("change", value: message));

    private static string[] Indices(TestRenderer r) => r.FindAll(".row").Select(e => e.GetAttribute("data-index")!).ToArray();

    private static (string? Before, string? After) Spacers(TestRenderer r)
    {
        var host = r.Find("dnet-virtualize");
        var children = host.Children;
        return (children[0].GetAttribute("data-dnet-virtualize-reserved-height"), children[^1].GetAttribute("data-dnet-virtualize-reserved-height"));
    }

    [Fact]
    public void Before_the_browser_reports_only_the_spacers_render_and_the_after_spacer_reserves_every_item()
    {
        using var r = Render(() => Div(Class("scroller"), new DnetVirtualize<int> { Items = Numbers(1000), ItemContent = Row }));
        var host = r.Find(".scroller dnet-virtualize");
        Assert.Equal("display: contents", host.GetAttribute("style"));
        Assert.Equal(2, host.Children.Count);
        Assert.All(host.Children, spacer => Assert.Equal("true", spacer.GetAttribute("aria-hidden")));
        Assert.Equal("div", host.Children[0].Tag);
        Assert.Equal(("0", "50000"), Spacers(r));
        Assert.Empty(r.FindAll(".row"));
        Assert.False(host.Children[^1].HasAttribute("data-dnet-virtualize-loop-breaker-transform"));
    }

    [Fact]
    public void The_viewport_and_the_overscan_decide_the_window_and_scrolling_slides_it()
    {
        using var r = Render(() => new DnetVirtualize<int> { Items = Numbers(1000), ItemContent = Row, ItemSize = 40f, OverscanCount = 3 }.Render());
        Report(r, "ready");
        Report(r, "spacer|before|0|0|200|2");
        // ceil(200 / 40) + 2 × 3 = 11 rows.
        Assert.Equal(Enumerable.Range(0, 11).Select(i => i.ToString()), Indices(r));
        Assert.Equal(("0", "39560"), Spacers(r));

        // The before spacer shows 1200px: floor(1200 / 40) - 3 = 27 rows go into it.
        Report(r, "spacer|before|1200|440|200|0");
        Assert.Equal(Enumerable.Range(27, 11).Select(i => i.ToString()), Indices(r));
        Assert.Equal(("1080", "38480"), Spacers(r));

        // The after spacer shows 39000px: floor(39000 / 40) - 3 = 972 rows after the window, so 1000 - 972 - 11 = 17 before it.
        Report(r, "spacer|after|39000|440|200|0");
        Assert.Equal("17", Indices(r)[0]);
    }

    [Fact]
    public void A_visible_spacer_slides_the_window_by_at_least_one_row()
    {
        using var r = Render(() => new DnetVirtualize<int> { Items = Numbers(100), ItemContent = Row, ItemSize = 50f, OverscanCount = 2 }.Render());
        Report(r, "ready");
        Report(r, "spacer|before|500|0|100|0");
        Assert.Equal("8", Indices(r)[0]);
        Report(r, "spacer|before|500|300|100|0");
        Assert.Equal("7", Indices(r)[0]);
    }

    [Fact]
    public void MaxItemCount_caps_the_window_and_leaves_the_rest_as_unused_space()
    {
        using var r = Render(() => new DnetVirtualize<int> { Items = Numbers(1000), ItemContent = Row, ItemSize = 10f, OverscanCount = 1, MaxItemCount = 20 }.Render());
        Report(r, "ready");
        Report(r, "spacer|before|0|0|1000|2");
        // ceil(1000 / 10) + 2 = 102 rows wanted; MaxItemCount + 2 × OverscanCount = 22 rendered; 80 rows of blank space.
        Assert.Equal(22, r.FindAll(".row").Count);
        Assert.Equal("800", r.Find("dnet-virtualize").Children[^1].GetAttribute("data-dnet-virtualize-loop-breaker-transform"));
    }

    [Fact]
    public void Rendered_rows_are_measured_and_the_spacers_use_the_average_height()
    {
        using var r = Render(() => new DnetVirtualize<int> { Items = Numbers(300), ItemContent = Row, ItemSize = 40f, OverscanCount = 3 }.Render());
        Report(r, "ready");
        Report(r, "spacer|before|0|0|260|2");
        Assert.Equal(13, r.FindAll(".row").Count);
        // 13 rows measured 481.5px together: 37.03846px each, so ceil(260 / 37.03846) + 2 × 3 = 14 rows, and 286 after them.
        // The rows already loaded start at the window's start, so ASP.NET Core skips that one redundant query: the new row is a
        // placeholder until the next measurement.
        Report(r, "spacer|before|0|481.5|260|2");
        Assert.Equal(13, r.FindAll(".row").Count);
        Assert.Equal(2 + 14, r.Find("dnet-virtualize").Children.Count);
        Assert.Equal(("0", (286 * (481.5f / 13)).ToString(System.Globalization.CultureInfo.InvariantCulture)), Spacers(r));
    }

    [Fact]
    public void An_items_provider_shows_placeholders_while_it_loads_and_cancels_superseded_requests() => SingleThread.Run(async () =>
    {
        var requests = new List<ItemsProviderRequest>();
        var pending = new List<TaskCompletionSource<ItemsProviderResult<int>>>();
        ValueTask<ItemsProviderResult<int>> Provider(ItemsProviderRequest request)
        {
            requests.Add(request);
            var completion = new TaskCompletionSource<ItemsProviderResult<int>>();
            pending.Add(completion);
            return new ValueTask<ItemsProviderResult<int>>(completion.Task);
        }

        using var r = Render(() => new DnetVirtualize<int>
        {
            ItemsProvider = Provider, ItemContent = Row, ItemSize = 50f, OverscanCount = 1,
            Placeholder = p => Div(Class("placeholder"), "Loading " + p.Index),
        }.Render());
        // As in ASP.NET Core, the provider is first asked once the browser reports the viewport.
        Assert.Empty(requests);
        Report(r, "ready");
        Report(r, "spacer|before|0|0|100|2");
        Assert.Equal((0, 4), (requests.Single().StartIndex, requests.Single().Count));
        Assert.Empty(r.FindAll(".placeholder"));
        pending[0].SetResult(new ItemsProviderResult<int>(Enumerable.Range(0, 4), 500));
        await Task.Yield();
        Scheduler.Flush();
        Assert.Equal(["0", "1", "2", "3"], Indices(r));

        // floor(1000 / 50) - 1 = 19 rows go into the before spacer; their placeholders show while the provider loads them.
        Report(r, "spacer|before|1000|200|100|0");
        Assert.Equal((19, 4), (requests[^1].StartIndex, requests[^1].Count));
        Assert.Empty(r.FindAll(".row"));
        Assert.Equal(["Loading 19", "Loading 20", "Loading 21", "Loading 22"], r.FindAll(".placeholder").Select(p => p.Text).ToArray());

        // A newer request cancels the one in flight, whose late result is ignored.
        Report(r, "spacer|before|2000|0|100|0");
        Assert.True(requests[^2].CancellationToken.IsCancellationRequested);
        Assert.Equal((39, 4), (requests[^1].StartIndex, requests[^1].Count));
        pending[^2].SetResult(new ItemsProviderResult<int>(Enumerable.Range(19, 4), 500));
        await Task.Yield();
        Scheduler.Flush();
        Assert.Empty(r.FindAll(".row"));
        pending[^1].SetResult(new ItemsProviderResult<int>(Enumerable.Range(39, 4), 500));
        await Task.Yield();
        Scheduler.Flush();
        Assert.Equal(["39", "40", "41", "42"], Indices(r));
        Assert.Empty(r.FindAll(".placeholder"));
    });

    [Fact]
    public void Replaced_items_refresh_the_list_and_an_empty_list_shows_the_empty_content()
    {
        var items = new Signal<List<int>>(Numbers(3));
        using var r = Render(() => new DnetVirtualize<int>
        {
            Items = new(() => items.Value), ItemContent = Row, EmptyContent = () => P(Class("empty"), "Nothing"),
        }.Render());
        Report(r, "ready");
        Report(r, "spacer|before|0|0|500|2");
        Assert.Equal(["0", "1", "2"], Indices(r));
        items.Value = [7, 8];
        Scheduler.Flush();
        Assert.Equal(["7", "8"], Indices(r));
        Assert.Empty(r.FindAll(".empty"));
        items.Value = [];
        Scheduler.Flush();
        Assert.Empty(r.FindAll(".row"));
        Assert.Equal("Nothing", r.Find("dnet-virtualize .empty").Text);
    }

    [Fact]
    public void Rows_are_kept_while_their_index_stays_in_the_window()
    {
        var built = 0;
        using var r = Render(() => new DnetVirtualize<int>
        {
            Items = Numbers(100), ItemSize = 50f, OverscanCount = 0,
            ItemContent = i => { built++; return Row(i); },
        }.Render());
        Report(r, "ready");
        Report(r, "spacer|before|0|0|200|2");
        Assert.Equal(4, built);
        Report(r, "spacer|before|100|0|200|0");
        Assert.Equal(["2", "3", "4", "5"], Indices(r));
        Assert.Equal(6, built);
    }

    [Fact]
    public void The_spacer_element_and_a_table_body()
    {
        using var r = Render(() => El("table", El("tbody", new DnetVirtualize<int> { Items = Numbers(10), SpacerElement = "tr", ItemContent = i => El("tr", Class("row"), Attr("data-index", i.ToString())) })));
        Assert.Equal(["tr", "tr"], r.Find("tbody dnet-virtualize").Children.Select(c => c.Tag).ToArray());
    }

    [Fact]
    public void Parameters_are_validated_as_in_ASP_NET_Core()
    {
        Assert.Throws<InvalidOperationException>(() => Render(() => new DnetVirtualize<int> { ItemContent = Row }.Render()).Dispose());
        Assert.Throws<InvalidOperationException>(() => Render(() => new DnetVirtualize<int>
        {
            Items = Numbers(1), ItemsProvider = _ => new ValueTask<ItemsProviderResult<int>>(new ItemsProviderResult<int>([], 0)), ItemContent = Row,
        }.Render()).Dispose());
        Assert.Throws<InvalidOperationException>(() => Render(() => new DnetVirtualize<int> { Items = Numbers(1), ItemSize = 0f, ItemContent = Row }.Render()).Dispose());
    }

    [Fact]
    public void ScrollToItemAsync_needs_the_browser_then_moves_the_window_and_aligns_the_item() => SingleThread.Run(async () =>
    {
        DnetVirtualize<int> virtualize = null!;
        using var r = Render(() => (virtualize = new DnetVirtualize<int> { Items = Numbers(1000), ItemContent = Row, ItemSize = 50f, OverscanCount = 2 }).Render());
        Assert.Throws<InvalidOperationException>(() => { _ = virtualize.ScrollToItemAsync(10); });

        Report(r, "ready");
        Report(r, "spacer|before|0|0|200|2");
        Assert.Equal("0", Indices(r)[0]);
        var scroll = virtualize.ScrollToItemAsync(500);
        Scheduler.Flush();
        // The window moves to contain the item (OverscanCount rows before it), then waits for the render and the alignment.
        Assert.Equal("498", Indices(r)[0]);
        Assert.False(scroll.IsCompleted);
        Report(r, "rendered|1");
        await Task.Yield();
        Report(r, "aligned|1|0");
        await scroll;
        Assert.True(scroll.IsCompletedSuccessfully);

        var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => virtualize.ScrollToItemAsync(5, cancelled.Token));
    });

    [Fact]
    public void An_initial_item_index_opens_the_window_at_that_item()
    {
        using var r = Render(() => new DnetVirtualize<int> { Items = Numbers(1000), ItemContent = Row, ItemSize = 50f, OverscanCount = 3, InitialItemIndex = 300 }.Render());
        Assert.Equal("297", Indices(r)[0]);
        Assert.Equal(7, r.FindAll(".row").Count);
    }

    [Fact]
    public void An_unknown_or_late_message_is_ignored_after_disposal()
    {
        var shown = new Signal<bool>(true);
        using var r = Render(() => Div(When(() => shown.Value, () => new DnetVirtualize<int> { Items = Numbers(10), ItemContent = Row }.Render())));
        var host = r.Find("dnet-virtualize");
        r.Dispatch(host, new DomEvent("change", value: "something|else"));
        shown.Value = false;
        Scheduler.Flush();
        Assert.Empty(r.FindAll("dnet-virtualize"));
    }
}
