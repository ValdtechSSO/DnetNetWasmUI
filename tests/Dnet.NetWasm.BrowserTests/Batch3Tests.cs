using System.Text.RegularExpressions;

namespace Dnet.NetWasm.BrowserTests;

/// <summary>Interactions of the second part of batch 3 against the AOT showcase.</summary>
public sealed class Batch3Tests
{
    private static Regex Has(string cls) => new("(^| )" + Regex.Escape(cls) + "( |$)");

    [Fact]
    public async Task Chips_select_with_mouse_and_keyboard_and_remove_people()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Chips", lang: "en");
        var topics = s.Page.Locator("#chips-topics .dnet-chip");

        await topics.Nth(0).ClickAsync();
        await topics.Nth(2).FocusAsync();
        await s.Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(topics.Nth(0)).ToHaveAttributeAsync("aria-pressed", "true");
        await Assertions.Expect(topics.Nth(2)).ToHaveAttributeAsync("aria-pressed", "true");
        await Assertions.Expect(s.Page.Locator("#chips-topics-value")).ToContainTextAsync("2 selected");
        await s.Page.ClickAsync("#chips-clear-topics");
        await Assertions.Expect(topics.Nth(0)).ToHaveAttributeAsync("aria-pressed", "false");

        var priorities = s.Page.Locator("#chips-priority .dnet-chip");
        await priorities.Nth(0).ClickAsync();
        await priorities.Nth(2).ClickAsync();
        await Assertions.Expect(priorities.Nth(0)).ToHaveAttributeAsync("aria-pressed", "false");
        await Assertions.Expect(s.Page.Locator("#chips-priority-value")).ToHaveTextAsync("Priority: High");

        await s.Page.Locator("#chips-people .dnet-chip-remove").First.ClickAsync();
        await Assertions.Expect(s.Page.Locator("#chips-people .dnet-chip")).ToHaveCountAsync(2);
        await Assertions.Expect(s.Page.Locator("#chips-people-action")).ToContainTextAsync("Taylor Morgan");
        await s.Page.ClickAsync("#chips-restore-team");
        await Assertions.Expect(s.Page.Locator("#chips-people .dnet-chip")).ToHaveCountAsync(3);
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Spoiler_custom_element_measures_overflow_and_makes_hidden_controls_inert()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Spoiler", lang: "en");

        await Assertions.Expect(s.Page.Locator("#spoiler-basic")).ToHaveAttributeAsync("data-overflow", "true");
        await Assertions.Expect(s.Page.Locator("#spoiler-short")).ToHaveAttributeAsync("data-overflow", "false");
        await Assertions.Expect(s.Page.Locator("#spoiler-short .dnet-spoiler-toggle")).ToBeHiddenAsync();
        await Assertions.Expect(s.Page.Locator("#spoiler-hidden-link")).ToHaveJSPropertyAsync("inert", true);

        var basic = s.Page.Locator("#spoiler-basic .dnet-spoiler-viewport");
        var collapsed = (await basic.BoundingBoxAsync())!.Height;
        await s.Page.ClickAsync("#spoiler-basic .dnet-spoiler-toggle");
        await Assertions.Expect(s.Page.Locator("#spoiler-basic")).ToHaveAttributeAsync("data-expanded", "true");
        await s.Page.WaitForTimeoutAsync(400);
        Assert.True((await basic.BoundingBoxAsync())!.Height > collapsed);

        await s.Page.ClickAsync("#spoiler-external-toggle");
        await Assertions.Expect(s.Page.Locator("#spoiler-controlled")).ToHaveAttributeAsync("data-expanded", "true");
        await Assertions.Expect(s.Page.Locator("#spoiler-hidden-link")).ToHaveJSPropertyAsync("inert", false);
        await Assertions.Expect(s.Page.Locator("#spoiler-original-inert")).ToHaveJSPropertyAsync("inert", true);
        await s.Page.FillAsync("#spoiler-note", "Recordar");
        await s.Page.ClickAsync("#spoiler-controlled .dnet-spoiler-toggle");
        await Assertions.Expect(s.Page.Locator("#spoiler-controlled-state")).ToContainTextAsync("collapsed");
        await Assertions.Expect(s.Page.Locator("#spoiler-note")).ToHaveValueAsync("Recordar");

        await s.Page.ClickAsync("#spoiler-change-content");
        await Assertions.Expect(s.Page.Locator("#spoiler-dynamic")).ToHaveAttributeAsync("data-overflow", "true");
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Timeline_advances_the_order_status()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Timeline", lang: "en");
        await Assertions.Expect(s.Page.Locator("#timeline-preparing")).ToHaveAttributeAsync("aria-current", "step");
        await Assertions.Expect(s.Page.Locator("#timeline-default")).ToHaveAttributeAsync("role", "list");

        await s.Page.ClickAsync("#timeline-advance");
        await Assertions.Expect(s.Page.Locator("#timeline-shipping")).ToHaveAttributeAsync("aria-current", "step");
        await Assertions.Expect(s.Page.Locator("#timeline-preparing")).ToHaveClassAsync(Has("dnet-timeline-item-completed"));
        await Assertions.Expect(s.Page.Locator("#timeline-shipping time.dnet-timeline-timestamp")).ToHaveAttributeAsync("datetime", "2026-10-16T15:30:00+02:00");
        await s.Page.ClickAsync("#timeline-reset");
        await Assertions.Expect(s.Page.Locator("#timeline-shipping")).ToHaveClassAsync(Has("dnet-timeline-item-pending"));
        await Assertions.Expect(s.Page.Locator("#timeline-activity-ana")).ToHaveClassAsync(Has("dnet-timeline-item-custom-bullet"));
    }

    [Fact]
    public async Task Expansion_expands_all_and_single_mode_reopens()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Expansion", lang: "en");
        var faq = s.Page.Locator("#expansion-faq .dnet-expansion-panel-header");

        await s.Page.ClickAsync("#expansion-expand-all");
        for (var i = 0; i < 4; i++) await Assertions.Expect(faq.Nth(i)).ToHaveAttributeAsync("aria-expanded", "true");
        await Assertions.Expect(s.Page.Locator("#expansion-faq-value")).ToHaveTextAsync("All four answers are expanded.");
        await s.Page.ClickAsync("#expansion-collapse-all");
        await Assertions.Expect(s.Page.Locator("#expansion-faq .dnet-expansion-panel-content").First).ToBeHiddenAsync();

        var single = s.Page.Locator("#expansion-single .dnet-expansion-panel-header");
        await single.Nth(0).ClickAsync();
        await single.Nth(1).ClickAsync();
        await Assertions.Expect(single.Nth(0)).ToHaveAttributeAsync("aria-expanded", "false");
        await single.Nth(1).ClickAsync();
        await single.Nth(1).ClickAsync();
        // Dnet.Blazor 6.2.1 cannot reopen the last panel in single mode (blockers.md B-07); the port can.
        await Assertions.Expect(single.Nth(1)).ToHaveAttributeAsync("aria-expanded", "true");
        Assert.True(await single.Nth(2).IsDisabledAsync());
    }

    [Fact]
    public async Task Tabs_select_by_click_and_keyboard_and_scroll_the_header()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Tabs", lang: "en");
        await Assertions.Expect(s.Page.Locator(".mat-tab-header")).ToHaveClassAsync(Has("mat-tab-header-pagination-controls-enabled"));

        await s.Page.ClickAsync("#dnet-tab-2");
        await Assertions.Expect(s.Page.Locator("#dnet-tab-2")).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(s.Page.Locator("#tabs-current-label")).ToContainTextAsync("Activity");
        await s.Page.Keyboard.PressAsync("ArrowRight");   // Billing (3) is disabled
        await Assertions.Expect(s.Page.Locator("#dnet-tab-4")).ToBeFocusedAsync();
        await Assertions.Expect(s.Page.Locator(".mat-tab-body-wrapper")).ToHaveAttributeAsync("id", "dnet-tab-panel-4");
        await s.Page.Keyboard.PressAsync("End");
        await Assertions.Expect(s.Page.Locator("#dnet-tab-18")).ToHaveAttributeAsync("aria-selected", "true");
        var transform = await s.Page.Locator(".mat-tab-list").GetAttributeAsync("style");
        Assert.NotEqual("transform: translateX(0px)", transform);

        await s.Page.ClickAsync("#dnet-tab-3", new() { Force = true });
        await Assertions.Expect(s.Page.Locator("#dnet-tab-3")).ToHaveAttributeAsync("aria-selected", "false");
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task PillTabs_keyboard_from_the_custom_element_and_shared_selection()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/PillTabs", lang: "en");
        var reference = s.Page.Locator("#pill-tabs-reference .dnet-pill-tabs-tab");
        var synced = s.Page.Locator("#pill-tabs-synchronized .dnet-pill-tabs-tab");

        await Assertions.Expect(reference.Nth(0)).ToHaveAttributeAsync("aria-selected", "true");
        await reference.Nth(0).FocusAsync();
        await s.Page.Keyboard.PressAsync("ArrowRight");   // handled by dnet-pill-tabs.js: focus + native click
        await Assertions.Expect(reference.Nth(1)).ToHaveAttributeAsync("aria-selected", "true");
        await Assertions.Expect(synced.Nth(1)).ToHaveAttributeAsync("aria-pressed", "true");

        await s.Page.ClickAsync("#pill-tabs-select-all");
        await Assertions.Expect(reference.Nth(2)).ToHaveAttributeAsync("aria-selected", "true");
        await s.Page.ClickAsync("#pill-tabs-approve-RQ-1042");
        await Assertions.Expect(s.Page.Locator("#pill-tabs-pending-total")).ToHaveTextAsync("0");
        await Assertions.Expect(reference.Nth(0).Locator(".dnet-pill-tabs-count")).ToHaveTextAsync("0");
        await s.Page.ClickAsync("#pill-tabs-add-pending");
        await Assertions.Expect(s.Page.Locator("#pill-tabs-all-total")).ToHaveTextAsync("4");

        var settings = s.Page.Locator("#pill-tabs-settings .dnet-pill-tabs-tab");
        Assert.True(await settings.Nth(2).IsDisabledAsync());
        await settings.Nth(3).ClickAsync();
        await Assertions.Expect(s.Page.Locator("#pill-tabs-setting-value")).ToHaveTextAsync("History");
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task PillTabs_render_every_change_of_their_items()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/PillTabs", lang: "en");
        var settings = s.Page.Locator("#pill-tabs-settings .dnet-pill-tabs-label");
        var reference = s.Page.Locator("#pill-tabs-reference .dnet-pill-tabs-tab");
        await Assertions.Expect(settings).ToHaveTextAsync(["General", "Notifications", "Restricted", "History"]);

        // The settings tabs read one signal (the language) once, so each switch is one change of their items: the tabs lost
        // every second one while a Selector watched the selected index (blockers.md B-20).
        string[] spanish = ["General", "Notificaciones", "Restringido", "Historial"], english = ["General", "Notifications", "Restricted", "History"];
        foreach (var language in new[] { "es", "en", "es", "en" })
        {
            await HeaderPreferences.SelectAsync(s.Page, "language", language);
            await Assertions.Expect(settings).ToHaveTextAsync(language == "es" ? spanish : english);
            await Assertions.Expect(reference.Nth(0).Locator(".dnet-pill-tabs-label")).ToHaveTextAsync(language == "es" ? "Pendientes" : "Pending");
        }

        // Counts: every added request reaches the three tab lists that show them.
        for (var added = 1; added <= 3; added++)
        {
            await s.Page.ClickAsync("#pill-tabs-add-pending");
            foreach (var id in new[] { "pill-tabs-reference", "pill-tabs-synchronized", "pill-tabs-overflow", "pill-tabs-rtl" })
                await Assertions.Expect(s.Page.Locator($"#{id} .dnet-pill-tabs-count")).ToHaveTextAsync([(1 + added).ToString(), "2", (3 + added).ToString()]);
        }

        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Checkbox_and_radio_follow_labels_and_keyboard()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Checkbox", lang: "en");
        await Assertions.Expect(s.Page.Locator("#checkbox-count")).ToContainTextAsync("2");
        await s.Page.ClickAsync("label:has(#checkbox-research)");
        await Assertions.Expect(s.Page.Locator("#checkbox-count")).ToContainTextAsync("3");
        await s.Page.FocusAsync("#checkbox-product");
        await s.Page.Keyboard.PressAsync("Space");
        await Assertions.Expect(s.Page.Locator("#checkbox-count")).ToContainTextAsync("2");
        Assert.True(await s.Page.Locator("#checkbox-security").IsDisabledAsync());

        await s.GotoAsync("/RadioButton", lang: "en");
        Assert.True(await s.Page.Locator("#radio-standard").IsCheckedAsync());
        await s.Page.ClickAsync("label:has(#radio-express)");
        Assert.True(await s.Page.Locator("#radio-express").IsCheckedAsync());
        await Assertions.Expect(s.Page.Locator("#radio-selected")).ToContainTextAsync("Express");
        await s.Page.Keyboard.PressAsync("ArrowUp");   // native radio-group keyboard
        await Assertions.Expect(s.Page.Locator("#radio-selected")).ToContainTextAsync("Standard");
        Assert.Equal(await s.Page.Locator("#radio-standard").GetAttributeAsync("name"), await s.Page.Locator("#radio-express").GetAttributeAsync("name"));
    }

    [Fact]
    public async Task Slider_keyboard_range_constraints_and_disabled_state()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Slider", lang: "en");
        var volume = s.Page.Locator("#slider-basic input");
        await volume.FocusAsync();
        await s.Page.Keyboard.PressAsync("ArrowRight");
        await Assertions.Expect(s.Page.Locator("#slider-basic output")).ToHaveTextAsync("36%");
        await Assertions.Expect(volume).ToHaveAttributeAsync("aria-valuetext", "36%");

        var start = s.Page.Locator("#slider-range .dnet-slider-input-start");
        await Assertions.Expect(start).ToHaveAttributeAsync("max", "380");
        await start.FocusAsync();
        await s.Page.Keyboard.PressAsync("End");   // the start thumb stops at the end thumb
        await Assertions.Expect(start).ToHaveValueAsync("380");
        await Assertions.Expect(s.Page.Locator("#slider-range .dnet-slider-input-end")).ToHaveAttributeAsync("min", "380");

        await Assertions.Expect(s.Page.Locator("#slider-discrete .dnet-slider-tick")).ToHaveCountAsync(11);
        await Assertions.Expect(s.Page.Locator("#slider-discrete .dnet-slider-tick-active")).ToHaveCountAsync(8);
        await s.Page.ClickAsync("label:has(#slider-disable-toggle)");
        Assert.True(await s.Page.Locator("#slider-states .dnet-slider-input").IsDisabledAsync());
        await s.Page.ClickAsync("label:has(#slider-ticks-toggle)");
        await Assertions.Expect(s.Page.Locator("#slider-states .dnet-slider-tick")).ToHaveCountAsync(0);
        Assert.Empty(s.AppErrors);
    }
}
