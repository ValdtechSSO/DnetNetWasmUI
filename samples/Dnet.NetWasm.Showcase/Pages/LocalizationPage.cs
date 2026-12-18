using System;
using System.Collections.Generic;
using System.Linq;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.DatePicker;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.PickList;
using Dnet.NetWasm.Components.Spoiler;
using Dnet.NetWasm.Components.TimePicker;
using Dnet.NetWasm.Components.Toast.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Toast.Infrastructure.Models;
using Dnet.NetWasm.Localization;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// /Localization — port of samples/Dnet.Shared/Pages/Localization.razor: control text, dates, times, numbers, messages and
/// a custom label follow the language chosen in the header.
/// </summary>
public sealed class LocalizationPage : Component
{
    private static readonly string[] People = ["Alex Rivera", "Taylor Morgan", "Sam Chen", "Riley Parker", "Jordan Lee", "Avery Scott"];
    private static readonly PickListStrings CustomStrings = new() { ClearLabel = "Vaciar mi selección" };

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var localizer = Inject<DnetLocalizer>();
        var toasts = Inject<IToastService>();
        var selected = new Signal<ISet<string>>(new HashSet<string> { "Taylor Morgan" });
        var customSelected = new Signal<ISet<string>>(new HashSet<string> { "Alex Rivera" });
        // The sample's EditForm over FormModel { Date = "2026-10-16", Time = 14:30 }, without validators.
        var form = new global::NetWasm.UI.Forms.Form();
        var date = form.Field("2026-10-16");
        var time = form.Field<TimeOnly?>(new TimeOnly(14, 30));

        PickList<string, string> Team(Signal<ISet<string>> keys, PickListStrings? strings) => new()
        {
            Items = new((IReadOnlyList<string>?)People), ItemKey = person => person, SearchTextSelector = person => person,
            SelectedKeys = keys, SelectedKeysChanged = next => keys.Value = next, PageSize = 3, Height = "400px", Strings = strings,
            ItemTemplate = new Slot<string>(person => Text(() => s.Display(person))),
        };

        void ShowNotification() => toasts.Show(new ToastConfig
        {
            TextLocalizer = s.Message,
            Title = "Team updated",
            Text = "Switch language while this notification is open to check its close button.",
            Duration = null,
        });

        return new DemoPage
        {
            Id = "demo-localization",
            Title = () => s["Common.OneLanguageForEveryControl"],
            Category = () => s["Common.LanguagesAndFormats"],
            Description = () => s["Common.UseTheLanguageSelectorInTheHeaderControlsUpdate"],
            Badge = () => s["Localization.EspaOlEnglish"],
            ChildContent = new Slot(() => Div(Class("demo-grid"),
                new DemoCard
                {
                    Id = "localization-selection",
                    Title = () => s["Common.ChooseYourTeam"],
                    Eyebrow = () => s["Common.01AutomaticText"],
                    Description = () => s["Common.SelectPeopleSearchOrChangePagesBeforeSwitchingLanguages"],
                    ChildContent = new Slot(() => Div(Id("localization-picklist"), Team(selected, null))),
                    Footer = new Slot(() => Span(Id("localization-selection-value"), Class("demo-value"), Attr("role", "status"),
                        Text(() => string.Join(", ", selected.Value.OrderBy(name => name, StringComparer.Ordinal))))),
                },
                new DemoCard
                {
                    Id = "localization-dates",
                    Title = () => s["Common.DatesAndTimesYourWay"],
                    Eyebrow = () => s["Common.02RegionalCulture"],
                    Description = () => s["Common.OpenTheCalendarAndSwitchLanguagesTheOpenPanel"],
                    ChildContent = new Slot(() => Html.Form(OnSubmit(_ => { }),
                        Div(Class("demo-stack"),
                            Div(Id("localization-date"), new DnetFormField
                            {
                                Label = new(() => s["DatePicker.DepartureDay"]),
                                ChildContent = new Slot(() => new DnetDatePicker { Field = date, Format = "yyyy-MM-dd" }.Render()),
                            }),
                            Div(Id("localization-time"), new DnetFormField
                            {
                                Label = new(() => s["TimePicker.DepartureTime"]),
                                ChildContent = new Slot(() => new DnetTimePicker { Field = time, TouchUi = true }.Render()),
                            })))),
                    Footer = new Slot(() => Span(Id("localization-format-value"), Class("demo-value"),
                        Text(() => localizer.Culture.FormatDate(new DateTime(2026, 10, 16), "D") + " · " + localizer.Culture.FormatNumber(1234.56m, 2, grouped: true)))),
                },
                new DemoCard
                {
                    Id = "localization-content",
                    Title = () => s["Common.HelpfulMessages"],
                    Eyebrow = () => s["Common.03ContentAndNotifications"],
                    Description = () => s["Common.ControlTextAndAccessibleLabelsFollowTheSelectedLanguage"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        new DnetSpoiler
                        {
                            MaxHeight = 48, Attributes = [Id("localization-spoiler")],
                            ChildContent = new Slot(() => Spread(
                                P(s.T("Common.ATeamSharesDatesIdeasAndDecisionsEachPerson")),
                                P(s.T("Common.ChangingLanguagePreservesControlStateYouCanContinueWorking")))),
                        },
                        Div(Class("demo-actions"), new DnetButton
                        {
                            OnClick = ShowNotification, Attributes = [Id("localization-show-toast")], ChildContent = s.TS("Common.ShowNotification"),
                        }))),
                },
                new DemoCard
                {
                    Id = "localization-overrides",
                    Title = () => s["Common.YourWordingTakesPriority"],
                    Eyebrow = () => s["Common.04CustomWording"],
                    Description = () => s["Common.ThisExampleKeepsItsCustomTextOtherLabelsContinue"],
                    ChildContent = new Slot(() => Div(Id("localization-custom-picklist"), Team(customSelected, CustomStrings))),
                    Footer = new Slot(() => Span(Class("demo-info"), s.T("Common.VaciarMiSelecciNIsWordingSuppliedByThis"))),
                })),
        }.Render();
    }
}
