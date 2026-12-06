using System.Globalization;

namespace Dnet.NetWasm.BrowserTests;

/// <summary>/DatePicker: the date, range and week pickers and the inline calendars, compared step by step with Dnet.Blazor.</summary>
public sealed class DatePickerTests
{
    private static string En(DateTime date, string format) => date.ToString(format, CultureInfo.GetCultureInfo("en-US"));

    [Fact]
    public async Task Date_and_range_pickers_write_the_chosen_days_as_in_Dnet_Blazor()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/DatePicker", lang: "en");
        var page = s.Page;
        var today = DateTime.Today;
        var single = page.Locator("#date-picker-single");
        var input = single.Locator("input");
        await Assertions.Expect(input).ToHaveValueAsync(today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
        await Assertions.Expect(input).ToHaveAttributeAsync("aria-label", "Departure day");
        await Assertions.Expect(input).ToHaveClassAsync("mat-input-element dnet-datepicker-input valid");
        await Assertions.Expect(single.Locator(".demo-status")).ToHaveTextAsync("Dates after today are unavailable.");

        // The suffix opens the calendar on the value's month; a day writes the value and closes it.
        await single.Locator(".date-picker-trigger").ClickAsync();
        var pane = page.Locator(".cdk-overlay-pane");
        await Assertions.Expect(pane).ToHaveAttributeAsync("aria-label", "Calendar");
        await Assertions.Expect(input).ToHaveAttributeAsync("aria-expanded", "true");
        await Assertions.Expect(pane.Locator(".dnet-calendar-period-button .dnet-button-wrapper")).ToHaveTextAsync(En(today, "MMMM yyyy"));
        await pane.Locator(".dnet-calendar-day:not(.dnet-calendar-day-outside) [role=gridcell]").Nth(2).ClickAsync();
        await Assertions.Expect(pane).ToHaveCountAsync(0);
        var third = new DateTime(today.Year, today.Month, 3).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        await Assertions.Expect(input).ToHaveValueAsync(third);
        await Assertions.Expect(single.Locator(".demo-status")).ToHaveTextAsync("Picked from the calendar: " + third);
        await Assertions.Expect(single.Locator(".demo-value")).ToHaveTextAsync("Departure: " + third);

        // A date after today is kept in the input with the field's error; the format buttons rewrite the value.
        // Typing focuses the input, which opens the calendar in both apps.
        async Task CloseIfOpen()
        {
            await page.WaitForTimeoutAsync(300);
            if (await pane.CountAsync() > 0) await page.Keyboard.PressAsync("Escape");
            await Assertions.Expect(pane).ToHaveCountAsync(0);
        }

        await input.FillAsync("31/12/2099");
        await CloseIfOpen();
        await Assertions.Expect(input).ToHaveClassAsync("mat-input-element dnet-datepicker-input modified invalid");
        await Assertions.Expect(single.Locator(".demo-value")).ToHaveTextAsync("Departure: " + third);
        await input.FillAsync("01/02/2026");
        await CloseIfOpen();
        await Assertions.Expect(single.Locator(".demo-value")).ToHaveTextAsync("Departure: 01/02/2026");
        await page.Locator(".date-format-option").Nth(2).ClickAsync();
        await Assertions.Expect(page.Locator(".date-format-option").Nth(2)).ToHaveAttributeAsync("aria-pressed", "true");
        await Assertions.Expect(input).ToHaveValueAsync("2026-02-01");
        await single.Locator(".date-picker-trigger").ClickAsync();
        await pane.Locator(".dnet-calendar-day:not(.dnet-calendar-day-outside) [role=gridcell]").Nth(4).ClickAsync();
        await Assertions.Expect(input).ToHaveValueAsync("2026-02-05");

        // The field's clear button empties it and the required message shows.
        await single.Locator(".dnet-form-field-plain-control-container .dnet-component-icon-wrapper").ClickAsync();
        await Assertions.Expect(input).ToHaveValueAsync("");
        await Assertions.Expect(single.Locator(".validation-message")).ToHaveTextAsync("Choose a departure day.");
        await Assertions.Expect(single.Locator(".demo-value")).ToHaveTextAsync("Departure: No date selected");

        // The range is pending in the panel until Apply.
        var range = page.Locator("#date-picker-range");
        await range.Locator(".date-picker-trigger").ClickAsync();
        await pane.Locator(".dnet-calendar-next-button").ClickAsync();
        var days = pane.Locator(".dnet-calendar-day:not(.dnet-calendar-day-outside) [role=gridcell]");
        await days.Nth(3).ClickAsync();
        await days.Nth(8).ClickAsync();
        await Assertions.Expect(range.Locator(".demo-value")).ToHaveTextAsync("No travel dates selected");
        await pane.Locator(".dnet-datepicker-action-primary").ClickAsync();
        var next = new DateTime(today.Year, today.Month, 1).AddMonths(1);
        await Assertions.Expect(range.Locator(".dnet-date-range-start")).ToHaveValueAsync(next.AddDays(3).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
        await Assertions.Expect(range.Locator(".dnet-date-range-end")).ToHaveValueAsync(next.AddDays(8).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
        await Assertions.Expect(range.Locator(".demo-value")).ToHaveTextAsync(En(next.AddDays(3), "dd MMM yyyy") + " – " + En(next.AddDays(8), "dd MMM yyyy"));
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Week_pickers_select_monday_to_sunday_weeks_as_in_Dnet_Blazor()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/DatePicker", lang: "en");
        var page = s.Page;
        await page.SetViewportSizeAsync(1280, 2600);   // no scrolling: it closes the panel, as in Dnet.Blazor
        var today = DateTime.Today;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        string Week(DateTime start) => En(start, "dd MMM yyyy") + " – " + En(start.AddDays(6), "dd MMM yyyy");
        string Interval(DateTime start) => start.Year + " / " + En(start, "MMMM dd") + " - " + En(start.AddDays(6), "MMMM dd");

        var card = page.Locator("#date-picker-week");
        var select = card.Locator(".mat-select");
        await Assertions.Expect(select).ToHaveAttributeAsync("aria-label", "Choose week");
        await Assertions.Expect(select.Locator(".mat-select-value-text")).ToHaveTextAsync(Interval(monday));
        await Assertions.Expect(card.Locator(".dnet-form-field-plain-wrapper")).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("dnet-form-field-label-raised"));
        await Assertions.Expect(card.Locator(".demo-value")).ToHaveTextAsync(Week(monday));

        // The panel opens on the selected week's month; the sample's filter disables the day with DayIndex 0.
        await select.ClickAsync();
        var pane = page.Locator(".cdk-overlay-pane");
        await Assertions.Expect(pane).ToHaveAttributeAsync("aria-label", "Choose week");
        await Assertions.Expect(pane.Locator(".dnet-datepickerweekca-day-selected")).ToHaveCountAsync(7);
        var cells = pane.Locator(".dnet-datepickerweekca-day");
        await Assertions.Expect(cells).ToHaveCountAsync(42);
        var first = new DateTime(monday.Year, monday.Month, 1);
        var leading = ((int)first.DayOfWeek + 6) % 7;
        if (leading > 0)
        {
            await cells.Nth(leading - 1).ClickAsync();
            await Assertions.Expect(pane).ToHaveCountAsync(1);
        }

        // Hovering marks the days with the same week of the year (a row, unless it crosses January 1).
        await cells.Nth(0).HoverAsync();
        var firstRow = first.AddDays(-leading);
        await Assertions.Expect(pane.Locator(".dnet-datepickerweekca-day-content.hovered")).ToHaveCountAsync(
            firstRow.Year == firstRow.AddDays(6).Year ? 7 : 31 - firstRow.Day + 1);   // the December days of the row
        await pane.Locator(".dnet-datepickerweekca-next-button").ClickAsync();
        await cells.Nth(16).ClickAsync();
        await Assertions.Expect(pane).ToHaveCountAsync(0);
        var shown = new DateTime(monday.Year, monday.Month, 1).AddMonths(1);
        var gridStart = shown.AddDays(-(((int)shown.DayOfWeek + 6) % 7));
        var chosen = gridStart.AddDays(14);
        await Assertions.Expect(select.Locator(".mat-select-value-text")).ToHaveTextAsync(Interval(chosen));
        await Assertions.Expect(card.Locator(".demo-value")).ToHaveTextAsync(Week(chosen));

        // A backdrop click closes the panel without a change.
        await select.ClickAsync();
        await Assertions.Expect(pane.Locator(".dnet-datepicker-reset-button-wrapper")).ToHaveTextAsync("Reset");
        await page.Mouse.ClickAsync(5, 5);
        await Assertions.Expect(pane).ToHaveCountAsync(0);
        await Assertions.Expect(select.Locator(".mat-select-value-text")).ToHaveTextAsync(Interval(chosen));

        // The inline week calendar reports the week of the day chosen.
        var raw = page.Locator("#date-picker-week-inline");
        await raw.Locator(".dnet-datepickerweekca-raw-day").Nth(30).ClickAsync();
        var rawFirst = new DateTime(today.Year, today.Month, 1);
        var rawStart = rawFirst.AddDays(-(((int)rawFirst.DayOfWeek + 6) % 7)).AddDays(28);
        await Assertions.Expect(raw.Locator(".dnet-datepickerweekca-raw-day-selected")).ToHaveCountAsync(7);
        await Assertions.Expect(raw.Locator(".demo-value")).ToHaveTextAsync(Week(rawStart));

        Assert.Empty(s.AppErrors);
    }
}
