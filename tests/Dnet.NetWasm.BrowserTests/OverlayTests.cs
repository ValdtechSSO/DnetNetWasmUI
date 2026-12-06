using System.Text.Json;

namespace Dnet.NetWasm.BrowserTests;

/// <summary>Phase 4 overlays against the AOT showcase: dialog, toast, tooltip, connected and floating panels.</summary>
public sealed class OverlayTests
{
    private const string Box = "e => { const r = e.getBoundingClientRect(); return [r.left, r.top, r.right, r.bottom]; }";

    private static async Task<double[]> BoxOf(ILocator locator) => await locator.EvaluateAsync<double[]>(Box);

    private static Task<string?> ActiveId(IPage page) => page.EvaluateAsync<string?>("document.activeElement?.id || null");

    private static Task<bool> FocusInsidePane(IPage page) => page.EvaluateAsync<bool>("!!document.activeElement?.closest('.cdk-overlay-pane')");

    // Opens a DnetSelect and chooses the option with that text.
    internal static async Task Choose(IPage page, ILocator select, string option)
    {
        await select.ClickAsync();
        var item = page.Locator(".cdk-overlay-pane[role=listbox] .dnet-select-list-item", new() { HasTextRegex = new System.Text.RegularExpressions.Regex("^\\s*" + System.Text.RegularExpressions.Regex.Escape(option) + "\\s*$") });
        await item.ClickAsync();
        await Assertions.Expect(page.Locator(".cdk-overlay-pane[role=listbox]")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Dialog_traps_focus_blocks_scroll_closes_on_escape_and_restores_focus()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Dialog", lang: "en");
        var page = s.Page;
        var pane = page.Locator(".cdk-overlay-pane[role=dialog]");

        // Opened from the keyboard: focus returns to the opener (WebKit does not focus buttons on click).
        await page.FocusAsync("#dialog-open");
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(pane).ToBeVisibleAsync();
        await Assertions.Expect(pane).ToHaveAttributeAsync("aria-modal", "true");
        await Assertions.Expect(page.Locator(".dnet-dialog-title")).ToHaveTextAsync("Edit profile");
        await Assertions.Expect(page.Locator("#showcase-profile-name")).ToBeFocusedAsync();   // InitialFocusSelector
        Assert.Equal("hidden", await page.EvaluateAsync<string>("getComputedStyle(document.documentElement).overflow"));

        // Tab and Shift+Tab stay inside the dialog.
        for (var i = 0; i < 7; i++)
        {
            await page.Keyboard.PressAsync("Tab");
            Assert.True(await FocusInsidePane(page), $"Tab {i + 1} left the dialog: {await ActiveId(page)}");
        }

        await page.FocusAsync("#showcase-profile-name");
        await page.Keyboard.PressAsync("Shift+Tab");
        Assert.True(await FocusInsidePane(page));
        Assert.Equal("showcase-profile-save", await ActiveId(page));

        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(pane).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("#dialog-open")).ToBeFocusedAsync();
        await Assertions.Expect(page.Locator("#dialog-result")).ToContainTextAsync("Editor dismissed · no changes saved");
        Assert.Equal("visible", await page.EvaluateAsync<string>("getComputedStyle(document.documentElement).overflow"));
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Dialog_backdrop_close_icon_validation_and_save()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Dialog", lang: "en");
        var page = s.Page;
        var pane = page.Locator(".cdk-overlay-pane[role=dialog]");

        await page.ClickAsync("#dialog-open");
        await page.Locator(".cdk-overlay-dark-backdrop").ClickAsync(new() { Position = new() { X = 5, Y = 5 } });
        await Assertions.Expect(pane).ToHaveCountAsync(0);

        // "Require an explicit action": the backdrop no longer closes it; the close icon does.
        await page.ClickAsync("label:has(#dialog-require-action)");
        await Assertions.Expect(page.Locator("#dialog-require-action")).ToBeCheckedAsync();
        await page.ClickAsync("#dialog-open");
        await page.Locator(".cdk-overlay-dark-backdrop").ClickAsync(new() { Position = new() { X = 5, Y = 5 } });
        await Assertions.Expect(pane).ToBeVisibleAsync();
        await page.ClickAsync(".dnet-dialog-icon-wrapper");
        await Assertions.Expect(pane).ToHaveCountAsync(0);

        await page.ClickAsync("#dialog-open");
        await page.FillAsync("#showcase-profile-name", "");
        await page.ClickAsync("#showcase-profile-save");
        await Assertions.Expect(page.Locator(".validation-message")).ToHaveTextAsync("Enter a full name.");
        await Assertions.Expect(page.Locator("#showcase-profile-name")).ToHaveAttributeAsync("aria-invalid", "true");
        await page.FillAsync("#showcase-profile-name", "Jo Lee");
        await page.ClickAsync("#showcase-profile-save");
        await Assertions.Expect(pane).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("#dialog-result")).ToContainTextAsync("Saved: Jo Lee · taylor.morgan@example.com");
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Toast_stack_shows_four_queues_the_fifth_and_actions_report_back()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Toast", lang: "en");
        var page = s.Page;
        var toasts = page.Locator(".dnet-toast");

        await page.ClickAsync("#toast-show-stack");
        await Assertions.Expect(toasts).ToHaveCountAsync(4);
        await Assertions.Expect(page.Locator(".dnet-toast-stack")).ToHaveAttributeAsync("data-position", "bottom-end");
        // Success and information are polite; warning and danger are announced assertively (as in Dnet.Blazor).
        await Assertions.Expect(page.Locator(".dnet-toast-region[aria-live=polite] .dnet-toast")).ToHaveCountAsync(2);
        await Assertions.Expect(page.Locator(".dnet-toast-region[aria-live=assertive] .dnet-toast[data-severity=warning]")).ToHaveCountAsync(1);
        await Assertions.Expect(page.Locator(".dnet-toast-region[aria-live=assertive] .dnet-toast[data-severity=error]")).ToHaveCountAsync(1);
        await Assertions.Expect(page.Locator("#toast-stack-result")).ToHaveTextAsync("Batch sent · four visible notifications and one queued");
        await Assertions.Expect(page.Locator(".dnet-toast__title", new() { HasText = "The next update" })).ToHaveCountAsync(0);

        // Dismissing one makes room for the queued notification.
        await toasts.First.Locator(".dnet-toast__close").ClickAsync();
        await Assertions.Expect(page.Locator(".dnet-toast__title", new() { HasText = "The next update" })).ToHaveCountAsync(1);
        await Assertions.Expect(toasts).ToHaveCountAsync(4);

        // Close the stack, then one notification with actions.
        var open = page.Locator(".dnet-toast[data-state=open] .dnet-toast__close");
        while (await open.CountAsync() > 0) await open.First.ClickAsync();
        await Assertions.Expect(toasts).ToHaveCountAsync(0);
        await Choose(page, page.Locator("#toast-basic .dnet-plain-select"), "Warning");
        await Assertions.Expect(page.Locator(".toast-message-preview strong")).ToHaveTextAsync("Storage is almost full");
        await page.ClickAsync("#toast-show");
        await Assertions.Expect(page.Locator("#toast-action-result")).ToHaveTextAsync("Warning notification opened · choose Review files");
        var toast = page.Locator(".dnet-toast[data-severity=warning]");
        await Assertions.Expect(toast.Locator(".dnet-toast__action")).ToHaveCountAsync(2);
        await toast.Locator(".dnet-toast__action", new() { HasText = "Review files" }).ClickAsync();
        await Assertions.Expect(page.Locator("#toast-action-result")).ToHaveTextAsync("Action completed: Review files");
        await Assertions.Expect(toasts).ToHaveCountAsync(0);
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Tooltips_follow_hover_and_focus_without_taking_focus()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Tooltip", lang: "en");
        var page = s.Page;
        var tooltip = page.Locator(".dnet-tooltip");

        await page.HoverAsync("#tooltip-basic-trigger");
        await Assertions.Expect(tooltip).ToHaveTextAsync("Helpful context, right where you need it.");
        var id = await tooltip.GetAttributeAsync("id");
        await Assertions.Expect(page.Locator("#tooltip-basic-trigger")).ToHaveAttributeAsync("aria-describedby", id!);
        Assert.False(await FocusInsidePane(page));

        // The arrow class names the side the tooltip actually sits on.
        var trigger = await BoxOf(page.Locator("#tooltip-basic-trigger"));
        var pane = await BoxOf(page.Locator(".cdk-overlay-pane.dnet-tooltip-panel"));
        var side = await page.Locator(".cdk-overlay-pane.dnet-tooltip-panel").GetAttributeAsync("class");
        if (pane[2] <= trigger[0] + 0.5) Assert.Contains("dnet-tooltip-left", side);
        else if (pane[0] >= trigger[2] - 0.5) Assert.Contains("dnet-tooltip-right", side);
        else Assert.Fail($"tooltip overlaps its trigger: {string.Join(",", pane)} vs {string.Join(",", trigger)}");

        await page.Mouse.MoveAsync(5, 5);
        await Assertions.Expect(tooltip).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("#tooltip-basic-trigger")).Not.ToHaveAttributeAsync("aria-describedby", id!);

        // Keyboard: the delayed hint appears after its pause, focus stays on the trigger, Escape hides it.
        await page.FocusAsync("#tooltip-delay-trigger");
        await page.WaitForTimeoutAsync(200);
        await Assertions.Expect(tooltip).ToHaveCountAsync(0);
        await Assertions.Expect(tooltip).ToHaveTextAsync("A little patience reveals this extra detail.");
        await Assertions.Expect(page.Locator("#tooltip-delay-trigger")).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(tooltip).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator("#tooltip-delay-trigger")).ToBeFocusedAsync();

        await page.HoverAsync("#tooltip-component-trigger");
        await Assertions.Expect(page.Locator(".dnet-tooltip .tooltip-person strong")).ToHaveTextAsync("Taylor Morgan");
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Connected_panel_opens_at_its_trigger_flips_above_and_applies_the_filter()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/ConnectedPanel", lang: "en");
        var page = s.Page;
        var pane = page.Locator(".cdk-overlay-pane:has(.dnet-connected-panel-container)");
        var trigger = page.Locator("#connected-panel-trigger");

        await trigger.ClickAsync();
        await Assertions.Expect(pane).ToBeVisibleAsync();
        await Assertions.Expect(trigger).ToHaveAttributeAsync("aria-expanded", "true");
        await Assertions.Expect(page.Locator(".cdk-overlay-transparent-backdrop")).ToHaveCountAsync(1);
        var icon = await BoxOf(page.Locator("#connected-panel-trigger svg"));
        var box = await BoxOf(pane);
        Assert.Equal(icon[0], box[0], tolerance: 1.5);   // start-aligned with the icon it is anchored to
        Assert.Equal(icon[3], box[1], tolerance: 1.5);   // directly below it

        await page.Locator(".cdk-overlay-transparent-backdrop").ClickAsync(new() { Position = new() { X = 5, Y = 5 } });
        await Assertions.Expect(pane).ToHaveCountAsync(0);
        await Assertions.Expect(trigger).ToHaveAttributeAsync("aria-expanded", "false");

        // In a shorter window there is no room below, so it opens above the trigger instead.
        await page.SetViewportSizeAsync(1280, 620);
        await trigger.ClickAsync();
        await Assertions.Expect(pane).ToBeVisibleAsync();
        icon = await BoxOf(page.Locator("#connected-panel-trigger svg"));
        box = await BoxOf(pane);
        Assert.Equal(icon[1], box[3], tolerance: 1.5);
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(pane).ToHaveCountAsync(0);
        await page.SetViewportSizeAsync(1280, 900);

        // The team select opens its own panel over the connected panel (two overlays at once).
        await trigger.ClickAsync();
        await page.Locator(".contact-filter .dnet-plain-select").ClickAsync();
        await Assertions.Expect(page.Locator(".cdk-overlay-pane")).ToHaveCountAsync(2);
        await page.Locator(".cdk-overlay-pane[role=listbox] .dnet-select-list-item", new() { HasText = "Design" }).ClickAsync();
        await Assertions.Expect(page.Locator(".cdk-overlay-pane")).ToHaveCountAsync(1);
        await Assertions.Expect(page.Locator(".contact-filter .dnet-plain-select-value-text")).ToHaveTextAsync("Design");
        await page.ClickAsync("#connected-panel-apply");
        await Assertions.Expect(pane).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator(".connected-contact")).ToHaveCountAsync(1);
        await Assertions.Expect(page.Locator("#connected-panel-result")).ToContainTextAsync("Showing the Design team");
        await Assertions.Expect(page.Locator("#connected-panel-reset")).ToBeEnabledAsync();
        await page.ClickAsync("#connected-panel-reset");
        await Assertions.Expect(page.Locator(".connected-contact")).ToHaveCountAsync(3);
        await Assertions.Expect(page.Locator("#connected-panel-reset")).ToBeDisabledAsync();
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Floating_panel_docks_to_each_edge_and_returns_the_result()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/FloatingPanel", lang: "en");
        var page = s.Page;
        var pane = page.Locator(".cdk-overlay-pane:has(.dnet-floating-panel-container)");

        foreach (var position in new[] { "Right", "Left", "Top", "Bottom" })
        {
            await Choose(page, page.Locator("#floating-panel-basic .dnet-plain-select"), position);
            await page.ClickAsync("#floating-panel-open");
            await Assertions.Expect(pane).ToBeVisibleAsync();
            await Assertions.Expect(pane).ToHaveAttributeAsync("role", "dialog");
            await Assertions.Expect(pane).ToHaveAttributeAsync("aria-labelledby", "showcase-profile-heading");
            await Assertions.Expect(page.Locator("#showcase-profile-name")).ToBeFocusedAsync();
            var view = await BoxOf(page.Locator(".cdk-overlay-container"));
            var box = await BoxOf(pane);
            switch (position)
            {
                case "Right":
                    Assert.Equal(view[2] - 16, box[2], tolerance: 1.5);
                    Assert.Equal(440, box[2] - box[0], tolerance: 1.5);
                    break;
                case "Left":
                    Assert.Equal(view[0] + 16, box[0], tolerance: 1.5);
                    break;
                case "Top":
                    Assert.Equal(view[1] + 16, box[1], tolerance: 1.5);
                    Assert.Equal((view[0] + view[2]) / 2, (box[0] + box[2]) / 2, tolerance: 1.5);
                    break;
                default:
                    Assert.Equal(view[3] - 16, box[3], tolerance: 1.5);
                    break;
            }

            await page.ClickAsync("#showcase-profile-cancel");
            await Assertions.Expect(pane).ToHaveCountAsync(0);
            await Assertions.Expect(page.Locator("#floating-panel-result")).ToContainTextAsync("Panel dismissed · no changes saved");
        }

        await page.ClickAsync("#floating-panel-open");
        await page.ClickAsync("#showcase-profile-save");
        await Assertions.Expect(page.Locator("#floating-panel-result")).ToContainTextAsync("Saved: Taylor Morgan · taylor.morgan@example.com");
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Stacked_overlays_order_by_opening_and_escape_closes_only_the_top_one()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Dialog", lang: "en");
        var page = s.Page;

        // Toasts from another page stay while the user navigates; a dialog opened afterwards sits above them.
        await s.GotoAsync("/Toast", lang: "en");
        await page.ClickAsync("#toast-show-stack");
        await Assertions.Expect(page.Locator(".dnet-toast")).ToHaveCountAsync(4);
        await page.ClickAsync("a[href='/Dialog']");
        await page.ClickAsync("#dialog-open");
        var dialogHost = page.Locator(".cdk-overlay-container > div:has(.dnet-dialog-container)");
        var toastHost = page.Locator(".cdk-overlay-container > div:has(.dnet-toast-stack)");
        var dialogZ = int.Parse(await dialogHost.EvaluateAsync<string>("e => getComputedStyle(e).zIndex"));
        var toastZ = int.Parse(await toastHost.EvaluateAsync<string>("e => getComputedStyle(e).zIndex"));
        Assert.True(dialogZ > toastZ, $"dialog {dialogZ} should be above toasts {toastZ}");

        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator(".dnet-dialog-container")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Locator(".dnet-toast")).ToHaveCountAsync(4);
        Assert.Empty(s.AppErrors);
    }

    // Phase 4 gate. Per overlay: one warm-up cycle, 100 cycles, then 100 more. The document must hold exactly
    // the nodes it held after the warm-up, the event-listener count must not grow, and the second hundred must
    // not add a single live node (Chromium's DevTools Performance metrics after forced GCs; the first hundred
    // may fill bounded caches, which the second hundred would expose if they kept growing).
    [Fact]
    public async Task One_hundred_open_close_cycles_leave_no_nodes_or_listeners_behind()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Dialog", lang: "en", browserName: "chromium");
        var page = s.Page;
        var cdp = await page.Context.NewCDPSessionAsync(page);
        await cdp.SendAsync("Performance.enable");

        async Task<(double Nodes, double Listeners, int Attached)> Measure()
        {
            await cdp.SendAsync("HeapProfiler.collectGarbage");
            await cdp.SendAsync("HeapProfiler.collectGarbage");
            var metrics = (await cdp.SendAsync("Performance.getMetrics"))!.Value.GetProperty("metrics");
            double nodes = 0, listeners = 0;
            foreach (var metric in metrics.EnumerateArray())
            {
                var name = metric.GetProperty("name").GetString();
                if (name == "Nodes") nodes = metric.GetProperty("value").GetDouble();
                if (name == "JSEventListeners") listeners = metric.GetProperty("value").GetDouble();
            }

            var attached = await page.EvaluateAsync<int>("(() => { let n = 0; const w = document.createTreeWalker(document, NodeFilter.SHOW_ALL); while (w.nextNode()) n++; return n; })()");
            return (nodes, listeners, attached);
        }

        async Task Cycles(Func<Task> once, int count)
        {
            for (var i = 0; i < count; i++) await once();
        }

        var report = new List<string>();
        async Task Check(string name, Func<Task> once)
        {
            await once();
            var warm = await Measure();
            await Cycles(once, 100);
            var first = await Measure();
            await Cycles(once, 100);
            var second = await Measure();
            report.Add($"{name}: attached {warm.Attached} → {first.Attached} → {second.Attached}; live nodes {warm.Nodes} → {first.Nodes} → {second.Nodes}; " +
                $"listeners {warm.Listeners} → {first.Listeners} → {second.Listeners}");
            var text = string.Join("\n", report);
            Assert.True(first.Attached == warm.Attached && second.Attached == warm.Attached, text);
            Assert.True(first.Listeners <= warm.Listeners && second.Listeners <= warm.Listeners, text);
            Assert.True(second.Nodes <= first.Nodes, text);
        }

        await Check("dialog", async () =>
        {
            await page.ClickAsync("#dialog-open");
            await page.Locator(".dnet-dialog-container").WaitForAsync();
            await page.Keyboard.PressAsync("Escape");
            await page.Locator(".cdk-overlay-pane").WaitForAsync(new() { State = WaitForSelectorState.Detached });
        });

        await s.GotoAsync("/ConnectedPanel", lang: "en");
        await Check("connected panel", async () =>
        {
            await page.ClickAsync("#connected-panel-trigger");
            await page.Locator(".dnet-connected-panel-container").WaitForAsync();
            await page.Keyboard.PressAsync("Escape");
            await page.Locator(".cdk-overlay-pane").WaitForAsync(new() { State = WaitForSelectorState.Detached });
        });

        await s.GotoAsync("/Tooltip", lang: "en");
        await Check("tooltip", async () =>
        {
            await page.HoverAsync("#tooltip-basic-trigger");
            await page.Locator(".dnet-tooltip").WaitForAsync();
            await page.Mouse.MoveAsync(5, 5);
            await page.Locator(".cdk-overlay-pane").WaitForAsync(new() { State = WaitForSelectorState.Detached });
        });

        await s.GotoAsync("/FloatingPanel", lang: "en");
        await Check("floating panel", async () =>
        {
            await page.ClickAsync("#floating-panel-open");
            await page.Locator(".dnet-floating-panel-container").WaitForAsync();
            await page.Keyboard.PressAsync("Escape");
            await page.Locator(".cdk-overlay-pane").WaitForAsync(new() { State = WaitForSelectorState.Detached });
        });

        await File.WriteAllTextAsync(Path.Combine(ArtifactsDir(), "overlay-cycles.txt"), string.Join("\n", report) + "\n");
        Assert.Empty(s.AppErrors);
    }

    private static string ArtifactsDir()
    {
        var dir = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/e2e");
        Directory.CreateDirectory(dir);
        return dir;
    }
}
