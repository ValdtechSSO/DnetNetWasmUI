using Dnet.NetWasm.Components.DatePicker;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Models;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.Overlay;
using NetWasm.UI.Dom;
using NetWasm.UI.Forms;

namespace Dnet.NetWasm.UnitTests;

/// <summary>The cases of Dnet.Blazor's DatePickerTests for the picker, plus keyboard, reset and the form field.</summary>
public class DatePickerTests
{
    private sealed class Host(Func<Node> build) : Component
    {
        protected override Node Build() => Div(build(), new DnetOverlay { BaseZindex = 1100 });
    }

    private static TestRenderer Render(Func<Node> build, int width = 1280)
    {
        var r = TestRenderer.Render(new Host(build), new Services().AddDnet());
        r.Viewport = new Rect(0, 0, width, 800);
        r.DispatchWindow(new DomEvent("resize"));
        Scheduler.Flush();
        return r;
    }

    private static TestElement Day(TestRenderer r, int day) =>
        r.FindAll(".cdk-overlay-pane .dnet-calendar-day")
            .Where(container => !container.GetAttribute("class")!.Contains("dnet-calendar-day-outside"))
            .Select(container => container.Find("[role=gridcell]"))
            .First(cell => cell.Text.Trim() == day.ToString());

    [Fact]
    public void Text_api_parses_and_enforces_constraints()
    {
        var value = new Signal<string>("2026/05/10");
        var errors = new List<string>();
        using var r = Render(() => new DnetDatePicker
        {
            Value = value, MinDayValue = new DateTime(2026, 5, 1), MaxDayValue = new DateTime(2026, 5, 31), OpenOnFocus = false,
            OnError = errors.Add, Attributes = [Id("date")],
        }.Render());

        var input = r.Find("#date");
        Assert.Equal("dialog", input.GetAttribute("aria-haspopup"));
        Assert.Equal("combobox", input.GetAttribute("role"));
        Assert.Equal("false", input.GetAttribute("aria-expanded"));
        Assert.Equal("Elegir fecha", input.GetAttribute("aria-label"));
        Assert.Equal("mat-input-element dnet-datepicker-input", input.GetAttribute("class"));
        Assert.Equal("2026/05/10", input.Value);

        r.Input(input, "2026/05/20");
        Scheduler.Flush();
        Assert.Equal("2026/05/20", value.Value);

        r.Input(input, "2026/06/01");
        Scheduler.Flush();
        Assert.Equal("2026/05/20", value.Value);
        Assert.Equal("2026/06/01", input.Value);
        Assert.Equal(["La fecha debe ser igual o anterior a 2026/05/31."], errors);

        r.Input(input, "not a date");
        Scheduler.Flush();
        Assert.Equal("Introduce una fecha válida con yyyy/MM/dd, yyyy/M/dd, yyyy/MM/d.", errors[^1]);
    }

    [Fact]
    public void Opens_programmatically_and_commits_the_panel_selection()
    {
        var value = new Signal<string>("");
        var days = new List<CalendarDay>();
        DnetDatePicker picker = null!;
        using var r = Render(() => (picker = new DnetDatePicker
        {
            Value = value, FirstDayToShow = new DateTime(2026, 5, 1), OpenOnFocus = false, Responsive = false, OnDaySelected = days.Add,
        }).Render());

        picker.OpenAsync();
        Scheduler.Flush();
        Assert.True(picker.IsOpen);
        var pane = r.Find(".cdk-overlay-pane");
        Assert.Contains("dnet-datepicker-overlay", pane.GetAttribute("class"));
        Assert.DoesNotContain("dnet-datepicker-overlay-touch", pane.GetAttribute("class"));
        Assert.Equal("dialog", pane.GetAttribute("role"));
        Assert.Equal("Calendario", pane.GetAttribute("aria-label"));
        var input = r.Find("input");
        Assert.Equal("true", input.GetAttribute("aria-expanded"));
        Assert.Equal(pane.GetAttribute("id"), input.GetAttribute("aria-controls"));
        Assert.Single(r.FindAll(".cdk-overlay-pane .dnet-calendar-footer"));   // always given, empty
        Assert.Equal("Restablecer", r.Find(".dnet-datepicker-reset-button-wrapper").Text.Trim());

        r.Click(Day(r, 12));
        Scheduler.Flush();
        Assert.Equal("2026/05/12", value.Value);
        Assert.False(picker.IsOpen);
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));
        Assert.Equal("2026/05/12", days[^1].FormattedDate);
        Assert.Equal(12, days[^1].DayNumber);
        Assert.False(input.HasAttribute("aria-controls"));
    }

    [Fact]
    public void A_narrow_window_opens_the_modal_touch_panel_with_actions()
    {
        var value = new Signal<string>("2026/05/10");
        DnetDatePicker picker = null!;
        using var r = Render(() => (picker = new DnetDatePicker { Value = value, OpenOnFocus = false }).Render(), width: 500);

        picker.OpenAsync();
        Scheduler.Flush();
        var pane = r.Find(".cdk-overlay-pane");
        Assert.Contains("dnet-datepicker-overlay-touch", pane.GetAttribute("class"));
        Assert.Equal("true", pane.GetAttribute("aria-modal"));
        Assert.Single(r.FindAll("dnet-focus-trap"));
        Assert.Contains("dnet-datepicker-touch", r.Find(".dnet-datepicker-content").GetAttribute("class"));

        // With actions a day is only pending until Apply.
        r.Click(Day(r, 14));
        Scheduler.Flush();
        Assert.True(picker.IsOpen);
        Assert.Equal("2026/05/10", value.Value);
        r.Click(r.Find(".dnet-datepicker-action-primary"));
        Scheduler.Flush();
        Assert.Equal("2026/05/14", value.Value);
        Assert.False(picker.IsOpen);

        picker.OpenAsync();
        Scheduler.Flush();
        r.Click(Day(r, 20));
        r.Click(r.Find(".dnet-datepicker-action-secondary"));   // cancel keeps the value
        Scheduler.Flush();
        Assert.Equal("2026/05/14", value.Value);
        Assert.False(picker.IsOpen);
    }

    [Fact]
    public void Keyboard_opens_closes_and_commits_and_reset_empties()
    {
        var value = new Signal<string>("");
        var days = new List<CalendarDay>();
        DnetDatePicker picker = null!;
        using var r = Render(() => (picker = new DnetDatePicker
        {
            Value = value, Format = "dd/MM/yyyy", Formats = ["d/M/yyyy"], OpenOnFocus = false, Responsive = false, OnDaySelected = days.Add,
        }).Render());
        var input = r.Find("input");

        r.KeyDown(input, "ArrowDown");
        Scheduler.Flush();
        Assert.True(picker.IsOpen);
        r.KeyDown(input, "Escape");
        Scheduler.Flush();
        Assert.False(picker.IsOpen);

        r.Input(input, "3/2/2027");
        r.KeyDown(input, "Enter");
        Scheduler.Flush();
        Assert.Equal("03/02/2027", value.Value);
        Assert.Equal("03/02/2027", input.Value);

        picker.OpenAsync();
        Scheduler.Flush();
        Assert.Equal("febrero de 2027", r.Find(".dnet-calendar-period-button .dnet-button-wrapper").Text);   // opens on the value
        r.Click(r.Find(".dnet-datepicker-reset-button-wrapper"));
        Scheduler.Flush();
        Assert.Equal("", value.Value);
        Assert.False(picker.IsOpen);
        Assert.Equal(0, days[^1].DayNumber);
    }

    [Fact]
    public void A_new_format_applies_to_the_next_date_written_and_typed()
    {
        var value = new Signal<string>("10/05/2026");
        var format = new Signal<string>("dd/MM/yyyy");
        DnetDatePicker picker = null!;
        using var r = Render(() => (picker = new DnetDatePicker
        {
            Value = value, Format = new(() => format.Value), Formats = [], FirstDayToShow = new DateTime(2026, 5, 1), OpenOnFocus = false, Responsive = false,
        }).Render());

        format.Value = "yyyy-MM-dd";
        Scheduler.Flush();
        Assert.Equal("10/05/2026", value.Value);   // the text is the caller's to rewrite, as in the sample
        picker.OpenAsync();
        Scheduler.Flush();
        r.Click(Day(r, 12));
        Scheduler.Flush();
        Assert.Equal("2026-05-12", value.Value);
        r.Input(r.Find("input"), "2026-05-20");
        Scheduler.Flush();
        Assert.Equal("2026-05-20", value.Value);
    }

    [Fact]
    public void Inside_a_form_field_the_label_rises_errors_show_and_the_suffix_toggles()
    {
        var field = new Field<string>("", DnetValidators.Required<string>("Day", "Choose a departure day."));
        DnetDatePicker picker = null!;
        using var r = Render(() => new DnetFormField
        {
            Label = "Departure day", UseClearButton = true,
            ChildContent = new Slot(() => (picker = new DnetDatePicker { Field = field, Format = "dd/MM/yyyy", OpenOnFocus = false, Responsive = false }).Render()),
            SufixContent = new Slot(() => Html.Button(Class("trigger"), "open")),
            ErrorContent = new Slot(() => Span(Class("error"), Text(() => field.Error ?? ""))),
        }.Render());

        Assert.Equal("mat-input-element dnet-datepicker-input valid", r.Find("input").GetAttribute("class"));
        r.Click(r.Find(".dnet-form-field-plain-suffix"));
        Scheduler.Flush();
        Assert.True(picker.IsOpen);
        r.Click(Day(r, 15));
        Scheduler.Flush();
        var today = DateTime.Today;
        Assert.Equal(new DateTime(today.Year, today.Month, 15).ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture), field.Value);
        Assert.Contains("dnet-form-field-label-raised", r.Find(".dnet-form-field-plain-wrapper").GetAttribute("class"));
        Assert.Equal("mat-input-element dnet-datepicker-input modified valid", r.Find("input").GetAttribute("class"));

        // The field's clear button empties it and the required error shows.
        r.Click(r.Find(".dnet-form-field-plain-control-container .dnet-component-icon-wrapper"));
        Scheduler.Flush();
        Assert.True(string.IsNullOrEmpty(field.Value));
        Assert.Equal("mat-input-element dnet-datepicker-input modified invalid", r.Find("input").GetAttribute("class"));
        Assert.Equal("Choose a departure day.", r.Find(".dnet-error .error").Text);
    }
}
