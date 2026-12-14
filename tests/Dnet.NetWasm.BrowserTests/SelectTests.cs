namespace Dnet.NetWasm.BrowserTests;

/// <summary>Phase 5, select family on /Select.</summary>
public sealed class SelectTests
{
    private const string Box = "e => { const r = e.getBoundingClientRect(); return [r.left, r.top, r.right, r.bottom]; }";

    [Fact]
    public async Task Dependent_selects_refresh_the_second_list_and_clear_its_value()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Select", lang: "en");
        var page = s.Page;
        var resource = page.Locator("#select-dependent .dnet-plain-select").Nth(0);
        var type = page.Locator("#select-dependent .dnet-plain-select").Nth(1);
        var status = page.Locator("#select-dependent .demo-value[role=status]");
        await Assertions.Expect(resource).ToHaveAttributeAsync("aria-label", "Select option");
        await Assertions.Expect(status).ToHaveTextAsync("Resource: Not selected · Type: Not selected");

        // The panel opens under the form field, aligned with it.
        await resource.ClickAsync();
        var pane = page.Locator(".cdk-overlay-pane[role=listbox]");
        await Assertions.Expect(pane).ToBeVisibleAsync();
        await Assertions.Expect(resource).ToHaveAttributeAsync("aria-expanded", "true");
        var field = await page.Locator("#select-dependent .dnet-form-field-plain-control-container").First.EvaluateAsync<double[]>(Box);
        var panel = await pane.EvaluateAsync<double[]>(Box);
        Assert.Equal(field[0], panel[0], tolerance: 1.5);
        Assert.Equal(field[3] + 5, panel[1], tolerance: 1.5);   // margin-top: 5px
        await page.Locator(".dnet-select-list-item", new() { HasText = "APi_2" }).ClickAsync();
        await Assertions.Expect(pane).ToHaveCountAsync(0);
        await Assertions.Expect(resource.Locator(".dnet-plain-select-value-text")).ToHaveTextAsync("APi_2");
        await Assertions.Expect(status).ToHaveTextAsync("Resource: APi_2 · Type: Not selected");

        await OverlayTests.Choose(page, type, "ApiResourceObject2_2");
        await Assertions.Expect(status).ToHaveTextAsync("Resource: APi_2 · Type: ApiResourceObject2_2");

        // Another resource clears the type and shows its required error (the field was refreshed).
        await OverlayTests.Choose(page, resource, "APi_1");
        await Assertions.Expect(status).ToHaveTextAsync("Resource: APi_1 · Type: Not selected");
        await Assertions.Expect(type.Locator(".dnet-plain-select-value-text")).ToHaveTextAsync("Select a resource type");
        await Assertions.Expect(page.Locator("#select-dependent .dnet-form-field-plain-wrapper").Nth(1).Locator(".dnet-error .validation-message"))
            .ToHaveTextAsync("The ResourceType field is required.");
        await type.ClickAsync();
        await Assertions.Expect(page.Locator(".cdk-overlay-pane[role=listbox] .dnet-select-list-item")).ToHaveTextAsync(["ApiResourceObject1_1", "ApiResourceObject1_2"]);
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Keyboard_navigation_keeps_focus_and_tab_dismisses_without_selecting()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Select", lang: "en");
        var page = s.Page;
        var combo = page.Locator("#select-dependent .dnet-plain-select").First;
        var pane = page.Locator(".cdk-overlay-pane[role=listbox]");
        var active = pane.Locator("[role=option][data-active=true]");
        await combo.PressAsync("ArrowDown");
        await Assertions.Expect(pane).ToHaveAccessibleNameAsync("Select option");
        await Assertions.Expect(combo).ToHaveAttributeAsync("aria-controls", (await pane.GetAttributeAsync("id"))!);
        await Assertions.Expect(active).ToHaveTextAsync("APi_1");
        await page.Keyboard.PressAsync("End");
        await Assertions.Expect(active).ToHaveTextAsync("APi_2");
        await Assertions.Expect(active).ToHaveAttributeAsync("aria-selected", "false");
        await Assertions.Expect(combo).ToHaveAttributeAsync("aria-activedescendant", (await active.GetAttributeAsync("id"))!);
        await Assertions.Expect(combo).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(pane).ToHaveCountAsync(0);
        await Assertions.Expect(combo).Not.ToBeFocusedAsync();
        await Assertions.Expect(combo).ToHaveAttributeAsync("aria-expanded", "false");
        Assert.Null(await combo.GetAttributeAsync("aria-activedescendant"));
        Assert.Null(await combo.GetAttributeAsync("aria-controls"));
        await combo.PressAsync("Space");
        await Assertions.Expect(active).ToHaveTextAsync("APi_1");
        await page.Keyboard.PressAsync("ArrowDown");
        await page.Keyboard.PressAsync("Space");
        await Assertions.Expect(pane).ToHaveCountAsync(0);
        await Assertions.Expect(combo).ToHaveTextAsync("APi_2");
        await combo.PressAsync("Enter");
        await Assertions.Expect(active).ToHaveAttributeAsync("aria-selected", "true");
        await page.Keyboard.PressAsync("Home");
        await Assertions.Expect(active).ToHaveTextAsync("APi_1");
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(combo).ToHaveTextAsync("APi_2");
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task A_numeric_value_shows_its_name_and_the_keyboard_opens_and_closes()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Select", lang: "en");
        var page = s.Page;
        var select = page.Locator("#select-numeric .dnet-plain-select");
        await Assertions.Expect(page.Locator("#select-numeric .demo-value[role=status]")).ToHaveTextAsync("Resource ID: Not selected");

        await select.FocusAsync();
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(page.Locator(".cdk-overlay-pane[role=listbox]")).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(page.Locator(".cdk-overlay-pane")).ToHaveCountAsync(0);
        await Assertions.Expect(select).ToHaveAttributeAsync("aria-expanded", "false");

        await OverlayTests.Choose(page, select, "APi_2");
        await Assertions.Expect(page.Locator("#select-numeric .demo-preview .demo-value")).ToHaveTextAsync("APi_2");
        await Assertions.Expect(page.Locator("#select-numeric .demo-value[role=status]")).ToHaveTextAsync("Resource ID: 2");
        await Assertions.Expect(page.Locator("#select-numeric .dnet-form-field-plain-wrapper")).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("dnet-form-field-label-raised"));
        Assert.Empty(s.AppErrors);
    }
}
