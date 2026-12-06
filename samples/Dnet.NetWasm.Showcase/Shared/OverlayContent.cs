using System;
using System.Collections.Generic;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Models;
using Dnet.NetWasm.Components.Dialog.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Dialog.Infrastructure.Models;
using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Enums;
using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Showcase.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Shared;

/// <summary>
/// Port of samples/Dnet.Shared/Pages/ShowcaseContent/ProfileEditorContent.razor, opened in a dialog and in a
/// floating panel. The Blazor form uses <c>EditForm</c>, <c>DnetFormField</c> and <c>DnetInputText</c>, which
/// are Phase 5: until they are ported the fields are native stand-ins (<see cref="StandInField"/>) with the same
/// ids, labels, initial values and validation messages.
/// </summary>
public sealed class ProfileEditorContent : Component
{
    public OverlayReference? Reference { get; set; }
    public bool Floating { get; set; }

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var dialogs = Inject<IDialogService>();
        var panels = Inject<IFloatingPanelService>();
        var name = new Signal<string>("Taylor Morgan");
        var email = new Signal<string>("taylor.morgan@example.com");
        var role = new Signal<string>("Product designer");
        var nameError = new Signal<string?>(null);
        var emailError = new Signal<string?>(null);

        // The DataAnnotations rules of the Blazor model: [Required] on both, [EmailAddress] on the email
        // (.NET's rule: one '@', neither first nor last).
        static string? RequiredName(string value) => string.IsNullOrWhiteSpace(value) ? "Enter a full name." : null;
        static string? ValidEmail(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "Enter an email address.";
            var at = value.IndexOf('@');
            return at > 0 && at == value.LastIndexOf('@') && at != value.Length - 1 ? null : "Enter a valid email address.";
        }

        void Close(CloseReason reason, string? value)
        {
            var result = new OverlayResult { OverlayReferenceId = Reference?.GetOverlayReferenceId() ?? 0, CloseReason = reason, ComponentData = value! };
            if (Floating) panels.Close(result);
            else dialogs.Close(result);
        }

        void Save()
        {
            Scheduler.Batch(() =>
            {
                nameError.Value = RequiredName(name.Value);
                emailError.Value = ValidEmail(email.Value);
            });
            if (nameError.Value is null && emailError.Value is null) Close(CloseReason.Ok, name.Value + " · " + email.Value);
        }

        return Div(Class(Floating ? "profile-editor profile-editor-floating" : "profile-editor"),
            Floating
                ? Html.Header(Class("profile-editor-header"), P(s.T("Autocomplete.ContactDetails")), H2(Id("showcase-profile-heading"), s.T("ProfileEditorContent.EditProfile")))
                : Spread(),
            P(Class("profile-editor-description"), s.T("ProfileEditorContent.KeepThisContactSDetailsUpToDate")),
            Form(Class("profile-editor-form"), Attr("novalidate", ""), OnSubmit(_ => Save()),
                Div(Class("profile-editor-fields"),
                    Div(Class("profile-editor-field"), StandInField.TextField(s, "showcase-profile-name", "ProfileEditorContent.FullName", "name", name, nameError, true,
                        value => nameError.Value = RequiredName(value))),
                    Div(Class("profile-editor-field"), StandInField.TextField(s, "showcase-profile-email", "ProfileEditorContent.EmailAddress", "email", email, emailError, true,
                        value => emailError.Value = ValidEmail(value))),
                    Div(Class("profile-editor-field"), StandInField.TextField(s, "showcase-profile-role", "FormValidation.JobTitle", "organization-title", role, null, false, null))),
                Html.Footer(Class("profile-editor-actions"),
                    new DnetButton { Variant = DnetButtonVariant.Outlined, OnClick = () => Close(CloseReason.Cancel, null), Attributes = [Id("showcase-profile-cancel")], ChildContent = s.TS("Theming.Cancel") },
                    new DnetButton { ButtonType = "submit", Attributes = [Id("showcase-profile-save"), Class("profile-editor-save")], ChildContent = s.TS("FormValidation.SaveProfile") })));
    }
}

/// <summary>
/// Port of samples/Dnet.Shared/Pages/ShowcaseContent/ContactFilterContent.razor, opened next to the filter
/// button. The team list is a native <c>&lt;select&gt;</c> stand-in for <c>DnetSelect</c> (Phase 5).
/// </summary>
public sealed class ContactFilterContent : Component
{
    private static readonly string[] Teams = ["All teams", "Design", "Engineering", "Operations"];

    public OverlayReference? Reference { get; set; }
    public string Department { get; set; } = "All teams";

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var panels = Inject<IConnectedPanelService>();
        var department = new Signal<string>(Department);

        void Close(CloseReason reason, string? value) =>
            panels.Close(new OverlayResult { OverlayReferenceId = Reference?.GetOverlayReferenceId() ?? 0, CloseReason = reason, ComponentData = value! });

        return Div(Class("contact-filter"), Attr("role", "dialog"), Attr("aria-labelledby", "contact-filter-title"),
            Html.Header(P(s.T("ContactFilterContent.DirectorySettings")), H2(Id("contact-filter-title"), s.T("ConnectedPanel.FilterContacts")),
                Span(s.T("ContactFilterContent.ChooseWhichTeamAppearsInTheDirectory"))),
            Form(OnSubmit(_ => Close(CloseReason.Ok, department.Value)),
                Div(Class("contact-filter-field"), StandInField.ChoiceField(s, "contact-filter-team", "ContactFilterContent.Team", Teams, department)),
                Html.Footer(
                    new DnetButton { Variant = DnetButtonVariant.Outlined, OnClick = () => Close(CloseReason.Cancel, null), ChildContent = s.TS("Theming.Cancel") },
                    new DnetButton { ButtonType = "submit", Attributes = [Id("connected-panel-apply"), Class("contact-filter-apply")], ChildContent = s.TS("ContactFilterContent.ApplyFilter") })));
    }
}

/// <summary>Port of samples/Dnet.Shared/Pages/TooltipContent/TestTooltipContent.razor.</summary>
internal static class TestTooltipContent
{
    internal static Node Render(SampleLocalizer s, string title) =>
        Div(Class("tooltip-person"),
            Span(Class("tooltip-person-avatar"), Attr("aria-hidden", "true"), s.T("Dialog.TM")),
            Div(Strong(Text(() => s.Text(title))), Span(s.T("TestTooltipContent.ProductDesignerLondon")), Small(s.T("TestTooltipContent.PartOfTheDesignTeam"))));
}

/// <summary>
/// Native form controls standing in for <c>DnetFormField</c> + <c>DnetInputText</c>/<c>DnetSelect</c> until the
/// forms family is ported (Phase 5). Demo only: they are styled by the showcase's app.css, not by Dnet's
/// stylesheet, and are left out of the Blazor parity comparison.
/// </summary>
internal static class StandInField
{
    internal static Node TextField(SampleLocalizer s, string id, string labelKey, string autocomplete, Signal<string> value,
        Signal<string?>? error, bool required, Action<string>? validate)
    {
        var errorId = id + "-error";
        return Div(Class("showcase-field"),
            Label(Class("showcase-field-label"), Attr("for", id), s.T(labelKey),
                required ? Span(Class("showcase-field-required"), Attr("aria-hidden", "true"), "*") : Spread()),
            Input(Id(id), Class("showcase-field-control"), Type("text"), Attr("autocomplete", autocomplete),
                Attr("aria-label", () => s[labelKey]),
                Attr("aria-invalid", () => error?.Value is null ? null : "true"),
                Attr("aria-describedby", () => error?.Value is null ? null : errorId),
                Value(() => value.Value),
                OnInput(e => value.Value = e.Value),
                OnChange(e => validate?.Invoke(e.Value))),
            error is null
                ? Spread()
                : When(() => error.Value is not null, () => Div(Id(errorId), Class("validation-message"), Text(() => s.Text(error.Value ?? "")))));
    }

    internal static Node ChoiceField(SampleLocalizer s, string id, string labelKey, IReadOnlyList<string> items, Signal<string> value)
    {
        var options = new List<Content> { Id(id), Class("showcase-field-control"), Attr("aria-label", () => s[labelKey]), OnChange(e => value.Value = e.Value) };
        foreach (var item in items)
        {
            var option = item;
            options.Add(Option(Attr("value", option), Attr("selected", () => value.Value == option ? "" : null), Text(() => s.Text(option))));
        }

        return Div(Class("showcase-field"),
            Label(Class("showcase-field-label"), Attr("for", id), s.T(labelKey)),
            Select(options.ToArray()));
    }
}
