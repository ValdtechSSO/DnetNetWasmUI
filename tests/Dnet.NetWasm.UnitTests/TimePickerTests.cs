using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Components.TimePicker;
using Dnet.NetWasm.Localization;
using NetWasm.UI.Dom;
using NetWasm.UI.Forms;

namespace Dnet.NetWasm.UnitTests;

/// <summary>The cases of Dnet.Blazor's TimePickerTests and the time cases of DateTimeLocalizationTests, plus list keyboard navigation.</summary>
public class TimePickerTests
{
    private sealed class Host(Func<Node> build) : Component
    {
        protected override Node Build() => Div(build(), new DnetOverlay { BaseZindex = 1100 });
    }

    private static TestRenderer Render(Func<Node> build, int width = 1280, DnetLocalizer? localizer = null)
    {
        var services = new Services().AddDnet();
        if (localizer is not null) services.Add(localizer);
        var r = TestRenderer.Render(new Host(build), services);
        r.Viewport = new Rect(0, 0, width, 800);
        r.DispatchWindow(new DomEvent("resize"));
        Scheduler.Flush();
        return r;
    }

    private static TestElement Mark(TestRenderer r, string label) =>
        r.FindAll(".dnet-timepicker-dial-number").Single(mark => mark.Text.Trim() == label);

    private static string[] Fields(TestRenderer r) => r.FindAll(".dnet-timepicker-dial-field").Select(field => field.Text.Trim()).ToArray();

    [Fact]
    public void Typed_input_updates_value_and_enforces_bounds()
    {
        var value = new Signal<TimeOnly?>(new TimeOnly(9, 0));
        var changes = new List<TimeOnly?>();
        using var r = Render(() => new DnetTimePicker
        {
            Value = value, ValueChanged = changes.Add, Min = new TimeOnly(8, 0), Max = new TimeOnly(18, 0), Required = true, AriaLabel = "Start time",
        }.Render());

        var input = r.Find("input");
        Assert.Equal("combobox", input.GetAttribute("role"));
        Assert.Equal("listbox", input.GetAttribute("aria-haspopup"));
        Assert.Equal("list", input.GetAttribute("aria-autocomplete"));
        Assert.Equal("false", input.GetAttribute("aria-expanded"));
        Assert.Equal("Start time", input.GetAttribute("aria-label"));
        Assert.Equal("numeric", input.GetAttribute("inputmode"));
        Assert.True(input.HasAttribute("required"));
        Assert.Equal("true", input.GetAttribute("aria-required"));
        Assert.Equal("mat-input-element dnet-timepicker-input", input.GetAttribute("class"));
        Assert.Equal("09:00", input.Value);
        Assert.Empty(r.FindAll(".dnet-timepicker-field"));

        r.Input(input, "10:45");
        Scheduler.Flush();
        Assert.Equal(new TimeOnly(10, 45), value.Value);
        Assert.Equal([new TimeOnly(10, 45)], changes);

        r.Input(input, "07:30");
        Scheduler.Flush();
        Assert.Equal(new TimeOnly(10, 45), value.Value);
        Assert.Equal("07:30", input.Value);

        // A time written from code is shown; an empty text is no time.
        value.Value = new TimeOnly(12, 5);
        Scheduler.Flush();
        Assert.Equal("12:05", input.Value);
        r.Input(input, "");
        Scheduler.Flush();
        Assert.Null(value.Value);
    }

    [Fact]
    public void Generated_options_open_in_a_listbox_and_the_keyboard_chooses_one()
    {
        var value = new Signal<TimeOnly?>(new TimeOnly(9, 0));
        DnetTimePicker picker = null!;
        using var r = Render(() => (picker = new DnetTimePicker
        {
            Value = value, Min = new TimeOnly(9, 0), Max = new TimeOnly(10, 0), Interval = TimeSpan.FromMinutes(30),
            PanelStyle = "--dnet-timepicker-panel-background: rebeccapurple",
        }).Render());
        var input = r.Find("input");

        r.KeyDown(input, "ArrowDown");
        Scheduler.Flush();
        Assert.True(picker.IsOpen);
        var pane = r.Find(".cdk-overlay-pane");
        Assert.Equal("listbox", pane.GetAttribute("role"));
        Assert.Equal("Elegir hora", pane.GetAttribute("aria-label"));
        Assert.Contains("dnet-timepicker-overlay", pane.GetAttribute("class"));
        // Like Dnet.Blazor, a connected pane's style is its placement only; PanelStyle applies to the dialogs.
        Assert.DoesNotContain("rebeccapurple", pane.GetAttribute("style") ?? "");
        Assert.Equal("true", input.GetAttribute("aria-expanded"));
        Assert.Equal(pane.GetAttribute("id"), input.GetAttribute("aria-controls"));
        Assert.Single(r.FindAll(".cdk-overlay-transparent-backdrop"));

        var options = r.FindAll("[role=option]");
        Assert.Equal(["09:00", "09:30", "10:00"], options.Select(option => option.Text.Trim()));
        Assert.Equal("true", options[0].GetAttribute("aria-selected"));
        Assert.Equal("dnet-timepicker-option dnet-timepicker-option-selected dnet-timepicker-option-active", options[0].GetAttribute("class"));
        Assert.Single(options[0].FindAll("svg"));
        Assert.Equal(options[0].GetAttribute("id"), input.GetAttribute("aria-activedescendant"));
        Assert.Null(r.Find(".dnet-timepicker-options").GetAttribute("role"));

        r.KeyDown(input, "ArrowDown");
        Scheduler.Flush();
        Assert.Equal("dnet-timepicker-option dnet-timepicker-option-active", r.FindAll("[role=option]")[1].GetAttribute("class"));
        Assert.Equal(r.FindAll("[role=option]")[1].GetAttribute("id"), input.GetAttribute("aria-activedescendant"));
        r.KeyDown(input, "End");
        r.KeyDown(input, "ArrowDown");   // wraps to the first
        r.KeyDown(input, "ArrowUp");     // and back to the last
        Scheduler.Flush();
        Assert.Contains("dnet-timepicker-option-active", r.FindAll("[role=option]")[2].GetAttribute("class"));
        r.KeyDown(input, "Enter");
        Scheduler.Flush();
        Assert.Equal(new TimeOnly(10, 0), value.Value);
        Assert.False(picker.IsOpen);
        Assert.Equal("false", input.GetAttribute("aria-expanded"));
        Assert.False(input.HasAttribute("aria-activedescendant"));
        Assert.False(input.HasAttribute("aria-controls"));

        // ArrowUp opens on the selected time; Escape closes; a click chooses.
        r.KeyDown(input, "ArrowUp");
        Scheduler.Flush();
        Assert.Contains("dnet-timepicker-option-active", r.FindAll("[role=option]")[2].GetAttribute("class"));
        r.KeyDown(input, "Escape");
        Scheduler.Flush();
        Assert.False(picker.IsOpen);
        r.KeyDown(input, "ArrowDown");
        Scheduler.Flush();
        r.Click(r.FindAll("[role=option]")[1]);
        Scheduler.Flush();
        Assert.Equal(new TimeOnly(9, 30), value.Value);
        Assert.False(picker.IsOpen);
    }

    [Fact]
    public void Explicit_options_take_precedence_and_are_filtered_by_range()
    {
        var value = new Signal<TimeOnly?>(null);
        using var r = Render(() => new DnetTimePicker
        {
            Value = value, Min = new TimeOnly(9, 0), Max = new TimeOnly(17, 0),
            TimeOptions = [new TimeOnly(16, 40), new TimeOnly(8, 0), new TimeOnly(10, 10), new TimeOnly(18, 0), new TimeOnly(10, 10)],
        }.Render());

        r.KeyDown(r.Find("input"), "ArrowDown");
        Scheduler.Flush();
        Assert.Equal(["10:10", "16:40"], r.FindAll("[role=option]").Select(option => option.Text.Trim()));
        Assert.Contains("dnet-timepicker-option-active", r.FindAll("[role=option]")[0].GetAttribute("class"));
    }

    [Fact]
    public void A_narrow_window_uses_the_centred_focus_trapped_dialog_and_focus_does_not_reopen_it()
    {
        var value = new Signal<TimeOnly?>(new TimeOnly(9, 15));
        DnetTimePicker picker = null!;
        using var r = Render(() => (picker = new DnetTimePicker
        {
            Value = value, Min = new TimeOnly(9, 0), Max = new TimeOnly(10, 0), Interval = TimeSpan.FromMinutes(15),
            PanelStyle = "--dnet-timepicker-panel-background: rebeccapurple",
        }).Render(), width: 500);
        var input = r.Find("input");

        r.Dispatch(input, new DomEvent("focusin"));
        Scheduler.Flush();
        var pane = r.Find(".cdk-overlay-pane");
        Assert.Equal("dialog", pane.GetAttribute("role"));
        Assert.Equal("true", pane.GetAttribute("aria-modal"));
        Assert.Contains("dnet-timepicker-overlay-touch", pane.GetAttribute("class"));
        Assert.EndsWith(";--dnet-timepicker-panel-background: rebeccapurple", pane.GetAttribute("style"));
        Assert.Single(r.FindAll("dnet-focus-trap"));
        Assert.Equal("dnet-timepicker-panel dnet-timepicker-panel-touch", r.Find(".dnet-timepicker-panel").GetAttribute("class"));
        Assert.Equal("listbox", r.Find(".dnet-timepicker-options").GetAttribute("role"));
        Assert.Equal("Elegir hora", r.Find(".dnet-timepicker-options").GetAttribute("aria-label"));
        Assert.Equal("Elegir hora", r.Find(".dnet-timepicker-panel-header").Text.Trim());
        Assert.Equal("Cancelar", r.Find(".dnet-timepicker-action").Text.Trim());

        r.Click(r.FindAll("[role=option]")[2]);
        Scheduler.Flush();
        r.Dispatch(input, new DomEvent("focusin"));   // focus returns to the input
        Scheduler.Flush();
        Assert.Equal(new TimeOnly(9, 30), value.Value);
        Assert.False(picker.IsOpen);

        r.KeyDown(input, "ArrowDown");
        Scheduler.Flush();
        r.Click(r.Find(".dnet-timepicker-action"));
        Scheduler.Flush();
        r.Dispatch(input, new DomEvent("focusin"));
        Scheduler.Flush();
        Assert.False(picker.IsOpen);
        Assert.Equal(new TimeOnly(9, 30), value.Value);
    }

    [Fact]
    public void The_form_field_owns_the_shell_and_its_suffix_and_clear_actions_control_the_picker()
    {
        var field = new Field<TimeOnly?>(new TimeOnly(11, 30));
        DnetTimePicker picker = null!;
        using var r = Render(() => new DnetFormField
        {
            Label = "Start time", UseClearButton = true,
            ChildContent = new Slot(() => (picker = new DnetTimePicker { Field = field }).Render()),
            SufixContent = new Slot(() => Span(Class("dnet-timepicker-icon"), Attr("aria-hidden", "true"))),
        }.Render());

        Assert.Single(r.FindAll(".dnet-form-field-plain-control-container"));
        Assert.Empty(r.FindAll(".dnet-timepicker-field"));
        Assert.Single(r.FindAll(".dnet-component-clear-button"));
        Assert.Contains("dnet-form-field-label-raised", r.Find(".dnet-form-field-plain-wrapper").GetAttribute("class"));
        Assert.Equal("Elegir hora", r.Find("input").GetAttribute("aria-label"));

        r.Click(r.Find(".dnet-form-field-plain-suffix"));
        Scheduler.Flush();
        Assert.True(picker.IsOpen);
        Assert.Equal("true", r.Find("input").GetAttribute("aria-expanded"));

        r.Click(r.Find(".dnet-component-clear-button"));
        Scheduler.Flush();
        Assert.Null(field.Value);
        Assert.Equal("", r.Find("input").Value);
        Assert.Empty(r.FindAll(".dnet-component-clear-button"));
        Assert.False(picker.IsOpen);
        Assert.DoesNotContain("dnet-form-field-label-raised", r.Find(".dnet-form-field-plain-wrapper").GetAttribute("class"));
    }

    [Fact]
    public void Invalid_settings_are_rejected()
    {
        var error = Assert.ThrowsAny<Exception>(() => Render(() => new DnetTimePicker { Interval = TimeSpan.Zero }.Render()));
        Assert.Contains("Interval", error.ToString());
        Assert.ThrowsAny<Exception>(() => Render(() => new DnetTimePicker { Min = new TimeOnly(10, 0), Max = new TimeOnly(9, 0) }.Render()));
        Assert.ThrowsAny<Exception>(() => Render(() => new DnetTimePicker { Format = " " }.Render()));
    }

    [Fact]
    public void Dial_mode_opens_a_centred_modal_dialog_and_confirms_hour_then_minute()
    {
        var value = new Signal<TimeOnly?>(new TimeOnly(9, 15));
        DnetTimePicker picker = null!;
        using var r = Render(() => (picker = new DnetTimePicker { Value = value, Mode = DnetTimePickerMode.Dial }).Render());
        var input = r.Find("input");
        Assert.Equal("dialog", input.GetAttribute("aria-haspopup"));
        Assert.False(input.HasAttribute("aria-autocomplete"));

        r.KeyDown(input, "ArrowDown");
        Scheduler.Flush();
        var pane = r.Find(".cdk-overlay-pane");
        Assert.Equal("dialog", pane.GetAttribute("role"));
        Assert.Equal("true", pane.GetAttribute("aria-modal"));
        Assert.Contains("dnet-timepicker-overlay-dial", pane.GetAttribute("class"));
        Assert.Empty(r.FindAll(".cdk-overlay-transparent-backdrop"));
        Assert.False(input.HasAttribute("aria-controls"));
        Assert.Equal("Elegir hora", r.Find(".dnet-timepicker-panel-header").Text.Trim());
        Assert.Equal(["09", "15"], Fields(r));
        Assert.Equal("Horas 09", r.FindAll(".dnet-timepicker-dial-field")[0].GetAttribute("aria-label"));
        var face = r.Find(".dnet-timepicker-dial-face");
        Assert.Equal("Horas", face.GetAttribute("aria-label"));
        Assert.Equal("slider", face.GetAttribute("role"));
        Assert.Equal("0", face.GetAttribute("aria-valuemin"));
        Assert.Equal("23", face.GetAttribute("aria-valuemax"));
        Assert.Equal("9", face.GetAttribute("aria-valuenow"));
        Assert.Equal("transform:rotate(270deg)", r.Find(".dnet-timepicker-dial-hand").GetAttribute("style"));
        Assert.Equal("Aceptar", r.Find(".dnet-timepicker-dial-ok").Text.Trim());

        r.Click(Mark(r, "4"));
        Scheduler.Flush();
        Assert.Equal("04", Fields(r)[0]);
        Assert.Equal("Minutos", r.Find(".dnet-timepicker-dial-face").GetAttribute("aria-label"));
        r.Click(Mark(r, "30"));
        Scheduler.Flush();
        Assert.Equal("30", Fields(r)[1]);
        Assert.Equal("transform:rotate(180deg)", r.Find(".dnet-timepicker-dial-hand").GetAttribute("style"));

        r.Click(r.Find(".dnet-timepicker-dial-ok"));
        Scheduler.Flush();
        Assert.Equal(new TimeOnly(4, 30), value.Value);
        Assert.False(picker.IsOpen);
        Assert.Equal("false", input.GetAttribute("aria-expanded"));
    }

    [Fact]
    public void Dial_dots_open_an_arc_with_the_four_minutes_of_their_gap()
    {
        var value = new Signal<TimeOnly?>(new TimeOnly(10, 0));
        using var r = Render(() => new DnetTimePicker { Value = value, Mode = DnetTimePickerMode.Dial }.Render());
        r.KeyDown(r.Find("input"), "ArrowDown");
        Scheduler.Flush();
        r.Click(r.FindAll(".dnet-timepicker-dial-field")[1]);
        Scheduler.Flush();

        Assert.Equal(["00", "05", "10", "15", "20", "25", "30", "35", "40", "45", "50", "55"],
            r.FindAll(".dnet-timepicker-dial-number").Select(mark => mark.Text.Trim()));
        Assert.Equal(48, r.FindAll(".dnet-timepicker-dial-dot").Count);
        Assert.Empty(r.FindAll(".dnet-timepicker-dial-arc"));

        // The sixth dot is minute 7, in the gap between 05 and 10.
        r.Click(r.FindAll(".dnet-timepicker-dial-dot")[5]);
        Scheduler.Flush();
        Assert.Equal(["06", "07", "08", "09"], r.FindAll(".dnet-timepicker-dial-arc-number").Select(number => number.Text.Trim()));
        Assert.Contains("dnet-timepicker-dial-dot-active", r.FindAll(".dnet-timepicker-dial-dot")[5].GetAttribute("class"));
        Assert.StartsWith("clip-path:path('M ", r.Find(".dnet-timepicker-dial-arc-shape").GetAttribute("style"));
        Assert.Equal("00", Fields(r)[1]);

        r.Click(r.FindAll(".dnet-timepicker-dial-arc-number")[2]);
        Scheduler.Flush();
        Assert.Equal("08", Fields(r)[1]);
        Assert.Contains("dnet-timepicker-dial-arc-number-selected", r.FindAll(".dnet-timepicker-dial-arc-number")[2].GetAttribute("class"));
        Assert.Equal("dnet-timepicker-dial-selector dnet-timepicker-dial-selector-dot", r.FindAll(".dnet-timepicker-dial-hand span")[1].GetAttribute("class"));
        Assert.Equal("top:-112px", r.FindAll(".dnet-timepicker-dial-hand span")[1].GetAttribute("style"));

        r.Click(r.Find(".dnet-timepicker-dial-ok"));
        Scheduler.Flush();
        Assert.Equal(new TimeOnly(10, 8), value.Value);
    }

    [Fact]
    public void Dial_shows_two_rings_for_24_hours_and_a_period_switch_for_12()
    {
        var value = new Signal<TimeOnly?>(new TimeOnly(19, 0));
        using (var r = Render(() => new DnetTimePicker { Value = value, Mode = DnetTimePickerMode.Dial }.Render()))
        {
            r.KeyDown(r.Find("input"), "ArrowDown");
            Scheduler.Flush();
            Assert.Equal(12, r.FindAll(".dnet-timepicker-dial-number").Count(mark => !mark.GetAttribute("class")!.Contains("inner")));
            Assert.Equal(["00", "13", "14", "15", "16", "17", "18", "19", "20", "21", "22", "23"],
                r.FindAll(".dnet-timepicker-dial-number-inner").Select(mark => mark.Text.Trim()));
            Assert.Contains("dnet-timepicker-dial-number-selected", Mark(r, "19").GetAttribute("class"));
            Assert.Equal("dnet-timepicker-dial-selector dnet-timepicker-dial-selector-inner", r.FindAll(".dnet-timepicker-dial-hand span")[1].GetAttribute("class"));
            Assert.Empty(r.FindAll(".dnet-timepicker-dial-period"));
        }

        var twelve = new Signal<TimeOnly?>(new TimeOnly(7, 0));
        using var t = Render(() => new DnetTimePicker
        {
            Value = twelve, Mode = DnetTimePickerMode.Dial, Format = "hh:mm tt", Culture = DnetLocalizer.ResolveCulture("en-US"),
        }.Render());
        Assert.Equal("07:00 AM", t.Find("input").Value);
        t.KeyDown(t.Find("input"), "ArrowDown");
        Scheduler.Flush();
        Assert.Empty(t.FindAll(".dnet-timepicker-dial-number-inner"));
        Assert.Equal(12, t.FindAll(".dnet-timepicker-dial-number").Count);
        Assert.Equal("1", t.Find(".dnet-timepicker-dial-face").GetAttribute("aria-valuemin"));
        Assert.Equal("12", t.Find(".dnet-timepicker-dial-face").GetAttribute("aria-valuemax"));
        var period = t.FindAll(".dnet-timepicker-dial-period-option");
        Assert.Equal(["AM", "PM"], period.Select(option => option.Text.Trim()));
        Assert.Equal("true", period[0].GetAttribute("aria-pressed"));

        t.Click(period[1]);
        Scheduler.Flush();
        Assert.Equal("true", t.FindAll(".dnet-timepicker-dial-period-option")[1].GetAttribute("aria-pressed"));
        Assert.Equal("07", Fields(t)[0]);
        Assert.Contains("dnet-timepicker-dial-number-selected", Mark(t, "7").GetAttribute("class"));
        t.Click(t.Find(".dnet-timepicker-dial-ok"));
        Scheduler.Flush();
        Assert.Equal(new TimeOnly(19, 0), twelve.Value);
        Assert.Equal("07:00 PM", t.Find("input").Value);

        // Typed 12-hour text is read with the culture's designators.
        t.Input(t.Find("input"), "08:15 am");
        Scheduler.Flush();
        Assert.Equal(new TimeOnly(8, 15), twelve.Value);
    }

    [Fact]
    public void Dial_keeps_to_min_and_max_and_moves_with_the_keyboard()
    {
        var value = new Signal<TimeOnly?>(new TimeOnly(17, 0));
        using var r = Render(() => new DnetTimePicker
        {
            Value = value, Mode = DnetTimePickerMode.Dial, Min = new TimeOnly(8, 0), Max = new TimeOnly(18, 0),
        }.Render());
        r.KeyDown(r.Find("input"), "ArrowDown");
        Scheduler.Flush();

        Assert.Contains("dnet-timepicker-dial-number-disabled", Mark(r, "7").GetAttribute("class"));
        Assert.DoesNotContain("dnet-timepicker-dial-number-disabled", Mark(r, "8").GetAttribute("class"));
        Assert.Contains("dnet-timepicker-dial-number-disabled", Mark(r, "19").GetAttribute("class"));

        r.KeyDown(r.Find(".dnet-timepicker-dial-face"), "ArrowRight");
        r.KeyDown(r.Find(".dnet-timepicker-dial-face"), "ArrowRight");
        Scheduler.Flush();
        // 19 is past the maximum, so the hour wraps round to the first allowed one.
        Assert.Equal("08", Fields(r)[0]);

        r.KeyDown(r.Find(".dnet-timepicker-dial-face"), "Enter");
        Scheduler.Flush();
        Assert.Equal("Minutos", r.Find(".dnet-timepicker-dial-face").GetAttribute("aria-label"));
        r.KeyDown(r.Find(".dnet-timepicker-dial-face"), "PageUp");
        r.KeyDown(r.Find(".dnet-timepicker-dial-face"), "ArrowRight");
        r.KeyDown(r.Find(".dnet-timepicker-dial-face"), "ArrowRight");
        Scheduler.Flush();
        Assert.Equal("07", Fields(r)[1]);
        Assert.Equal("7", r.Find(".dnet-timepicker-dial-face").GetAttribute("aria-valuenow"));
        Assert.Equal(["06", "07", "08", "09"], r.FindAll(".dnet-timepicker-dial-arc-number").Select(number => number.Text.Trim()));

        r.Click(r.Find(".dnet-timepicker-dial-ok"));
        Scheduler.Flush();
        Assert.Equal(new TimeOnly(8, 7), value.Value);
    }

    [Fact]
    public void An_open_list_follows_the_language_without_changing_the_selection()
    {
        var localizer = new DnetLocalizer("es-ES");
        var value = new Signal<TimeOnly?>(new TimeOnly(9, 30));
        DnetTimePicker picker = null!;
        using var r = Render(() => (picker = new DnetTimePicker
        {
            Value = value, TimeOptions = [new TimeOnly(9, 30), new TimeOnly(10, 0)], Format = "t", TouchUi = true,
        }).Render(), localizer: localizer);
        r.KeyDown(r.Find("input"), "ArrowDown");
        Scheduler.Flush();
        Assert.Equal("Cancelar", r.Find(".dnet-timepicker-action").Text.Trim());
        Assert.Equal("Elegir hora", r.Find(".dnet-timepicker-panel-header").Text.Trim());

        localizer.SetCulture("en-US");
        Scheduler.Flush();
        Assert.Equal("Cancel", r.Find(".dnet-timepicker-action").Text.Trim());
        Assert.Equal("Choose a time", r.Find(".dnet-timepicker-panel-header").Text.Trim());
        Assert.Equal("Choose a time", r.Find(".cdk-overlay-pane").GetAttribute("aria-label"));
        Assert.Equal("9:30\u202fAM", r.Find(".dnet-timepicker-option-selected span").Text.Trim());
        Assert.Equal(new TimeOnly(9, 30), value.Value);
        Assert.True(picker.IsOpen);
    }

    [Fact]
    public void Parsing_errors_are_localized_and_keep_the_bound_value()
    {
        var field = new Field<TimeOnly?>(null);
        var spanish = new DnetLocalizer("es-ES");
        using var f = Render(() => new DnetFormField
        {
            Label = "Start",
            ChildContent = new Slot(() => new DnetTimePicker { Field = field, Min = new TimeOnly(8, 0) }.Render()),
            ErrorContent = new Slot(() => Span(Class("message"), Text(() => field.Error ?? ""))),
        }.Render(), localizer: spanish);
        f.Input(f.Find("input"), "07:30");
        Scheduler.Flush();
        Assert.StartsWith("La hora debe ser igual o posterior", f.Find(".dnet-error .message").Text);
        spanish.SetCulture("en-US");
        Scheduler.Flush();
        f.Input(f.Find("input"), "07:00");
        Scheduler.Flush();
        Assert.StartsWith("Time must be at or after", f.Find(".dnet-error .message").Text);
        Assert.Null(field.Value);
    }
}
