using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Timeline;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/Timeline — port of samples/Dnet.Shared/Pages/Timeline.razor.</summary>
public sealed class TimelinePage : Component
{
    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var stage = new Signal<int>(1);
        string OrderState() => stage.Value switch { 1 => "Preparando tu paquete", 2 => "En camino", 3 => "En reparto", _ => "Pedido entregado" };
        string NextAction() => stage.Value switch { 1 => "Enviar paquete", 2 => "Iniciar reparto", 3 => "Completar entrega", _ => "Pedido entregado" };
        DnetTimelineItemStatus Status(int step) => step < stage.Value ? DnetTimelineItemStatus.Completed : step == stage.Value ? DnetTimelineItemStatus.Current : DnetTimelineItemStatus.Pending;
        string StatusLabel(int step) => Status(step) switch { DnetTimelineItemStatus.Completed => "Completado", DnetTimelineItemStatus.Current => "En curso", _ => "Pendiente" };

        DnetTimelineItem Order(int step, string title, Prop<string?> timestamp, Prop<string?> dateTime, string id, Slot body) => new()
        {
            Title = new(() => s[title]), Status = new(() => Status(step)), StatusLabel = new(() => s.Text(StatusLabel(step))),
            Timestamp = timestamp, DateTime = dateTime, Attributes = [Id(id)], ChildContent = body,
        };

        DnetTimelineItem Item(string title, DnetTimelineItemStatus status, string label, string timestamp, string? dateTime, string id, string body,
            Slot? bullet = null, Slot? opposite = null) => new()
        {
            Title = new(() => s[title]), Status = status, StatusLabel = new(() => s[label]), Timestamp = new(() => timestamp.Contains(".") ? s[timestamp] : timestamp),
            DateTime = dateTime, Attributes = [Id(id)], ChildContent = new Slot(() => P(s.T(body))), BulletContent = bullet, OppositeContent = opposite,
        };

        Slot Milestone(string tag, string title, string detail) => new(() => Div(Class("timeline-milestone"),
            Span(Class("timeline-tag"), s.T(tag)), Strong(s.T(title)), Span(s.T(detail))));

        return new DemoPage
        {
            Id = "demo-timeline",
            Title = () => s["Timeline.Timeline"],
            Category = () => s["Timeline.StoriesAndProcesses"],
            Description = () => s["Timeline.GiveContextToEveryMomentFollowAnOrder"],
            Badge = () => s["Timeline.MomentsStatesPeople"],
            ChildContent = new Slot(() => Spread(
                new DemoCard
                {
                    Id = "timeline-order-card", Title = () => s["Timeline.YourOrderStepByStep"], Eyebrow = () => s["Timeline.Order2048"],
                    Description = () => s["Timeline.AClearViewOfWhatHasHappenedWhat"],
                    ChildContent = new Slot(() => Div(Class("timeline-order-layout"),
                        Div(Class("timeline-order-story"),
                            new DnetTimeline
                            {
                                AriaLabel = new(() => s["Timeline.Order2048Tracking"]), Attributes = [Id("timeline-default")],
                                ChildContent = new Slot(() => Spread(
                                    Order(0, "Timeline.OrderConfirmed", new(() => s["Common.Oct160915"]), "2026-10-16T09:15:00+02:00", "timeline-confirmed",
                                        new Slot(() => P(s.T("Timeline.WeReceivedYourOrderAndThePaymentWas")))),
                                    Order(1, "Timeline.PreparingYourPackage", new(() => s["Common.Oct161030"]), "2026-10-16T10:30:00+02:00", "timeline-preparing",
                                        new Slot(() => Spread(
                                            P(Text(() => s.Text(stage.Value > 1 ? "Productos revisados y paquete listo para salir del almacén." : "Estamos reuniendo tus productos y preparando todo para el envío."))),
                                            A(DemoText.AppHref("/PillTabs"), Id("timeline-event-link"), Class("timeline-related-link"), s.T("Timeline.ExploreOtherWaysToOrganizeStates"))))),
                                    Order(2, "Timeline.OnTheWay", new(() => stage.Value >= 2 ? s.Text("16 oct · 15:30") : s.Text("Próxima actualización")),
                                        new(() => stage.Value >= 2 ? "2026-10-16T15:30:00+02:00" : null), "timeline-shipping",
                                        new Slot(() => P(Text(() => s.Text(stage.Value > 2 ? "Tu paquete ha llegado al centro de reparto de destino." : stage.Value == 2 ? "Tu paquete ya ha salido del almacén y está en camino." : "Te avisaremos cuando el paquete salga del almacén."))))),
                                    Order(3, "Timeline.Delivery", new(() => stage.Value == 4 ? s.Text("17 oct · 10:15") : s.Text("17 oct · de 09:00 a 14:00")),
                                        new(() => stage.Value == 4 ? "2026-10-17T10:15:00+02:00" : null), "timeline-delivery",
                                        new Slot(() => P(Text(() => s.Display(stage.Value == 4 ? "Pedido entregado. Todo listo para disfrutar de tus productos." : "El último paso: recibir tu pedido en la dirección que has elegido."))))))),
                            }),
                        El("aside", Class("timeline-order-details"), Attr("aria-labelledby", "timeline-order-details-title"),
                            Span(Class("timeline-tag"), s.T("Timeline.InteractiveExample")),
                            H3(Id("timeline-order-details-title"), s.T("Timeline.EverythingUnderControl")),
                            El("dl", Class("timeline-order-facts"),
                                Div(El("dt", s.T("Timeline.OrderStatus")), El("dd", Id("timeline-order-state"), Text(() => s.Display(OrderState())))),
                                Div(El("dt", s.T("Timeline.ExpectedDelivery")), El("dd", s.T("Timeline.October1709001400"))),
                                Div(El("dt", s.T("Timeline.Method")), El("dd", s.T("Timeline.HomeDelivery")))),
                            Div(Class("timeline-progress"),
                                Label(Attr("for", "timeline-order-progress"), Text(() => s.Format("Common.0Of4StepsCompleted", stage.Value))),
                                El("progress", Id("timeline-order-progress"), Attr("max", "4"), Attr("value", () => stage.Value.ToString()), Text(() => s.Format("Common.0Of4", stage.Value)))),
                            Div(Class("demo-actions"),
                                new DnetButton { Attributes = [Id("timeline-advance"), Disabled(() => stage.Value == 4)], OnClick = () => { if (stage.Value < 4) stage.Value++; }, ChildContent = new Slot(() => Text(() => s.Display(NextAction()))) },
                                new DnetButton { Variant = DnetButtonVariant.Outlined, Attributes = [Id("timeline-reset"), Disabled(() => stage.Value == 1)], OnClick = () => stage.Value = 1, ChildContent = s.TS("Timeline.Reset") }),
                            P(Class("demo-status"), s.T("Timeline.AdvanceTheExampleToSeeTheOrderChange"))))),
                    Footer = new Slot(() => Span(Id("timeline-order-value"), Class("demo-value"), Attr("role", "status"), Text(() => s.Format("Common.0Of4StepsCompleted1", stage.Value, s.Text(OrderState()))))),
                },
                new DemoCard
                {
                    Id = "timeline-project-card", Title = () => s["Timeline.AGrowingProject"], Eyebrow = () => s["Timeline.ProjectMilestones"],
                    Description = () => s["Timeline.ASharedStoryWithRoomForAchievementsAnd"],
                    ChildContent = new Slot(() => new DnetTimeline
                    {
                        Alignment = DnetTimelineAlignment.Alternate, AriaLabel = new(() => s["Timeline.ProjectHistory"]), Attributes = [Id("timeline-alternate")],
                        ChildContent = new Slot(() => Spread(
                            Item("Timeline.TheFirstIdea", DnetTimelineItemStatus.Completed, "Timeline.Completed", "Common.January12", "2026-01-12", "timeline-alternate-first",
                                "Timeline.ASmallTeamImaginedAnEasierWayTo", opposite: Milestone("Timeline.January2026", "Timeline.DiscoverTheProblem", "Timeline.ProductAndDesignFirstProposal")),
                            Item("Timeline.APlaceForEveryone", DnetTimelineItemStatus.Current, "Timeline.InProgress", "Common.October16", "2026-10-16", "timeline-alternate-second",
                                "Timeline.WeTryTheFirstExperiencesWithThePeople", opposite: Milestone("Timeline.October2026", "Timeline.ListenAndImprove", "Timeline.ExperienceTeamUserResearch")),
                            Item("Timeline.TheNextChapter", DnetTimelineItemStatus.Pending, "Timeline.Pending", "Common.NextMilestone", null, "timeline-alternate-third",
                                "Timeline.WeWillOpenTheDoorToNewIdeas", opposite: Milestone("Timeline.ComingNext", "Timeline.ShareTheResult", "Timeline.TheWholeTeamNextLaunch")))),
                    }),
                    Footer = new Slot(() => Span(Class("demo-info"), s.T("Timeline.OneCompletedMilestoneOneInProgressAndA"))),
                },
                Div(Class("demo-grid"),
                    new DemoCard
                    {
                        Id = "timeline-activity-card", Title = () => s["Timeline.ThePeopleBehindTheChange"], Eyebrow = () => s["Timeline.TeamActivity"],
                        Description = () => s["Timeline.CustomMarkersGiveEachUpdateAnIdentityEvery"],
                        ChildContent = new Slot(() => new DnetTimeline
                        {
                            Alignment = DnetTimelineAlignment.End, AriaLabel = new(() => s["Timeline.TeamActivity"]), Attributes = [Id("timeline-end")],
                            ChildContent = new Slot(() => Spread(
                                Item("Timeline.AnaUpdatedTheProposal", DnetTimelineItemStatus.Completed, "Timeline.Completed", "Common.Oct161010", "2026-10-16T10:10:00+02:00", "timeline-activity-ana",
                                    "Timeline.TheNewSketchesAreReadyToShareWith", bullet: s.TS("Timeline.A")),
                                Item("Timeline.LucasIsReviewingTheDetails", DnetTimelineItemStatus.Current, "Timeline.InProgress", "Common.Oct161030", "2026-10-16T10:30:00+02:00", "timeline-activity-lucas",
                                    "Timeline.AFinalLookBeforeTheNextStep", bullet: s.TS("Timeline.L")),
                                Item("Timeline.MarinaWillPrepareTheLaunch", DnetTimelineItemStatus.Pending, "Timeline.Pending", "Common.NextReview", null, "timeline-activity-marina",
                                    "Timeline.TheNextMeetingWillHelpUsShareThe", bullet: s.TS("Timeline.M")))),
                        }),
                        Footer = new Slot(() => Span(Class("demo-info"), s.T("Timeline.ThreePeopleOneSharedStory"))),
                    },
                    new DemoCard
                    {
                        Id = "timeline-direction-card", Title = () => s["Timeline.TheSameStoryInAnotherDirection"], Eyebrow = () => s["Timeline.RightToLeftReading"],
                        Description = () => s["Timeline.ThisArabicRequestKeepsTheEventOrderAnd"],
                        ChildContent = new Slot(() => new DnetTimeline
                        {
                            AriaLabel = new(() => s["Common.RequestTracking"]), Attributes = [Attr("dir", "rtl"), Attr("lang", () => s.Culture.Language), Id("timeline-rtl")],
                            ChildContent = new Slot(() => Spread(
                                Item("Common.RequestReceived", DnetTimelineItemStatus.Completed, "Common.Completed", "09:00", "2026-10-16T09:00:00+02:00", "timeline-rtl-received", "Common.AllDocumentsHaveArrivedWeCanStartTheReview"),
                                Item("Common.ReviewInProgress", DnetTimelineItemStatus.Current, "Common.InProgress", "10:45", "2026-10-16T10:45:00+02:00", "timeline-rtl-review", "Common.TheTeamIsCheckingTheInformationBeforeReplying"),
                                Item("Common.FinalDecision", DnetTimelineItemStatus.Pending, "Common.Pending2", "Common.NextUpdate", null, "timeline-rtl-resolution", "Common.YouWillReceiveConfirmationWhenYourRequestHasBeen"))),
                        }),
                        Footer = new Slot(() => Span(Class("demo-info"), s.T("Timeline.EventsKeepTheirOrderInEveryDirection"))),
                    }))),
        }.Render();
    }
}
