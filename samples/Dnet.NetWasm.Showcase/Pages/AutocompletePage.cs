using System;
using System.Collections.Generic;
using System.Linq;
using Dnet.NetWasm.Components.Autocomplete;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Infrastructure.Services;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Forms;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/Autocomplete — port of samples/Dnet.Shared/Pages/Autocomplete.razor: quick, detailed and decorated results.</summary>
public sealed class AutocompletePage : Component
{
    private static readonly CustomFilter<SampleContact> FilterBy = CustomFilter<SampleContact>
        .FilterBy(contact => contact.Name, CustomFilterOperator.Contains)
        .ThenFilterBy(contact => contact.Company, CustomFilterOperator.Contains);

    private static readonly CustomSort<SampleContact> SortBy = CustomSort<SampleContact>
        .ByAscending<string>(contact => contact.Name)
        .ThenDescending<string>(contact => contact.LastName!);

    private static readonly Template SearchIcon = new("<svg width=\"24\" height=\"24\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.6\"><circle cx=\"10.5\" cy=\"10.5\" r=\"6.5\" /><path d=\"m16 16 5 5\" /></svg>");
    private static readonly Template CardIcon = new("<svg width=\"24\" height=\"24\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.6\"><rect x=\"3\" y=\"4\" width=\"18\" height=\"16\" rx=\"3\" /><circle cx=\"8\" cy=\"10\" r=\"2\" /><path d=\"M5 16a3 3 0 0 1 6 0m3-7h4m-4 4h4\" /></svg>");
    private static readonly Template PeopleIcon = new("<svg width=\"24\" height=\"24\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.6\"><circle cx=\"8\" cy=\"8\" r=\"3\" /><path d=\"M2 21v-2a6 6 0 0 1 12 0v2M16 5h5m-5 4h5m-3 5h3m-3 4h3\" /></svg>");

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var items = new Signal<List<SampleContact>>(new List<SampleContact>());
        // ExampleSelection: [Required(ErrorMessage = "Enter a contact name.")] Name; DecoratedName.
        var form = new global::NetWasm.UI.Forms.Form();
        var name = form.Field(string.Empty, DnetValidators.Required<string>("Name", "Enter a contact name."));
        var decoratedName = form.Field(string.Empty);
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

        string DisplayValue(string? value) => string.IsNullOrWhiteSpace(value) ? s.Text("Nothing entered yet") : value!;

        static string Initials(string name) => string.IsNullOrWhiteSpace(name)
            ? "?"
            : string.Concat(name.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Take(2).Select(part => char.ToUpperInvariant(part[0])));

        DnetAutocomplete<SampleContact, string> Auto(string id, Field<string> field, int itemHeight, string panelKey, string labelKey, string noteId,
            bool required, Slot<SampleContact>? child = null, Slot<SampleContact>? prefix = null, Slot<SampleContact>? suffix = null) => new()
        {
            Field = field, Items = new(() => items.Value), DisplayValueConverter = contact => contact.Name, ValueConverter = contact => contact.Name,
            Height = "320px", MinWidth = "0", MaxWidth = "calc(100vw - 32px)", ItemHeight = itemHeight, SortBy = SortBy, FilterBy = FilterBy,
            PanelLabel = s[panelKey], AriaLabel = new(() => s[labelKey]), ItemChildContent = child, ItemPrefixContent = prefix, ItemSufixContent = suffix,
            Attributes = required
                ? [Id(id), Attr("aria-required", "true"), Attr("aria-describedby", noteId)]
                : [Id(id), Attr("aria-describedby", noteId)],
        };

        Node Card(string id, Template icon, string kickerKey, string titleKey, string descriptionKey, DnetFormField field, string exampleKey,
            string valueId, Field<string> value, string noteKey) =>
            El("article", Id(id), Class("autocomplete-card"), Attr("aria-labelledby", id + "-title"),
                Div(Class("autocomplete-card-header"),
                    Span(Class("autocomplete-card-icon"), Attr("aria-hidden", "true"), icon.Clone().Root),
                    Div(P(Class("autocomplete-kicker"), s.T(kickerKey)), H2(Id(id + "-title"), s.T(titleKey)), P(s.T(descriptionKey)))),
                Div(Class("autocomplete-card-body"),
                    Div(Class("autocomplete-field"), field),
                    P(Class("autocomplete-example-note"), s.T(exampleKey))),
                Div(Class("autocomplete-value-preview"),
                    Span(Class("autocomplete-value-label"), s.T("Autocomplete.CurrentValue")),
                    Strong(Id(valueId), Class("autocomplete-current-value"), Text(() => DisplayValue(value.Value))),
                    Small(Class("autocomplete-value-note"), s.T(noteKey))));

        DnetFormField Field(string labelKey, bool required, Component input, string noteId, string hintKey, Field<string>? validated) => new()
        {
            Label = new(() => s[labelKey]), IsRequired = required, UseClearButton = true,
            ChildContent = new Slot(() => input.Render()),
            HintContent = new Slot(() => Span(Id(noteId), s.T(hintKey))),
            ErrorContent = validated is null ? null : new Slot(() => SampleValidation.Message(s, validated)),
        };

        Node Step(string number, string titleKey, string textKey) =>
            Li(Span(Class("autocomplete-step-number"), Attr("aria-hidden", "true"), number), Div(Strong(s.T(titleKey)), P(s.T(textKey))));

        return Div(Id("autocomplete-page"), Class("autocomplete-page"), Attr("aria-labelledby", "autocomplete-title"),
            Html.Header(Class("autocomplete-header"),
                Div(P(Class("autocomplete-eyebrow"), s.T("Autocomplete.ComponentsSelection")),
                    H1(Id("autocomplete-title"), Class("autocomplete-title"), s.T("Autocomplete.Autocomplete")),
                    P(Class("autocomplete-description"), s.T("Autocomplete.HelpPeopleFindTheRightContactCompareThree"))),
                Span(Class("autocomplete-count"), Text(() => s.Format("Common.0SampleContacts", items.Value.Count)))),
            Html.Form(Class("autocomplete-examples"), OnSubmit(_ => { }),
                Card("autocomplete-basic", SearchIcon, "Autocomplete.01TheEssentials", "Autocomplete.QuickSearch", "Autocomplete.ASimpleListThatKeepsTheFocusOn",
                    Field("Autocomplete.ContactName", true,
                        Auto("autocomplete-basic-input", name, 50, "Autocomplete.FindAContact", "Autocomplete.ContactNameQuickSearch", "autocomplete-basic-note", true),
                        "autocomplete-basic-note", "Autocomplete.SearchByNameOrCompany", name),
                    "Autocomplete.StartTypingToNarrowTheSuggestionsThenChoose", "autocomplete-basic-value", name, "Autocomplete.SharedWithDetailedResults"),
                Card("autocomplete-rich", CardIcon, "Autocomplete.02CustomContent", "Autocomplete.DetailedResults", "Autocomplete.AnAddressHelpsDistinguishContactsWithSimilarNames",
                    Field("Autocomplete.ContactName", true,
                        Auto("autocomplete-rich-input", name, 56, "Autocomplete.ContactDetails", "Autocomplete.ContactNameDetailedResults", "autocomplete-rich-note", true,
                            child: new Slot<SampleContact>(contact => Span(Class("autocomplete-person"),
                                Span(Class("autocomplete-person-name"), Attr("title", contact.Name), contact.Name),
                                Span(Class("autocomplete-person-address"), Attr("title", contact.Address), contact.Address)))),
                        "autocomplete-rich-note", "Autocomplete.NamesAndAddressesInEverySuggestion", name),
                    "Autocomplete.TheExtraContextAppearsInTheListThe", "autocomplete-rich-value", name, "Autocomplete.SharedWithQuickSearch"),
                Card("autocomplete-decorated", PeopleIcon, "Common.03PrefixSuffix", "Autocomplete.DecoratedResults", "Autocomplete.InitialsAndEyeColorGiveEachOptionMore",
                    Field("Autocomplete.ContactName", false,
                        Auto("autocomplete-decorated-input", decoratedName, 56, "Autocomplete.ContactsWithDetails", "Autocomplete.ContactNameDecoratedResults", "autocomplete-decorated-note", false,
                            prefix: new Slot<SampleContact>(contact => Span(Class("autocomplete-avatar"), Attr("aria-hidden", "true"), Initials(contact.Name))),
                            suffix: new Slot<SampleContact>(contact => Span(Class("autocomplete-eye-label"),
                                Span(Class("autocomplete-eye-color"), Style("background-color:" + contact.EyeColor), Attr("aria-hidden", "true")),
                                Span(Text(() => s.Display(contact.EyeColor)))))),
                        "autocomplete-decorated-note", "Autocomplete.ASeparateSelectionWithCustomResultDetails", null),
                    "Autocomplete.ThisExampleHasItsOwnValueTryIt", "autocomplete-decorated-value", decoratedName, "Autocomplete.IndependentSelection"),
                Section(Id("autocomplete-guide"), Class("autocomplete-card autocomplete-guide"), Attr("aria-labelledby", "autocomplete-guide-title"),
                    H2(Id("autocomplete-guide-title"), s.T("Autocomplete.TryTheExamples")),
                    P(s.T("Autocomplete.UseTheSameSampleDirectoryToCompareEach")),
                    El("ol", Class("autocomplete-steps"),
                        Step("1", "Autocomplete.OpenAField", "Autocomplete.FocusAContactFieldToSeeTheAvailable"),
                        Step("2", "Autocomplete.NarrowTheSearch", "Autocomplete.EnterPartOfANameOrCompanyTo"),
                        Step("3", "Autocomplete.ChooseOrClear", "Autocomplete.PickAContactAndSeeTheCurrentValue")),
                    Div(Class("autocomplete-guide-note"), s.T("Autocomplete.QuickSearchAndDetailedResultsShareAValue")))));
    }
}
