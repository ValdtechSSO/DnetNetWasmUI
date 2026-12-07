namespace Dnet.NetWasm.BrowserTests;

/// <summary>/Localization: control text, open panels, formats and custom wording follow the language in place.</summary>
public sealed class LocalizationPageTests
{
    [Fact]
    public async Task Switching_language_updates_controls_in_place_and_keeps_their_state()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Localization");
        var page = s.Page;
        var counter = page.Locator("#localization-picklist .dnet-pick-list-counter");
        await Assertions.Expect(counter).ToHaveTextAsync("Seleccionados: 1 / 6");
        await Assertions.Expect(page.Locator("#localization-format-value")).ToHaveTextAsync("viernes, 16 de octubre de 2026 · 1.234,56");
        await Assertions.Expect(page.Locator("#localization-custom-picklist .dnet-pick-list-actions button").Nth(1)).ToHaveTextAsync("Vaciar mi selección");

        // Choose someone, open the calendar, then switch language: the open panel and the counter translate, the selection stays.
        await page.Locator("#localization-picklist .dnet-pick-list-item").First.ClickAsync();
        await Assertions.Expect(counter).ToHaveTextAsync("Seleccionados: 2 / 6");
        await page.Locator("#localization-date input").ClickAsync();
        var pane = page.Locator(".cdk-overlay-pane");
        await Assertions.Expect(pane.Locator(".dnet-calendar-period-button .dnet-button-wrapper")).ToHaveTextAsync("octubre de 2026");
        // The calendar's backdrop covers the header: the header panel is driven without moving the pointer, as in Dnet.Blazor's tests.
        await HeaderPreferences.SelectAsync(page, "language", "en", keepPointerPosition: true);
        await Assertions.Expect(pane.Locator(".dnet-calendar-period-button .dnet-button-wrapper")).ToHaveTextAsync("October 2026");
        await Assertions.Expect(pane.Locator(".dnet-datepicker-reset-button-wrapper")).ToHaveTextAsync("Reset");
        await page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(counter).ToHaveTextAsync("Selected: 2 / 6");
        await Assertions.Expect(page.Locator("#localization-selection-value")).ToHaveTextAsync("Alex Rivera, Taylor Morgan");
        await Assertions.Expect(page.Locator("#localization-format-value")).ToHaveTextAsync("Friday, October 16, 2026 · 1,234.56");
        await Assertions.Expect(page.Locator("#localization-custom-picklist .dnet-pick-list-actions button").Nth(1)).ToHaveTextAsync("Vaciar mi selección");
        await Assertions.Expect(page.Locator("#localization-date input")).ToHaveValueAsync("2026-10-16");

        // The touch time dialog and a notification are in the new language.
        await page.Locator("#localization-time input").PressAsync("ArrowDown");
        await Assertions.Expect(pane.Locator(".dnet-timepicker-panel-header")).ToHaveTextAsync("Choose a time");
        await pane.Locator(".dnet-timepicker-action").ClickAsync();
        await page.ClickAsync("#localization-show-toast");
        await Assertions.Expect(page.Locator(".dnet-toast__title")).ToHaveTextAsync("Team updated");
        await Assertions.Expect(page.Locator(".dnet-toast__close")).ToHaveAttributeAsync("aria-label", "Close notification");
        Assert.Empty(s.AppErrors);
    }
}
