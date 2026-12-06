using System;
using System.Collections.Generic;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Models;
using Dnet.NetWasm.Components.Dialog.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.Dialog.Infrastructure.Models;
using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Enums;
using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Showcase.Localization;
using NetWasm.UI;
using NetWasm.UI.Forms;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Shared;

/// <summary>
/// Port of samples/Dnet.Shared/Pages/ShowcaseContent/ProfileEditorContent.razor, opened in a dialog and in a
/// floating panel. The model's DataAnnotations become explicit rules on NetWasm.UI fields.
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
        var form = new global::NetWasm.UI.Forms.Form();
        // [Required(ErrorMessage = "Enter a full name.")], [Required(...), EmailAddress(...)] on the Blazor model.
        var name = form.Field("Taylor Morgan", DnetValidators.Required<string>("Name", "Enter a full name."));
        var email = form.Field("taylor.morgan@example.com",
            DnetValidators.Required<string>("Email", "Enter an email address."), DnetValidators.EmailAddress("Email", "Enter a valid email address."));
        var role = form.Field("Product designer");

        void Close(CloseReason reason, string? value)
        {
            var result = new OverlayResult { OverlayReferenceId = Reference?.GetOverlayReferenceId() ?? 0, CloseReason = reason, ComponentData = value! };
            if (Floating) panels.Close(result);
            else dialogs.Close(result);
        }

        Node Input(string id, string labelKey, string autocomplete, Field<string> field, bool required, bool validated) =>
            Div(Class("profile-editor-field"), new DnetFormField
            {
                Label = new(() => s[labelKey]), IsRequired = required,
                ChildContent = new Slot(() => new DnetInputText
                {
                    Field = field,
                    Attributes = [Id(id), Attr("aria-label", () => s[labelKey]), Attr("autocomplete", autocomplete)],
                }.Render()),
                ErrorContent = validated ? new Slot(() => SampleValidation.Message(s, field)) : null,
            });

        return Div(Class(Floating ? "profile-editor profile-editor-floating" : "profile-editor "),
            Floating
                ? Html.Header(Class("profile-editor-header"), P(s.T("Autocomplete.ContactDetails")), H2(Id("showcase-profile-heading"), s.T("ProfileEditorContent.EditProfile")))
                : Spread(),
            P(Class("profile-editor-description"), s.T("ProfileEditorContent.KeepThisContactSDetailsUpToDate")),
            Html.Form(Class("profile-editor-form"), OnSubmit(_ => form.Submit(() => Close(CloseReason.Ok, name.Value + " · " + email.Value))),
                Div(Class("profile-editor-fields"),
                    Input("showcase-profile-name", "ProfileEditorContent.FullName", "name", name, required: true, validated: true),
                    Input("showcase-profile-email", "ProfileEditorContent.EmailAddress", "email", email, required: true, validated: true),
                    Input("showcase-profile-role", "FormValidation.JobTitle", "organization-title", role, required: false, validated: false)),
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
            Html.Form(OnSubmit(_ => Close(CloseReason.Ok, department.Value)),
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
/// A native select standing in for <c>DnetFormField</c> + <c>DnetSelect</c> until the select family is ported
/// (Phase 5). Demo only: styled by the showcase's app.css, and left out of the Blazor parity comparison.
/// </summary>
internal static class StandInField
{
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
