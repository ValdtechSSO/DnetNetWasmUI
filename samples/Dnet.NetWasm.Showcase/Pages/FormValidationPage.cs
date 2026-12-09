using System;
using System.Collections.Generic;
using System.Globalization;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Forms;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// /FormValidation — port of samples/Dnet.Shared/Pages/FormValidation.razor: an employee profile validated as the
/// user types, with a summary that links to each field. The model's [Required] rules are explicit; the form is
/// validated when it is built and after a reset, as the sample's ValidateProfile does.
/// </summary>
public sealed class FormValidationPage : Component
{
    private static readonly Template PersonalIconTemplate = new("<svg width=\"24\" height=\"24\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.6\"><circle cx=\"12\" cy=\"8\" r=\"3.5\" /><path d=\"M5 21v-2a7 7 0 0 1 14 0v2\" /></svg>");
    private static readonly Template AddressesIconTemplate = new("<svg width=\"24\" height=\"24\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.6\"><path d=\"M19 10c0 5-7 11-7 11S5 15 5 10a7 7 0 1 1 14 0Z\" /><circle cx=\"12\" cy=\"10\" r=\"2.5\" /></svg>");
    private static readonly Template SaveCheckIconTemplate = new("<svg viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.8\" aria-hidden=\"true\"><path d=\"m5 12 4 4L19 6\" /></svg>");

    private sealed record Issue(string InputId, string Label, string Message);

    private sealed class Profile
    {
        public readonly global::NetWasm.UI.Forms.Form Form = new();
        public Field<string> Name = null!, LastName = null!, JobTitle = null!;
        public readonly List<(Field<string> City, Field<string> Town, Field<string> PostalCode)> Addresses = new();
        public readonly Dictionary<string, DnetInputText> Inputs = new();
    }

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var version = new Signal<int>(0);
        var current = new Signal<Profile?>(null);
        var saved = new Signal<bool>(false);
        var saveStatus = new Signal<string>(string.Empty);

        Profile NewProfile()
        {
            var p = new Profile();
            p.Name = p.Form.Field("John", DnetValidators.Required<string>("Name", "First name is required."));
            p.LastName = p.Form.Field("Doe", DnetValidators.Required<string>("LastName", "Last name is required."));
            p.JobTitle = p.Form.Field("Software developer", DnetValidators.Required<string>("JobTitle", "Job title is required."));
            for (var i = 0; i < 2; i++)
            {
                p.Addresses.Add((p.Form.Field(string.Empty), p.Form.Field(string.Empty),
                    p.Form.Field(string.Empty, DnetValidators.Required<string>("PostalCode", "Postal code is required."))));
            }

            return p;
        }

        var issues = new Computed<List<Issue>>(() =>
        {
            var list = new List<Issue>();
            if (current.Value is not { } p) return list;
            void Check(Field<string> field, string inputId, string label)
            {
                if (field.Error is { } message) list.Add(new Issue(inputId, label, message));
            }

            Check(p.Name, "validation-first-name", "First name");
            Check(p.LastName, "validation-last-name", "Last name");
            Check(p.JobTitle, "validation-job-title", "Job title");
            for (var i = 0; i < p.Addresses.Count; i++)
                Check(p.Addresses[i].PostalCode, $"validation-address-{i}-postal", $"Postal code · Address {i + 1}");
            return list;
        });

        var formInvalid = new Computed<bool>(() => issues.Value.Count > 0);

        var personalDetailsComplete = new Computed<bool>(() => current.Value is { } p
            && !string.IsNullOrWhiteSpace(p.Name.Value) && !string.IsNullOrWhiteSpace(p.LastName.Value) && !string.IsNullOrWhiteSpace(p.JobTitle.Value));

        int RequiredFieldCount() => 3 + (current.Value?.Addresses.Count ?? 0);

        int CompletedRequiredFields()
        {
            if (current.Value is not { } p) return 0;
            var count = 0;
            if (!string.IsNullOrWhiteSpace(p.Name.Value)) count++;
            if (!string.IsNullOrWhiteSpace(p.LastName.Value)) count++;
            if (!string.IsNullOrWhiteSpace(p.JobTitle.Value)) count++;
            foreach (var address in p.Addresses)
                if (!string.IsNullOrWhiteSpace(address.PostalCode.Value)) count++;
            return count;
        }

        List<Issue> Issues() => issues.Value;

        bool FormInvalid() => formInvalid.Value;

        bool PersonalDetailsComplete() => personalDetailsComplete.Value;

        void ResetForm()
        {
            Scheduler.Batch(() =>
            {
                saved.Value = false;
                saveStatus.Value = string.Empty;
                version.Value++;
            });
        }

        void Changed()
        {
            if (!saved.Peek() && saveStatus.Peek().Length == 0) return;
            Scheduler.Batch(() =>
            {
                saved.Value = false;
                saveStatus.Value = string.Empty;
            });
        }

        Node TextField(Profile p, string labelKey, Func<string> label, bool required, Field<string> field, string id, string autocomplete, string helpId, Func<Content> note, bool wide = false)
        {
            var input = new DnetInputText
            {
                Field = field, ValueChanged = _ => Changed(),
                Attributes = required
                    ? [Id(id), Attr("aria-label", label), Attr("aria-required", "true"), Attr("aria-describedby", helpId), Attr("autocomplete", autocomplete)]
                    : [Id(id), Attr("aria-label", label), Attr("aria-describedby", helpId), Attr("autocomplete", autocomplete)],
            };
            if (required) p.Inputs[id] = input;
            return Div(Class(wide ? "validation-field validation-field-wide" : "validation-field"),
                new DnetFormField { Label = new(() => s[labelKey]), UseClearButton = true, IsRequired = required, ChildContent = new Slot(() => input.Render()) },
                Div(Id(helpId), Class("validation-field-note"), note()));
        }

        Content Note(FormField field, string? hintKey) =>
            Spread(SampleValidation.Message(s, field),
                hintKey is null ? Spread() : When(() => field.Error is null, () => Span(s.T(hintKey))));

        Node FormBody(Profile p)
        {
            // Validate now, as the sample's ValidateProfile does when the form is built (errors show on the inputs).
            p.Form.Submit(() => { });
            current.Value = p;
            var addressCards = new List<Content>();
            for (var index = 0; index < p.Addresses.Count; index++)
            {
                var address = p.Addresses[index];
                var number = index + 1;
                var prefix = $"validation-address-{index}";
                addressCards.Add(El("article", Class("validation-address-card"), Attr("aria-labelledby", prefix + "-title"),
                    Div(Class("validation-address-header"),
                        H3(Id(prefix + "-title"), Text(() => s.Format("Common.Address0", number))),
                        Span(Class("validation-address-badge"), Text(() => s.Display(number == 1 ? "Primary" : "Additional")))),
                    P(Class("validation-address-description"), Text(() => s.Display(number == 1 ? "The main contact location." : "An additional contact location."))),
                    Div(Class("validation-fields"),
                        TextField(p, "FormValidation.City", () => s.Format("Common.CityAddress0", number), false, address.City, prefix + "-city", "address-level2", prefix + "-city-help",
                            () => Span(s.T("FormValidation.Optional"))),
                        TextField(p, "FormValidation.Town", () => s.Format("Common.TownAddress0", number), false, address.Town, prefix + "-town", "address-level3", prefix + "-town-help",
                            () => Span(s.T("FormValidation.Optional"))),
                        TextField(p, "FormValidation.PostalCode", () => s.Format("Common.PostalCodeAddress02", number), true, address.PostalCode, prefix + "-postal", "postal-code", prefix + "-postal-help",
                            () => Note(address.PostalCode, "FormValidation.IncludeLettersOrSpacesIfNeeded"), wide: true))));
            }

            return Html.Form(Id("validation-form"), Class("validation-layout"), Attr("novalidate", "true"),
                OnSubmit(_ =>
                {
                    if (FormInvalid()) return;
                    Scheduler.Batch(() =>
                    {
                        saved.Value = true;
                        saveStatus.Value = "Profile saved in this demo.";
                    });
                }),
                Div(Class("validation-main"),
                    Section(Id("validation-personal"), Class("validation-card"), Attr("aria-labelledby", "validation-personal-title"),
                        Div(Class("validation-card-header"),
                            Span(Class("validation-heading-icon"), Attr("aria-hidden", "true"),
                                PersonalIconTemplate.Clone().Root),
                            Div(H2(Id("validation-personal-title"), s.T("FormValidation.PersonalDetails")), P(s.T("FormValidation.TheEssentialsForAnEmployeeProfile")))),
                        Div(Class("validation-card-body validation-fields"),
                            TextField(p, "FormValidation.FirstName", () => s["FormValidation.FirstName"], true, p.Name, "validation-first-name", "given-name", "validation-first-name-help",
                                () => Note(p.Name, null)),
                            TextField(p, "FormValidation.LastName", () => s["FormValidation.LastName"], true, p.LastName, "validation-last-name", "family-name", "validation-last-name-help",
                                () => Note(p.LastName, null)),
                            TextField(p, "FormValidation.JobTitle", () => s["FormValidation.JobTitle"], true, p.JobTitle, "validation-job-title", "organization-title", "validation-job-title-help",
                                () => Note(p.JobTitle, "FormValidation.UseTheEmployeeSCurrentRole"), wide: true))),
                    Section(Id("validation-addresses"), Class("validation-card"), Attr("aria-labelledby", "validation-addresses-title"),
                        Div(Class("validation-card-header"),
                            Span(Class("validation-heading-icon"), Attr("aria-hidden", "true"),
                                AddressesIconTemplate.Clone().Root),
                            Div(H2(Id("validation-addresses-title"), s.T("FormValidation.Addresses")), P(s.T("FormValidation.AddAPostalCodeForEachAddressCity")))),
                        Div(Class("validation-card-body validation-address-grid"), Spread(addressCards.ToArray()))),
                    Div(Id("validation-actions"), Class("validation-actions"),
                        Div(Class("validation-action-copy"),
                            Strong(Text(() => s.Display(FormInvalid() ? "A few details are still missing" : "Everything is ready"))),
                            Span(Text(() => s.Display(FormInvalid() ? "Complete the required fields to save." : "Review the profile, then save your changes.")))),
                        Div(Class("validation-action-buttons"),
                            new DnetButton { Variant = DnetButtonVariant.Outlined, OnClick = ResetForm, Attributes = [Id("validation-reset"), Class("validation-reset")], ChildContent = s.TS("FormValidation.Reset") },
                            new DnetButton
                            {
                                ButtonType = "submit", Attributes = [Id("validation-save"), Class("validation-save"), Html.Disabled(FormInvalid)],
                                IconContent = new Slot(() => SaveCheckIconTemplate.Clone().Root),
                                ChildContent = s.TS("FormValidation.SaveProfile"),
                            })),
                    P(Id("validation-status"), Class("validation-feedback"), Attr("role", "status"), Attr("aria-live", "polite"), Text(() => s.Display(saveStatus.Value)))),
                El("aside", Class("validation-sidebar"), Attr("aria-label", () => s["FormValidation.ProfileValidation"]),
                    Section(Id("validation-overview"), Class("validation-card validation-overview"), Attr("aria-labelledby", "validation-overview-title"),
                        H2(Id("validation-overview-title"), s.T("FormValidation.ValidationOverview")),
                        P(Class("validation-overview-intro"), s.T("FormValidation.AQuickCheckBeforeSaving")),
                        Div(Class("validation-completion"),
                            Strong(Text(() => s.Display(CompletedRequiredFields())), " ", Span(Text(() => "/ " + s.Display(RequiredFieldCount())))),
                            Span(s.T("FormValidation.RequiredFieldsComplete"))),
                        El("progress", Class("validation-progress"),
                            Attr("value", () => CompletedRequiredFields().ToString(CultureInfo.InvariantCulture)),
                            Attr("max", () => RequiredFieldCount().ToString(CultureInfo.InvariantCulture)),
                            Attr("aria-label", () => s["FormValidation.RequiredFieldsCompleted"])),
                        Ul(Class("validation-checklist"),
                            Li(Class(() => PersonalDetailsComplete() ? "is-complete" : null), Span(Attr("aria-hidden", "true"), Text(() => s.Display(PersonalDetailsComplete() ? "✓" : "○"))), s.T("FormValidation.PersonalDetails")),
                            Spread(p.Addresses.ConvertAll<Content>(address =>
                            {
                                var number = p.Addresses.IndexOf(address) + 1;
                                bool Complete() => !string.IsNullOrWhiteSpace(address.PostalCode.Value);
                                return Li(Class(() => Complete() ? "is-complete" : null), Span(Attr("aria-hidden", "true"), Text(() => s.Display(Complete() ? "✓" : "○"))),
                                    Text(() => s.Format("Common.Address0", number)));
                            }).ToArray())),
                        Div(Id("validation-summary"), Class("validation-summary"),
                            When(FormInvalid, () => H3(Text(() => s.Format("Common.0FieldsNeedAttention", Issues().Count)))),
                            When(FormInvalid, () => Ul(Each(Issues, issue => issue.InputId, issue =>
                                // Blazor's router keeps this in-page link from reloading the document; here the plain
                                // click is handled without navigation and moves the focus to the field.
                                Li(A(Attr("href", "FormValidation#" + issue.InputId), On("click", _ =>
                                    {
                                        if (p.Inputs.TryGetValue(issue.InputId, out var input)) input.Focus();
                                    }, global::NetWasm.UI.Dom.ListenerFlags.PreventDefaultPlainClick), Text(() => s.Display(issue.Label))),
                                    Span(Text(() => s.Display(issue.Message))))))),
                            When(() => !FormInvalid(), () => P(Class("validation-ready"), s.T("FormValidation.AllRequiredFieldsAreComplete"))))),
                    Section(Class("validation-note-card"), Attr("aria-labelledby", "validation-note-title"),
                        H3(Id("validation-note-title"), s.T("FormValidation.WhatIsChecked")),
                        P(s.T("FormValidation.FirstNameLastNameJobTitleAndEach")),
                        P(s.T("FormValidation.ThisIsADemoFormSavingConfirmsThe")))));
        }

        return Div(Id("validation-page"), Class("validation-page"), Attr("aria-labelledby", "validation-title"),
            Html.Header(Class("validation-header"),
                Div(P(Class("validation-eyebrow"), s.T("FormValidation.FormsValidation")),
                    H1(Id("validation-title"), Class("validation-title"), s.T("FormValidation.EmployeeProfile")),
                    P(Class("validation-description"), s.T("FormValidation.KeepEmployeeDetailsAndAddressesInOnePlace"))),
                Span(Class(() => "validation-status-pill " + (saved.Value ? "is-saved" : FormInvalid() ? "is-invalid" : "is-valid")),
                    Text(() => s.Display(saved.Value ? "Saved" : FormInvalid() ? "Needs attention" : "Ready to save")))),
            // The sample keys the EditForm by its EditContext: a reset builds a new form and new inputs.
            Each(() => new[] { version.Value }, v => v, _ => FormBody(NewProfile())));
    }
}
