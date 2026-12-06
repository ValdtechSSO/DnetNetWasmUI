namespace Dnet.NetWasm.BrowserTests;

/// <summary>/TimePicker: dials, lists, typing and clearing, compared step by step with Dnet.Blazor.</summary>
public sealed class TimePickerTests
{
    [Fact]
    public async Task Dials_choose_the_hour_then_the_minutes_as_in_Dnet_Blazor()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/TimePicker", lang: "en");
        var page = s.Page;
        var card = page.Locator("#time-picker-dial");
        await Assertions.Expect(card.Locator("input")).ToHaveValueAsync("07:42");
        await Assertions.Expect(card.Locator("input")).ToHaveAttributeAsync("aria-haspopup", "dialog");

        // The suffix opens the 24-hour dial in a modal dialog.
        await card.Locator(".dnet-timepicker-icon-wrapper").ClickAsync();
        var pane = page.Locator(".cdk-overlay-pane");
        await Assertions.Expect(pane).ToHaveAttributeAsync("aria-modal", "true");
        await Assertions.Expect(pane).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("dnet-timepicker-overlay-dial"));
        await Assertions.Expect(pane.Locator(".dnet-timepicker-dial-face")).ToBeFocusedAsync();
        await Assertions.Expect(pane.Locator(".dnet-timepicker-dial-number-inner")).ToHaveCountAsync(12);
        await pane.Locator(".dnet-timepicker-dial-number", new() { HasTextString = "4" }).First.ClickAsync();
        await Assertions.Expect(pane.Locator(".dnet-timepicker-dial-face")).ToHaveAttributeAsync("aria-label", "Minutes");
        await Assertions.Expect(pane.Locator(".dnet-timepicker-dial-dot")).ToHaveCountAsync(48);
        await pane.Locator(".dnet-timepicker-dial-dot").Nth(5).ClickAsync(new() { Force = true });
        await Assertions.Expect(pane.Locator(".dnet-timepicker-dial-arc-number")).ToHaveTextAsync(["06", "07", "08", "09"]);
        await pane.Locator(".dnet-timepicker-dial-arc-number").Nth(2).ClickAsync(new() { Force = true });
        await Assertions.Expect(pane.Locator(".dnet-timepicker-dial-field").Nth(1)).ToHaveTextAsync("08");
        await pane.Locator(".dnet-timepicker-dial-face").PressAsync("PageUp");
        await pane.Locator(".dnet-timepicker-dial-face").PressAsync("ArrowRight");
        await Assertions.Expect(pane.Locator(".dnet-timepicker-dial-hand")).ToHaveAttributeAsync("style", "transform:rotate(444deg)");
        await pane.Locator(".dnet-timepicker-dial-ok").ClickAsync();
        await Assertions.Expect(pane).ToHaveCountAsync(0);
        await Assertions.Expect(card.Locator("input")).ToHaveValueAsync("04:14");
        await Assertions.Expect(card.Locator(".demo-value")).ToHaveTextAsync("Chosen time: 04:14");

        // The 12-hour dial opens on focus and switches the period.
        var twelve = page.Locator("#time-picker-dial-12");
        await twelve.Locator("input").FocusAsync();
        await Assertions.Expect(pane.Locator(".dnet-timepicker-dial-period-option")).ToHaveTextAsync(["AM", "PM"]);
        await Assertions.Expect(pane.Locator(".dnet-timepicker-dial-period-option").Nth(1)).ToHaveAttributeAsync("aria-pressed", "true");
        await pane.Locator(".dnet-timepicker-dial-period-option").Nth(0).ClickAsync();
        await pane.Locator(".dnet-timepicker-dial-face").PressAsync("ArrowLeft");
        await Assertions.Expect(pane.Locator(".dnet-timepicker-dial-field").First).ToHaveTextAsync("06");
        await pane.Locator(".dnet-timepicker-dial-ok").ClickAsync();
        await Assertions.Expect(twelve.Locator("input")).ToHaveValueAsync("06:00 AM");
        await Assertions.Expect(twelve.Locator(".demo-value")).ToHaveTextAsync("Chosen time: 06:00 AM");
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Lists_typing_and_clearing_behave_as_in_Dnet_Blazor()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/TimePicker", lang: "en");
        var page = s.Page;
        var cards = page.Locator("#demo-time-picker .demo-grid > *");
        var basic = page.Locator("#time-picker-basic");
        var input = basic.Locator("input");
        var pane = page.Locator(".cdk-overlay-pane");

        // Focus opens the list on the selected time, scrolled into view; the keyboard chooses.
        await input.FocusAsync();
        await Assertions.Expect(pane).ToHaveAttributeAsync("role", "listbox");
        await Assertions.Expect(pane.Locator("[role=option]")).ToHaveCountAsync(48);
        await Assertions.Expect(pane.Locator(".dnet-timepicker-option-active")).ToHaveTextAsync("10:30");
        await Assertions.Expect(input).ToHaveAttributeAsync("aria-expanded", "true");
        Assert.True(await pane.Locator(".dnet-timepicker-options").EvaluateAsync<double>("e => e.scrollTop") > 0);
        await input.PressAsync("ArrowDown");
        await input.PressAsync("ArrowDown");
        await Assertions.Expect(input).ToHaveAttributeAsync("aria-activedescendant", new System.Text.RegularExpressions.Regex("-23$"));
        await input.PressAsync("Enter");
        await Assertions.Expect(pane).ToHaveCountAsync(0);
        await Assertions.Expect(input).ToHaveValueAsync("11:30");
        await Assertions.Expect(basic.Locator(".demo-value")).ToHaveTextAsync("Meeting time: 11:30");

        // Outside business hours the typed text stays and the value does not change.
        var business = cards.Nth(3);
        await business.Locator("input").FillAsync("07:30");
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(business.Locator("input")).ToHaveValueAsync("07:30");
        await Assertions.Expect(business.Locator(".demo-value")).ToHaveTextAsync("Appointment: 09:15");
        await business.Locator("input").FillAsync("08:45");
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(business.Locator(".demo-value")).ToHaveTextAsync("Appointment: 08:45");

        // Curated departures and the 12-hour list.
        var departures = cards.Nth(4);
        await departures.Locator(".dnet-timepicker-icon-wrapper").ClickAsync();
        await Assertions.Expect(pane.Locator("[role=option]")).ToHaveTextAsync(["08:10", "10:40", "14:20", "18:50"]);
        await pane.Locator("[role=option]").Nth(3).ClickAsync();
        await Assertions.Expect(departures.Locator(".demo-value")).ToHaveTextAsync("Departure: 18:50");
        var lunch = cards.Nth(5);
        await lunch.Locator(".dnet-timepicker-icon-wrapper").ClickAsync();
        await Assertions.Expect(pane.Locator(".dnet-timepicker-option-selected")).ToHaveTextAsync("1:00 PM");
        await page.Mouse.ClickAsync(5, 5);
        await Assertions.Expect(pane).ToHaveCountAsync(0);

        // The disabled field does not open; the clear action empties the meeting time.
        var unavailable = cards.Nth(6);
        await Assertions.Expect(unavailable.Locator("input")).ToBeDisabledAsync();
        await Assertions.Expect(unavailable.Locator(".dnet-form-field-plain-control-container")).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("dnet-control-disable"));
        await basic.Locator(".dnet-component-icon-wrapper").ClickAsync();
        await Assertions.Expect(input).ToHaveValueAsync("");
        await Assertions.Expect(basic.Locator(".demo-value")).ToHaveTextAsync("Meeting time: No time selected");
        Assert.Empty(s.AppErrors);
    }
}
