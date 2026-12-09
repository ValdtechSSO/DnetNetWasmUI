using System;
using System.Collections.Generic;
using System.Globalization;
using Dnet.NetWasm.Components.Autocomplete;
using Dnet.NetWasm.Components.DatePicker;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.Select;
using Dnet.NetWasm.Infrastructure.Services;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using NetWasm.UI.Routing;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// /Forms — port of samples/Dnet.Shared/Pages/Forms.razor: contact details, dates and values, an address, the field
/// appearance switch and the reference gallery. The sample's EditForm over a Person is a NetWasm.UI form whose rules are
/// the Person's DataAnnotations (ADR-0009).
/// </summary>
public sealed class FormsPage : Component
{
    private sealed record Gender(int GenderId, string Name);

    private static readonly List<Gender> Genders = [new(1, "Female"), new(2, "Male")];

    private static readonly CustomFilter<SampleContact> FilterBy = CustomFilter<SampleContact>
        .FilterBy(contact => contact.Name, CustomFilterOperator.Contains)
        .ThenFilterBy(contact => contact.Company, CustomFilterOperator.Contains);

    private static readonly CustomSort<SampleContact> SortBy = CustomSort<SampleContact>
        .ByAscending<string>(contact => contact.Name)
        .ThenDescending<string>(contact => contact.LastName!);

    private static readonly Template AppearanceIcon = new("<svg width=\"24\" height=\"24\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.6\"><rect x=\"3\" y=\"5\" width=\"18\" height=\"14\" rx=\"3\" /><path d=\"M7 9h10M7 13h6\" /></svg>");
    private static readonly Template ContactIcon = new("<svg width=\"24\" height=\"24\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.6\"><circle cx=\"12\" cy=\"8\" r=\"3.5\" /><path d=\"M5 21v-2a7 7 0 0 1 14 0v2\" /></svg>");
    private static readonly Template DatesIcon = new("<svg width=\"24\" height=\"24\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.6\"><rect x=\"3\" y=\"5\" width=\"18\" height=\"16\" rx=\"3\" /><path d=\"M7 3v4m10-4v4M3 11h18M7 15h3m4 0h3\" /></svg>");
    private static readonly Template AddressIcon = new("<svg width=\"24\" height=\"24\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.6\"><path d=\"M19 10c0 5-7 11-7 11S5 15 5 10a7 7 0 1 1 14 0Z\" /><circle cx=\"12\" cy=\"10\" r=\"2.5\" /></svg>");
    private static readonly Template GalleryIcon = new("<svg width=\"24\" height=\"24\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.6\"><rect x=\"3\" y=\"3\" width=\"7\" height=\"7\" rx=\"1.5\" /><rect x=\"14\" y=\"3\" width=\"7\" height=\"7\" rx=\"1.5\" /><rect x=\"3\" y=\"14\" width=\"7\" height=\"7\" rx=\"1.5\" /><rect x=\"14\" y=\"14\" width=\"7\" height=\"7\" rx=\"1.5\" /></svg>");

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var appearance = new Signal<FormAppearance>(FormAppearance.Fill);
        var items = new Signal<List<SampleContact>>(new List<SampleContact>());

        // The sample's Person: [Required] Name, LastName, Gender, Email (+ email pattern) and Address; [Range(0, 50)] Age.
        var form = new global::NetWasm.UI.Forms.Form();
        var lastName = form.Field("Doe", DnetValidators.Required<string>("LastName"));
        var name = form.Field("John", DnetValidators.Required<string>("Name"));
        var email = form.Field("john.doe@datalnet.com", DnetValidators.Required<string>("Email"),
            DnetValidators.RegularExpression(SamplePerson.EmailPattern, "Email", "Introduzca un email valido."));
        var gender = form.Field<string>(null!, DnetValidators.Required<string>("Gender"));
        var startDate = form.Field(DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        var birthday = form.Field(new DateTime(1990, 6, 18));
        var age = form.Field<int?>(34, DnetValidators.NullableRange(0, 50, "Age", "La edad debe estar entre 0 y 50."));
        var amount = form.Field<double?>(1250);
        var address = form.Field("597 Frost Street, Brogan, Indiana, 8687", DnetValidators.Required<string>("Address"));

        var alive = true;
        OnCleanup(() => alive = false);
        LoadAsync();

        async void LoadAsync()
        {
            try
            {
                var people = await SampleData.GetPeopleAsync();
                if (alive) Scheduler.Batch(() => items.Value = people);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
            }
        }

        Node Icon(Template template, string cssClass) => Span(Class(cssClass), Attr("aria-hidden", "true"), template.Clone().Root);

        DnetFormField Field(string labelKey, Component input, bool clear = false, bool required = false, Slot? hint = null,
            Slot? suffix = null, Slot? error = null) => new()
        {
            Appearance = new(() => appearance.Value), Label = new(() => s[labelKey]), UseClearButton = clear, IsRequired = required,
            ChildContent = new Slot(() => input.Render()), HintContent = hint, SufixContent = suffix, ErrorContent = error,
        };

        Slot Error(global::NetWasm.UI.Forms.FormField field) => new(() => SampleValidation.Message(s, field));

        Node Card(string id, string? extraClass, Template icon, string kickerKey, Func<string> title, string descriptionKey, Node body) =>
            El("section", Id(id), Class(extraClass is null ? "forms-card" : "forms-card " + extraClass), Attr("aria-labelledby", id + "-title"),
                Div(Class("forms-card-header"),
                    Icon(icon, "forms-card-icon"),
                    Div(P(Class("forms-card-kicker"), s.T(kickerKey)), H2(Id(id + "-title"), Text(title)), P(s.T(descriptionKey)))),
                body);

        DnetFormField Reference(string id, string labelKey, Component input, string hintKey, bool icon = false, bool clear = false) => new()
        {
            Appearance = FormAppearance.Fill, Label = new(() => s["Forms.LabelText"]), UseClearButton = clear, Attributes = [Id(id)],
            PrefixContent = icon ? new Slot(() => Span(Class("dnet-component-icon dnet-component-search-icon"), Attr("aria-hidden", "true"))) : null,
            ChildContent = new Slot(() => input.Render()), HintContent = s.TS(hintKey),
        };

        DnetInputText ReferenceText(string value, string labelKey) =>
            new() { DefaultValue = value, Attributes = [Attr("aria-label", () => s[labelKey])] };

        return Div(Id("forms-page"), Class("forms-page"), Attr("aria-labelledby", "forms-title"),
            Html.Header(Class("forms-header"),
                Div(P(Class("forms-eyebrow"), s.T("Forms.ComponentsForms")),
                    H1(Id("forms-title"), Class("forms-title"), s.T("Forms.FormControls")),
                    P(Class("forms-description"), s.T("Forms.APlaceForEveryDetailExploreTextFields"))),
                Link("/FormValidation", Class("forms-validation-link"), s.T("Forms.ExploreValidation"), " ", Span(Attr("aria-hidden", "true"), "↗"))),
            El("section", Id("forms-appearance"), Class("forms-appearance"), Attr("aria-labelledby", "forms-appearance-title"),
                Icon(AppearanceIcon, "forms-appearance-icon"),
                Div(Class("forms-appearance-copy"), H2(Id("forms-appearance-title"), s.T("List.MakeItYourOwn")), P(s.T("Forms.SwitchTheFieldStyleAsYouExploreYour"))),
                Div(Class("forms-appearance-control"),
                    Label(Attr("for", "form-appearance-select"), s.T("Forms.FieldAppearance")),
                    Select(Id("form-appearance-select"),
                        On("change", e => appearance.Value = e.Value == "Standard" ? FormAppearance.Standard : FormAppearance.Fill),
                        Option(Attr("value", "Fill"), Attr("selected", () => appearance.Value == FormAppearance.Fill ? "" : null), s.T("Forms.FilledBackground")),
                        Option(Attr("value", "Standard"), Attr("selected", () => appearance.Value == FormAppearance.Standard ? "" : null), s.T("Forms.Transparent"))))),
            Html.Form(Id("forms-example"), Class("forms-example-form"), OnSubmit(_ => { }),
                Card("forms-contact", null, ContactIcon, "Forms.01Profile", () => s["Autocomplete.ContactDetails"], "Forms.TextAutocompleteAndSelectionInOnePlace",
                    Div(Class("forms-card-body forms-fields"),
                        Div(Class("forms-field"), Field("FormValidation.LastName", new DnetInputText
                        {
                            Field = lastName,
                            Attributes = [Id("forms-last-name"), Attr("aria-label", () => s["FormValidation.LastName"]), Attr("autocomplete", "family-name")],
                        }, clear: true, required: true, hint: s.TS("Forms.ClearThisFieldToDisableEmail"), error: Error(lastName))),
                        Div(Class("forms-field"), Field("Forms.Name", new DnetAutocomplete<SampleContact, string>
                        {
                            Field = name, Items = new(() => items.Value), DisplayValueConverter = value => s.Text(value.Name), ValueConverter = value => value.Name,
                            InputTextToUpper = true, SortBy = SortBy, FilterBy = FilterBy, AriaLabel = new(() => s["Forms.Name"]),
                        }, clear: true, required: true, hint: s.TS("Forms.SearchTheSampleContacts"), error: Error(name))),
                        Div(Class("forms-field forms-field-wide"), Field("Forms.Email", new DnetInputText
                        {
                            Field = email, Disabled = new(() => string.IsNullOrEmpty(lastName.Value)),
                            Attributes = [Id("forms-email"), Attr("aria-label", () => s["Forms.Email"]), Attr("autocomplete", "email")],
                        }, clear: true, required: true, error: Error(email))),
                        Div(Class("forms-field forms-field-wide"), Field("Forms.Gender", new DnetSelect<Gender, string>
                        {
                            Field = gender, Items = Genders, DisplayValueConverter = value => s.Text(value.Name), ValueConverter = value => value.Name,
                            ResponsiveLabel = new(() => s["Forms.Gender"]),
                        }, required: true, error: Error(gender))))),
                Card("forms-dates", null, DatesIcon, "Forms.02Details", () => "Dates & values", "Forms.PickADayEnterANumberOrSet",
                    Div(Class("forms-card-body forms-fields"),
                        Div(Class("forms-field forms-field-wide"), Field("DatePicker.DepartureDay", new DnetDatePicker
                        {
                            Field = startDate, MaxDayValue = DateTime.Now, MinDayValue = DateTime.Now.AddDays(-10), FirstDayToShow = DateTime.Now,
                            DatepickerFilter = day => day.DayIndex == 0, AriaLabel = new(() => s["DatePicker.DepartureDay"]),
                        }, clear: true, hint: s.TS("Forms.ACalendarWithALimitedDateRange"), error: Error(startDate),
                            suffix: new Slot(() => Div(Class("dnet-datepicker-icon-wrapper"), Span(Class("dnet-datepicker-icon"), Attr("aria-hidden", "true")))))),
                        Div(Class("forms-field forms-field-wide"), Field("Forms.Birthday", new DnetInputDate<DateTime>
                        {
                            Field = birthday, Attributes = [Attr("aria-label", () => s["Forms.Birthday"]), Attr("autocomplete", "bday")],
                        }, hint: s.TS("Forms.ChooseADateUsingTheNativeDatePicker"), error: Error(birthday))),
                        Div(Class("forms-field"), Field("Forms.Age", new DnetInputNumber<int?>
                        {
                            Field = age, Min = "0", Max = "50", Step = "1", Attributes = [Attr("aria-label", () => s["Forms.Age"])],
                        }, hint: s.TS("Forms.Between0And50Years"), error: Error(age))),
                        Div(Class("forms-field"), Field("Forms.Amount", new DnetInputNumber<double?>
                        {
                            Field = amount, ImmediateResponse = true, Attributes = [Attr("aria-label", () => s["Forms.AmountInEuros"])],
                        }, suffix: new Slot(() => Span(Attr("aria-hidden", "true"), "€")), hint: s.TS("Forms.ANumericFieldWithASuffix"), error: Error(amount))))),
                Card("forms-address", "forms-address-card", AddressIcon, "Forms.03MoreSpace", () => s["Forms.Address"], "Forms.AMultilineFieldForTheDetailsThatNeed",
                    Div(Class("forms-card-body"),
                        Div(Class("forms-field"), Field("Forms.Address", new DnetInputTextArea
                        {
                            Field = address, ImmediateResponse = false, MaxCharacters = 500,
                            Attributes = [Id("forms-address-input"), Attr("rows", "3"), Attr("aria-label", () => s["Forms.Address"]), Attr("autocomplete", "street-address")],
                        }, required: true, hint: s.TS("Forms.StreetCityAndPostalCode"), error: Error(address)))))),
            El("section", Id("forms-reference"), Class("forms-card forms-reference"), Attr("aria-labelledby", "spacing-reference-title"),
                Div(Class("forms-card-header"),
                    Icon(GalleryIcon, "forms-card-icon"),
                    Div(P(Class("forms-card-kicker"), s.T("Forms.ReferenceGallery")), H2(Id("spacing-reference-title"), s.T("Forms.TheDetailsSideBySide")),
                        P(s.T("Forms.CompareEmptyFieldsValuesIconsAndSupportingText")))),
                Div(Class("forms-card-body"),
                    Div(Id("forms-reference-grid"), Class("forms-reference-grid"),
                        Reference("spacing-empty", "Forms.LabelText", ReferenceText(string.Empty, "Forms.LabelTextEmptyFieldExample"), "Forms.EmptyField"),
                        Reference("spacing-value", "Forms.LabelText", ReferenceText("Input text", "Forms.LabelTextFilledFieldExample"), "Forms.WithAValue"),
                        Reference("spacing-icons-empty", "Forms.LabelText", ReferenceText(string.Empty, "Forms.LabelTextLeadingIconExample"), "Forms.LeadingIcon", icon: true),
                        Reference("spacing-icons-value", "Forms.LabelText", ReferenceText("Input text", "Forms.LabelTextIconAndClearActionExample"), "Forms.IconAndClearAction",
                            icon: true, clear: true),
                        Reference("spacing-support", "Forms.LabelText", ReferenceText(string.Empty, "Forms.LabelTextSupportingTextExample"), "Forms.SupportingText"),
                        Reference("spacing-counter", "Forms.LabelText", new DnetInputTextArea
                        {
                            DefaultValue = "Input", MaxCharacters = 20, Attributes = [Attr("rows", "1"), Attr("aria-label", () => s["Forms.LabelTextCharacterCounterExample"])],
                        }, "Forms.SupportingText")))),
            El("section", Id("forms-resource"), Class("forms-resource"), Attr("aria-labelledby", "forms-resource-title"),
                Div(H2(Id("forms-resource-title"), s.T("Forms.ReadyToAddValidation")), P(s.T("Forms.SeeRequiredFieldsInlineFeedbackAndAComplete"))),
                Link("/FormValidation", Class("forms-validation-link"), s.T("Forms.OpenValidationDemo"), " ", Span(Attr("aria-hidden", "true"), "→"))));
    }
}
