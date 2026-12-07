using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Localization;
using NetWasm.UI.Forms;

namespace Dnet.NetWasm.UnitTests;

public class FormTests
{
    private static TestRenderer Render(Component root) => TestRenderer.Render(root, new Services().AddDnet());

    private static bool Raised(TestElement field) => (field.GetAttribute("class") ?? "").Split(' ').Contains("dnet-form-field-label-raised");

    private static DnetFormField Field(string? label, Component input, Action<DnetFormField>? configure = null)
    {
        var field = new DnetFormField { Label = label, ChildContent = new Slot(() => input.Render()) };
        configure?.Invoke(field);
        return field;
    }

    private sealed class Host(Func<Node> build) : Component
    {
        protected override Node Build() => build();
    }

    [Fact]
    public void Fields_are_filled_by_default_and_keep_the_caller_class_first()
    {
        using var r = Render(Field("Project", new DnetInputText(), f =>
        {
            f.Attributes = [Id("project"), Class("mine"), Attr("data-x", "1")];
            f.IsRequired = true;
            f.HintContent = new Slot(() => Text("Supporting"));
        }));

        var wrapper = r.Find("#project");
        Assert.Equal("mine dnet-form-field-plain-wrapper dnet-form-field-appearance-fill dnet-form-field-has-label", wrapper.GetAttribute("class"));
        Assert.Equal("1", wrapper.GetAttribute("data-x"));
        Assert.Equal("Project", r.Find(".dnet-form-field-header .dnet-form-field-plain-label").Text);
        Assert.Equal("true", r.Find(".dnet-floating-label--required").GetAttribute("aria-hidden"));
        Assert.Equal("Supporting", r.Find(".dnet-form-field-plain-info .dnet-form-field-hint-wrapper .dnet-hint").Text);
        var input = r.Find(".dnet-form-field-plain-control-container .dnet-form-field-plain-control input");
        Assert.Equal("mat-input-element", input.GetAttribute("class"));
        Assert.Equal("text", input.GetAttribute("type"));
        Assert.Empty(r.FindAll(".dnet-form-field-plain-info .dnet-form-field-char-counter"));
    }

    [Fact]
    public void Switching_appearance_keeps_the_mounted_input_and_its_state()
    {
        var appearance = new Signal<FormAppearance>(FormAppearance.Fill);
        using var r = Render(Field("Notes", new DnetInputTextArea { MaxCharacters = 20, DefaultValue = "Input" }, f => f.Appearance = new(() => appearance.Value)));
        var textarea = r.Find("textarea");
        r.Input(textarea, "Keep this");

        foreach (var (value, css) in new[] { (FormAppearance.Standard, "standard"), (FormAppearance.Legacy, "legacy"), (FormAppearance.Fill, "fill") })
        {
            appearance.Value = value;
            Scheduler.Flush();
            Assert.Contains("dnet-form-field-appearance-" + css, r.Find(".dnet-form-field-plain-wrapper").GetAttribute("class"));
            Assert.Equal(textarea, r.Find("textarea"));
            Assert.Equal("Keep this", r.Find("textarea").Value);
            Assert.Equal("9 / 20", r.Find(".dnet-form-field-plain-info .dnet-form-field-char-counter").Text.Trim());
        }

        // Undefined appearances are rejected, as Dnet.Blazor's Enum.IsDefined check does.
        Assert.Throws<ArgumentOutOfRangeException>(() => appearance.Value = (FormAppearance)99);


    }

    [Fact]
    public void Labels_rise_for_values_focus_and_fall_after_clearing_and_blur()
    {
        var value = new Signal<string>("Initial");
        using var r = Render(Field("Project", new DnetInputText { Value = value }, f => f.UseClearButton = true));
        var field = r.Find(".dnet-form-field-plain-wrapper");
        Assert.Equal("Initial", r.Find("input").Value);
        Assert.True(Raised(field));

        r.Dispatch(r.Find("input"), new DomEvent("focus"));
        r.Click(r.Find(".dnet-component-icon-wrapper"));
        Assert.True(string.IsNullOrEmpty(value.Value));
        Assert.Equal("", r.Find("input").Value);
        Assert.Equal("true", r.Find(".dnet-component-icon-wrapper").GetAttribute("aria-hidden"));   // nothing to clear
        r.Dispatch(r.Find("input"), new DomEvent("blur"));
        Assert.False(Raised(field));

        r.Dispatch(r.Find("input"), new DomEvent("focus"));
        Assert.True(Raised(field));
        r.Dispatch(r.Find("input"), new DomEvent("blur"));
        Assert.False(Raised(field));
    }

    [Fact]
    public void Values_set_and_cleared_from_code_move_every_label_without_touching_the_fields()
    {
        var form = new global::NetWasm.UI.Forms.Form();
        var text = form.Field<string>(null!);
        var notes = form.Field<string>(null!);
        var count = form.Field<int?>(null);
        var day = form.Field<DateTime?>(null);
        var changes = 0;
        using var r = Render(new Host(() => Div(
            Field("Text", new DnetInputText { Field = text, ValueChanged = _ => changes++, Attributes = [Id("text")] }, f => f.Attributes = [Id("text-field")]),
            Field("Notes", new DnetInputTextArea { Field = notes }, f => f.Attributes = [Id("notes-field")]),
            Field("Count", new DnetInputNumber<int?> { Field = count }, f => f.Attributes = [Id("count-field")]),
            Field("Day", new DnetInputDate<DateTime?> { Field = day }, f => f.Attributes = [Id("day-field")]))));
        string[] ids = ["#text-field", "#notes-field", "#count-field", "#day-field"];
        Assert.All(ids, id => Assert.False(Raised(r.Find(id))));

        text.Value = "Adrián";
        notes.Value = "Met at the hearing";
        count.Value = 42;
        day.Value = new DateTime(2026, 11, 22);
        Scheduler.Flush();
        Assert.All(ids, id => Assert.True(Raised(r.Find(id))));
        Assert.Equal("Adrián", r.Find("#text").Value);
        Assert.Equal("42", r.Find("#count-field input").Value);
        Assert.Equal("2026-11-22", r.Find("#day-field input").Value);

        text.Value = null!;
        notes.Value = null!;
        count.Value = null;
        day.Value = null;
        Scheduler.Flush();
        Assert.All(ids, id => Assert.False(Raised(r.Find(id))));
        Assert.Equal(0, changes);
        Assert.All(form.Fields, f => Assert.False(f.Touched));
        Assert.Equal("mat-input-element valid", r.Find("#text").GetAttribute("class"));
    }

    [Fact]
    public void A_focused_field_emptied_from_code_keeps_its_label_until_blur()
    {
        var field = new Field<string>("Adrián");
        using var r = Render(Field("Text", new DnetInputText { Field = field }));
        r.Dispatch(r.Find("input"), new DomEvent("focus"));
        field.Value = null!;
        Scheduler.Flush();
        Assert.True(Raised(r.Find(".dnet-form-field-plain-wrapper")));
        r.Dispatch(r.Find("input"), new DomEvent("blur"));
        Assert.False(Raised(r.Find(".dnet-form-field-plain-wrapper")));
    }

    [Fact]
    public void Typing_updates_the_field_marks_it_modified_and_shows_errors_after_the_change()
    {
        var field = new Field<string>("", DnetValidators.Required<string>("Name"));
        var changes = new List<string>();
        using var r = Render(Field("Name", new DnetInputText { Field = field, ValueChanged = changes.Add }, f =>
        {
            f.ErrorContent = new Slot(() => Span(Class("message"), Text(() => field.ShownError)));
            f.HintContent = new Slot(() => Text("Hint"));
        }));
        var input = r.Find("input");

        // Invalid but untouched: shown as valid, with the hint (Dnet.Blazor: no messages until the field changes).
        Assert.Equal("mat-input-element valid", input.GetAttribute("class"));
        Assert.False(input.HasAttribute("aria-invalid"));
        Assert.Empty(r.FindAll(".dnet-error"));

        r.Input(input, "Typed");
        Assert.Equal("Typed", field.Value);
        Assert.Equal(["Typed"], changes);
        Assert.True(field.Touched);
        Assert.True(Raised(r.Find(".dnet-form-field-plain-wrapper")));
        Assert.Equal("mat-input-element modified valid", input.GetAttribute("class"));

        r.Input(input, "");
        Assert.Equal("mat-input-element modified invalid", input.GetAttribute("class"));
        Assert.Equal("true", input.GetAttribute("aria-invalid"));
        Assert.Equal("The Name field is required.", r.Find(".dnet-error .message").Text);
        Assert.Empty(r.FindAll(".dnet-hint"));

        field.Reset();
        Scheduler.Flush();
        Assert.Equal("mat-input-element valid", input.GetAttribute("class"));
        Assert.Empty(r.FindAll(".dnet-error"));
    }

    [Fact]
    public void Submitting_shows_untouched_errors_on_the_input_but_not_in_the_field_as_Dnet_Blazor()
    {
        var form = new global::NetWasm.UI.Forms.Form();
        var name = form.Field("", DnetValidators.Required<string>("Name"));
        using var r = Render(Field("Name", new DnetInputText { Field = name }, f => f.ErrorContent = new Slot(() => Text("error"))));
        form.Submit(() => { });
        Scheduler.Flush();
        Assert.Equal("mat-input-element invalid", r.Find("input").GetAttribute("class"));
        Assert.Equal("true", r.Find("input").GetAttribute("aria-invalid"));
        Assert.Empty(r.FindAll(".dnet-error"));   // only fields the user changed show the message
    }

    [Fact]
    public void Number_input_keeps_rejected_text_reports_a_named_parsing_error_and_retranslates_it()
    {
        var age = new Field<int>(34);
        var localizer = new DnetLocalizer("es-ES");
        using var r = TestRenderer.Render(Field("Edad", new DnetInputNumber<int> { Field = age, Min = "0", Max = "50", Step = "1" },
            f => f.ErrorContent = new Slot(() => Span(Class("message"), Text(() => age.ShownError)))), new Services().AddDnet().Add(localizer));
        var input = r.Find("input");
        Assert.Equal("number", input.GetAttribute("type"));
        Assert.Equal("margin-right:10px;", input.GetAttribute("style"));
        Assert.Equal("0", input.GetAttribute("min"));
        Assert.Equal("50", input.GetAttribute("max"));
        Assert.Equal("1", input.GetAttribute("step"));
        Assert.Equal("34", input.Value);

        // Not immediate by default: input events do not commit; change does.
        r.Input(input, "40");
        Assert.Equal(34, age.Value);
        r.Change(input, "40");
        Assert.Equal(40, age.Value);

        r.Change(input, "4x");
        Assert.Equal(40, age.Value);
        Assert.Equal("4x", r.Find("input").Value);
        Assert.Equal("El campo Edad debe ser un número.", r.Find(".dnet-error .message").Text);
        Assert.Equal("true", input.GetAttribute("aria-invalid"));
        Assert.Equal("mat-input-element modified invalid", input.GetAttribute("class"));

        localizer.SetCulture("en-US");
        Scheduler.Flush();
        Assert.Equal("The Edad field must be a number.", r.Find(".dnet-error .message").Text);
        Assert.Equal(40, age.Value);

        r.Change(input, "40");
        Assert.Null(age.Error);
        Assert.Equal("40", r.Find("input").Value);
        Assert.Empty(r.FindAll(".dnet-error"));
    }

    [Fact]
    public void Nullable_numbers_and_dates_take_empty_text_as_null_and_format_invariantly()
    {
        var amount = new Signal<double?>(1250.5);
        var day = new Signal<DateTime?>(new DateTime(1990, 6, 18, 14, 5, 0));
        var month = new Signal<DateTime>(new DateTime(2026, 3, 1));
        using var r = Render(new Host(() => Div(
            new DnetInputNumber<double?> { Value = amount, ImmediateResponse = true, Attributes = [Id("amount")] },
            new DnetInputDate<DateTime?> { Value = day, Type = InputDateType.DateTimeLocal, Attributes = [Id("day")] },
            new DnetInputDate<DateTime> { Value = month, Type = InputDateType.Month, Attributes = [Id("month")] })));
        Assert.Equal("1250.5", r.Find("#amount").Value);
        Assert.Equal("1990-06-18T14:05:00", r.Find("#day").Value);
        Assert.Equal("datetime-local", r.Find("#day").GetAttribute("type"));
        Assert.Equal("2026-03", r.Find("#month").Value);

        r.Input(r.Find("#amount"), "");
        Assert.Null(amount.Value);
        r.Input(r.Find("#amount"), "7.25");
        Assert.Equal(7.25, amount.Value);
        r.Input(r.Find("#day"), "");
        Assert.Null(day.Value);
        r.Input(r.Find("#day"), "2026-12-24T09:30:00");
        Assert.Equal(new DateTime(2026, 12, 24, 9, 30, 0), day.Value);
    }

    [Fact]
    public void Text_area_counter_follows_typing_before_the_debounced_announcement()
    {
        var events = new FormEventService();
        var value = new Signal<string>("");
        var stopped = new List<string?>();
        using var r = Render(Field("Notes", new DnetInputTextArea { Value = value, MaxCharacters = 20, DebounceTime = 60_000, OnStopTyping = stopped.Add }, f =>
        {
            f.FormEventService = events;
            f.HintContent = new Slot(() => Text("Supporting text"));
        }));
        var announcements = 0;
        events.OnCurrentValue += _ => announcements++;
        var textarea = r.Find("textarea");
        Assert.Equal("text", textarea.GetAttribute("type"));
        Assert.Equal("20", textarea.GetAttribute("maxlength"));

        r.Input(textarea, "Input");
        Assert.Equal("Input", value.Value);
        Assert.Equal(0, announcements);
        Assert.Empty(stopped);
        Assert.Equal("5 / 20", r.Find(".dnet-form-field-plain-info .dnet-form-field-char-counter").Text.Trim());
        Assert.Equal("Supporting text", r.Find(".dnet-hint").Text);

        events.RaiseClearContent();   // a programmatic clear replaces what was observed
        Scheduler.Flush();
        Assert.Equal("0 / 20", r.Find(".dnet-form-field-char-counter").Text.Trim());
        Assert.Equal("", value.Value ?? "");
    }

    [Fact]
    public void A_text_area_without_a_limit_stays_editable()
    {
        // Dnet.Blazor renders maxlength="0" here, which blocks typing (B-12).
        var value = new Signal<string>("597 Frost Street");
        using var r = Render(new DnetInputTextArea { Value = value, ImmediateResponse = false, Attributes = [Attr("rows", "5")] });
        var textarea = r.Find("textarea");
        Assert.False(textarea.HasAttribute("maxlength"));
        Assert.Equal("5", textarea.GetAttribute("rows"));
        r.Input(textarea, "Calle 1");
        Assert.Equal("Calle 1", value.Value);
    }

    [Fact]
    public void Stop_typing_runs_once_after_the_pause() => SingleThread.Run(async () =>
    {
        var stopped = new List<string?>();
        var immediate = new Signal<bool>(true);
        var value = new Signal<string>("");
        using var r = Render(Field("Search", new DnetInputText { Value = value, DebounceTime = 40, OnStopTyping = stopped.Add, ImmediateResponse = new(() => immediate.Value) }));
        var input = r.Find("input");
        r.Input(input, "D");
        r.Input(input, "Dn");
        r.Input(input, "Dnet");
        for (var i = 0; i < 100 && stopped.Count == 0; i++) await Task.Delay(10);
        Assert.Equal(["Dnet"], stopped);

        // Switching to change mode cancels a pending pause and commits on change only.
        r.Input(input, "Dnet.");
        immediate.Value = false;
        Scheduler.Flush();
        await Task.Delay(120);
        Assert.Equal(["Dnet"], stopped);
        r.Input(input, "typed");
        Assert.Equal("Dnet.", value.Value);
        r.Change(input, "Committed");
        Assert.Equal("Committed", value.Value);
    });

    [Fact]
    public void Async_checks_show_pending_then_the_answer_and_ignore_stale_ones() => SingleThread.Run(async () =>
    {
        var email = new Field<string>("");
        var answers = new Queue<TaskCompletionSource<string?>>();
        var seen = new List<string>();
        using var r = Render(new Host(() =>
        {
            DnetFieldValidation.AddAsync(email, (value, token) =>
            {
                seen.Add(value);
                var answer = new TaskCompletionSource<string?>();
                token.Register(() => answer.TrySetCanceled());
                answers.Enqueue(answer);
                return answer.Task;
            });
            return Field("Email", new DnetInputText { Field = email }, f => f.ErrorContent = new Slot(() => Span(Class("message"), Text(() => email.ShownError)))).Render();
        }));
        var input = r.Find("input");

        r.Input(input, "taken@example.com");
        Assert.True(DnetFieldValidation.IsValidationPending(email));
        Assert.Single(r.FindAll(".dnet-form-field-pending-indicator"));
        Assert.Equal("Comprobando…", r.Find(".dnet-form-field-validation-status").Text.Trim());
        Assert.Equal("status", r.Find(".dnet-form-field-validation-status").GetAttribute("role"));
        Assert.Equal("true", input.GetAttribute("aria-busy"));
        Assert.Empty(r.FindAll(".dnet-error"));

        // A newer change supersedes the first check: its late answer is ignored.
        var first = answers.Dequeue();
        r.Input(input, "free@example.com");
        first.TrySetResult("The server did not accept this value.");
        await Task.Yield();
        Scheduler.Flush();
        Assert.Null(email.Error);
        Assert.True(DnetFieldValidation.IsValidationPending(email));

        answers.Dequeue().SetResult("The server did not accept this value.");
        for (var i = 0; i < 50 && r.FindAll(".dnet-error").Count == 0; i++) { await Task.Yield(); Scheduler.Flush(); }
        Assert.Equal("The server did not accept this value.", r.Find(".dnet-error .message").Text);
        Assert.Empty(r.FindAll(".dnet-form-field-pending-indicator"));
        Assert.False(input.HasAttribute("aria-busy"));
        Assert.Equal(["taken@example.com", "free@example.com"], seen);

        // Changing the value clears the answer until the next check answers.
        r.Input(input, "ana@example.com");
        Assert.Null(email.Error);
        answers.Dequeue().SetResult(null);
        for (var i = 0; i < 50 && DnetFieldValidation.IsValidationPending(email); i++) { await Task.Yield(); Scheduler.Flush(); }
        Assert.Empty(r.FindAll(".dnet-error"));
    });

    [Fact]
    public void A_check_that_throws_says_so_without_marking_the_field_wrong() => SingleThread.Run(async () =>
    {
        var email = new Field<string>("");
        var gate = new TaskCompletionSource();
        using var r = Render(new Host(() =>
        {
            DnetFieldValidation.AddAsync(email, async (_, token) =>
            {
                await gate.Task;
                throw new InvalidOperationException("The server is down.");
            });
            return Field("Email", new DnetInputText { Field = email }).Render();
        }));
        r.Input(r.Find("input"), "ana@example.com");
        Assert.Single(r.FindAll(".dnet-form-field-pending-indicator"));
        gate.SetResult();
        for (var i = 0; i < 50 && !DnetFieldValidation.IsValidationFaulted(email); i++) { await Task.Yield(); Scheduler.Flush(); }

        Assert.Equal("No se pudo comprobar. Inténtalo de nuevo.", r.Find(".dnet-form-field-validation-faulted").Text.Trim());
        Assert.Equal("status", r.Find(".dnet-form-field-validation-faulted").GetAttribute("role"));
        Assert.Single(r.FindAll(".dnet-form-field-faulted-icon"));
        Assert.Empty(r.FindAll(".dnet-error"));
        Assert.Empty(r.FindAll(".dnet-form-field-pending-indicator"));
        Assert.False(r.Find("input").HasAttribute("aria-busy"));
        Assert.Equal("mat-input-element modified valid", r.Find("input").GetAttribute("class"));
    });

    [Fact]
    public void Disabled_inputs_dim_the_field_and_ignore_the_clear_button()
    {
        var disabled = new Signal<bool>(true);
        var value = new Signal<string>("Datalnet");
        using var r = Render(Field("Company", new DnetInputText { Value = value, Disabled = new(() => disabled.Value) }, f =>
        {
            f.UseClearButton = true;
            f.EmptyIconClass = "dnet-component-search-icon";
        }));
        Assert.Equal("dnet-form-field-plain-control-container dnet-control-disable", r.Find(".dnet-form-field-plain-control-container").GetAttribute("class"));
        Assert.True(r.Find("input").HasAttribute("disabled"));
        r.Click(r.Find(".dnet-component-icon-wrapper"));
        Assert.Equal("Datalnet", value.Value);

        disabled.Value = false;
        Scheduler.Flush();
        Assert.Equal("dnet-form-field-plain-control-container", r.Find(".dnet-form-field-plain-control-container").GetAttribute("class"));
        r.Click(r.Find(".dnet-component-icon-wrapper"));
        Assert.Equal("", value.Value ?? "");
        Assert.Equal("dnet-component-icon dnet-component-search-icon", r.Find(".dnet-component-icon-wrapper .dnet-component-icon").GetAttribute("class"));
    }

    [Fact]
    public void Validators_use_the_DataAnnotations_default_messages()
    {
        Assert.Equal("The Name field is required.", DnetValidators.Required<string>("Name")(" "));
        Assert.Null(DnetValidators.Required<string>("Name")("x"));
        Assert.Equal("The Gender field is required.", DnetValidators.Required<int?>("Gender")(null));
        Assert.Equal("La edad debe estar entre 0 y 50.", DnetValidators.NullableRange(0, 50, "Age", "La edad debe estar entre 0 y 50.")(51));
        Assert.Equal("The field Age must be between 0 and 50.", DnetValidators.NullableRange(0, 50, "Age")(-1));
        Assert.Null(DnetValidators.NullableRange(0, 50, "Age")(null));
        Assert.Equal("Choose an API resource.", DnetValidators.Range(1, int.MaxValue, "ApiResourceId", "Choose an API resource.")(0));
        Assert.Null(DnetValidators.Range(1.5, 2.5, "Ratio")(2.0));
        var email = DnetValidators.RegularExpression(@"^[a-zA-Z0-9+_.-]+@[a-zA-Z0-9.-]+\.[a-zA-Z0-9.-]+$", "Email", "Introduzca un email valido.");
        Assert.Null(email("john.doe@datalnet.com"));
        Assert.Equal("Introduzca un email valido.", email("john.doe@"));
        Assert.Null(email(""));
        Assert.Equal("The Email field is not a valid e-mail address.", DnetValidators.EmailAddress("Email")("a@"));
        Assert.Equal("The field Code must be a string with a maximum length of 3.", DnetValidators.StringLength(3, "Code")("abcd"));
        Assert.Equal("The field Code must be a string with a minimum length of 2 and a maximum length of 3.", DnetValidators.StringLength(3, "Code", 2)("a"));
    }

    [Fact]
    public void Property_display_renders_name_and_value()
    {
        using var r = Render(new PropertyDisplay { Property = "Email", ChildContent = new Slot(() => Text("john.doe@datalnet.com")) });
        Assert.Equal("<div class=\"dnet-property-form-group\"><span class=\"dnet-property-name\">Email</span><span class=\"dnet-property-value\">john.doe@datalnet.com</span></div>",
            r.Find(".dnet-property-form-group").Html);
    }
}
