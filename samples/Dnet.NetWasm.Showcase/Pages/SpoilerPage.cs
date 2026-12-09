using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.Spoiler;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/Spoiler — port of samples/Dnet.Shared/Pages/Spoiler.razor.</summary>
public sealed class SpoilerPage : Component
{
    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var expanded = new Signal<bool>(false);
        var longContent = new Signal<bool>(false);
        var note = new Signal<string>("");

        Node Article() => Div(Class("spoiler-article-text"),
            P(s.T("Common.SometimesADifferentPathLeadsToAPlaceWe")),
            P(s.T("Common.ThePlanStartsInTheMorningWithTimeTo")),
            P(s.T("Common.InTheAfternoonVisitTheParkPrepareASnack")),
            P(s.T("Common.WhenWeReturnThePhotographsStoriesAndDesireTo")));

        return new DemoPage
        {
            Id = "demo-spoiler",
            Title = () => s["Spoiler.Spoiler"],
            Category = () => s["Spoiler.ContentAndReading"],
            Description = () => s["Spoiler.OfferAFirstGlimpseAndLetPeopleChoose"],
            Badge = () => s["Spoiler.DiscoverExpandContinue"],
            ChildContent = new Slot(() => Spread(
                new DemoCard
                {
                    Id = "spoiler-article-card", Title = () => s["Spoiler.AWeekendToDiscoverSomethingNew"], Eyebrow = () => s["Spoiler.InspiringReads"],
                    Description = () => s["Spoiler.APreviewToSparkCuriosityWithTheFull"],
                    ChildContent = new Slot(() => Div(Class("spoiler-article-layout"),
                        Div(Class("demo-stack"),
                            Div(Class("spoiler-article-meta"), Span(Class("spoiler-tag"), s.T("Spoiler.UnhurriedGetaways")), Span(Class("demo-muted"), s.T("Spoiler.EditorialTeamOct162026"))),
                            Div(Class("spoiler-reading-preview"),
                                new DnetSpoiler
                                {
                                    MaxHeight = 110, ShowLabel = new(() => s["Spoiler.ReadTheFullArticle"]), HideLabel = new(() => s["Spoiler.ShowOnlyTheSummary"]),
                                    AriaLabel = new(() => s["Spoiler.SampleArticle"]), Attributes = [Id("spoiler-basic")], ChildContent = new Slot(() => Article()),
                                })),
                        El("aside", Class("spoiler-reading-guide"), Attr("aria-labelledby", "spoiler-guide-title"),
                            Span(Class("spoiler-tag"), s.T("Spoiler.APauseToRead")),
                            H3(Id("spoiler-guide-title"), s.T("Spoiler.IdeasThatLeaveRoom")),
                            P(Class("demo-muted"), s.T("Spoiler.AWalkAConversationAndASharedPlan")),
                            Ul(Class("demo-bullets"), Li(s.T("Spoiler.FindAnIdeaForNextWeekend")), Li(s.T("Spoiler.ReadTheArticleAtYourOwnPace")), Li(s.T("Spoiler.ReturnToTheSummaryToKeepExploring")))))),
                    Footer = new Slot(() => Span(Class("demo-info"), s.T("Spoiler.ContentExpandsOnTheSamePageWithoutInterrupting"))),
                },
                Div(Class("demo-grid"),
                    new DemoCard
                    {
                        Id = "spoiler-details-card", Title = () => s["Spoiler.DetailsWhenYouNeedThem"], Eyebrow = () => s["Spoiler.ControlsWorkingTogether"],
                        Description = () => s["Spoiler.ExpandOrCollapseFromEitherControlYourLinks"],
                        ChildContent = new Slot(() => Div(Class("demo-stack"),
                            Div(Class("demo-actions"), new DnetButton
                            {
                                Variant = DnetButtonVariant.Outlined, Attributes = [Id("spoiler-external-toggle")], OnClick = () => expanded.Value = !expanded.Value,
                                ChildContent = new Slot(() => Text(() => s.Display(expanded.Value ? "Cerrar detalles" : "Abrir detalles"))),
                            }),
                            Div(Class("demo-preview"),
                                new DnetSpoiler
                                {
                                    MaxHeight = 90, Expanded = expanded, ShowLabel = new(() => s["Spoiler.ShowAllDetails"]), HideLabel = new(() => s["Spoiler.HideDetails"]),
                                    AriaLabel = new(() => s["Spoiler.DetailsAndLinks"]), Attributes = [Id("spoiler-controlled")],
                                    ChildContent = new Slot(() => Spread(
                                        P(Class("spoiler-visible-resource"), A(DemoText.AppHref("/PillTabs"), Id("spoiler-visible-link"), s.T("Spoiler.ExplorePillTabs"))),
                                        P(Class("spoiler-interactive-copy"), s.T("Spoiler.ReadMoreBeforeContinuingOpenTheDetailsTo")),
                                        Div(Class("spoiler-extra-details"),
                                            A(DemoText.AppHref("/theming"), Id("spoiler-hidden-link"), s.T("Spoiler.ExploreTheLibraryThemes")),
                                            new DnetFormField
                                            {
                                                Label = new(() => s["Skeleton.AnIdeaToRemember"]),
                                                ChildContent = new Slot(() => new DnetInputText
                                                {
                                                    Value = note,
                                                    ImmediateResponse = true,
                                                    PlaceHolder = new(() => s["Spoiler.WriteANote"]),
                                                    Attributes = [Id("spoiler-note"), Attr("aria-label", () => s["Skeleton.AnIdeaToRemember"])],
                                                }),
                                            },
                                            Html.Button(Type("button"), Attr("inert", ""), Id("spoiler-original-inert"), Class("spoiler-unavailable"), s.T("Spoiler.ActionUnavailable")),
                                            P(Class("demo-info"), s.T("Spoiler.YourNoteStaysWhenYouCollapseTheContent"))))),
                                }))),
                        Footer = new Slot(() => Div(Class("spoiler-state-summary"),
                            Span(Id("spoiler-controlled-state"), Class("demo-value"), Attr("role", "status"), Text(() => s.Format("Common.State0", s.Text(expanded.Value ? "expanded" : "collapsed")))),
                            Span(Id("spoiler-note-value"), Class("demo-info"), Text(() => s.Format("Common.Note0", string.IsNullOrWhiteSpace(note.Value) ? s.Text("No notes") : note.Value))))),
                    },
                    new DemoCard
                    {
                        Id = "spoiler-dynamic-card", Title = () => s["Spoiler.ADescriptionThatCanGrow"], Eyebrow = () => s["Spoiler.DynamicContent"],
                        Description = () => s["Spoiler.StartWithAShortNoteAndAddThe"],
                        ChildContent = new Slot(() => Div(Class("demo-stack"),
                            Div(Class("demo-actions"), new DnetButton
                            {
                                Variant = DnetButtonVariant.Outlined, Attributes = [Id("spoiler-change-content")], OnClick = () => longContent.Value = !longContent.Value,
                                ChildContent = new Slot(() => Text(() => s.Display(longContent.Value ? "Mostrar texto corto" : "Añadir texto largo"))),
                            }),
                            Div(Class("demo-preview"),
                                new DnetSpoiler
                                {
                                    MaxHeight = 100, ShowLabel = new(() => s["Spoiler.ReadTheFullDescription"]), HideLabel = new(() => s["Spoiler.SummarizeTheDescription"]),
                                    Attributes = [Id("spoiler-dynamic")],
                                    ChildContent = new Slot(() => When(() => longContent.Value, Article, () => P(Class("spoiler-short-copy"), s.T("Spoiler.ThereAreNoAdditionalDetailsYet")))),
                                }),
                            P(Class("demo-status"), s.T("Spoiler.IfYouAlreadyExpandedTheDescriptionItWill")))),
                        Footer = new Slot(() => Span(Id("spoiler-content-state"), Class("demo-value"), Attr("role", "status"),
                            Text(() => s.Display(longContent.Value ? "Artículo completo disponible" : "Descripción breve")))),
                    },
                    new DemoCard
                    {
                        Id = "spoiler-short-card", Title = () => s["Spoiler.WhenAFewWordsAreEnough"], Eyebrow = () => s["Spoiler.ShortContent"],
                        Description = () => s["Spoiler.TheWholeMessageIsVisibleThereIsNothing"],
                        ChildContent = new Slot(() => Div(Class("demo-stack"),
                            Span(Class("spoiler-tag"), s.T("Spoiler.FullReading")),
                            Div(Class("demo-preview"), new DnetSpoiler
                            {
                                ShowLabel = new(() => s["Spoiler.ShowMore"]), HideLabel = new(() => s["Spoiler.ShowLess"]), Attributes = [Id("spoiler-short")],
                                ChildContent = new Slot(() => P(Class("spoiler-short-copy"), s.T("Spoiler.ThisContentIsShortAndFullyVisible"))),
                            }),
                            P(Class("demo-muted spoiler-short-note"), s.T("Spoiler.TheSameComponentAdaptsToTheContentLength")))),
                        Footer = new Slot(() => Span(Class("demo-info"), s.T("Spoiler.NoExtraStepsForAShortMessage"))),
                    },
                    new DemoCard
                    {
                        Id = "spoiler-direction-card", Title = () => s["Spoiler.OpenFromTheStart"], Eyebrow = () => s["Spoiler.RightToLeft"],
                        Description = () => s["Spoiler.ThisArabicTextStartsExpandedReadingAndControls"],
                        ChildContent = new Slot(() => Div(Class("demo-preview"), new DnetSpoiler
                        {
                            MaxHeight = 70, DefaultExpanded = true, ShowLabel = new(() => s["Common.ShowMore"]), HideLabel = new(() => s["Common.ShowLess"]),
                            AriaLabel = new(() => s["Common.AJourneyToDiscoverNewPlaces"]),
                            Attributes = [Attr("dir", "rtl"), Attr("lang", () => s.Culture.Language), Attr("style", "--dnet-spoiler-gap: 12px;"), Id("spoiler-rtl")],
                            ChildContent = new Slot(() => Div(Class("spoiler-article-text"),
                                P(s.T("Common.TheJourneyStartsWithQuietStepsAlongNewStreets")),
                                P(s.T("Common.InTheAfternoonWeShareATableExchangeIdeas")),
                                P(s.T("Common.AtTheEndOfTheDayWeReturnWith")))),
                        })),
                        Footer = new Slot(() => Span(Class("demo-info"), s.T("Spoiler.YouCanSummarizeItAndReopenItWith"))),
                    }))),
        }.Render();
    }
}
