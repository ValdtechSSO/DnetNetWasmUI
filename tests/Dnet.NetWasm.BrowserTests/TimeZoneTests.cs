using System.Globalization;

namespace Dnet.NetWasm.BrowserTests;

/// <summary>
/// B-18: the showcase ships time zone data for a selection of zones and passes the browser's zone, so "today" is the
/// user's local date, as in Dnet.Blazor. The browser's zone is emulated, so the check runs at any hour. Los Angeles
/// (UTC−8) and Kiritimati (UTC+14) are a day apart from UTC for 22 hours of every day.
/// </summary>
public sealed class TimeZoneTests
{
    private static string LocalDate(string zone, DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.FindSystemTimeZoneById(zone)).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("America/Los_Angeles")]
    [InlineData("Pacific/Kiritimati")]
    public async Task Today_is_the_browsers_local_date(string zone)
    {
        if (!ShowcaseServer.Enabled) return;
        var before = LocalDate(zone, DateTime.UtcNow);
        await using var s = await Showcase.OpenAsync("/DatePicker", lang: "en", timezoneId: zone);
        var shown = await s.Page.Locator("#date-picker-single input").InputValueAsync();
        var browser = await s.Page.EvaluateAsync<string>("new Date().toLocaleDateString('en-GB')");
        var after = LocalDate(zone, DateTime.UtcNow);

        Assert.Contains(shown, new[] { before, after });   // a day may turn over while the page loads
        Assert.Equal(browser, shown);
        var day = int.Parse(shown[..2], CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
        await Assertions.Expect(s.Page.Locator(".dnet-datepickerweekca-raw-day-today")).ToHaveTextAsync(day);
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task A_zone_outside_the_selection_runs_in_UTC_without_failing()
    {
        if (!ShowcaseServer.Enabled) return;
        var before = DateTime.UtcNow.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        await using var s = await Showcase.OpenAsync("/DatePicker", lang: "en", timezoneId: "Pacific/Honolulu");
        var shown = await s.Page.Locator("#date-picker-single input").InputValueAsync();
        var after = DateTime.UtcNow.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

        Assert.Contains(shown, new[] { before, after });
        Assert.Empty(s.AppErrors);
    }
}
