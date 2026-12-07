using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.Select;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Toast.Infrastructure.Enums;
using Dnet.NetWasm.Components.Toast.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Toast.Infrastructure.Models;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// /Toast — port of samples/Dnet.Shared/Pages/Toast.razor: one notification with actions, then a stack of four
/// with one queued.
/// </summary>
public sealed class ToastPage : Component
{
    private static readonly string[] Types = ["Information", "Success", "Warning", "Danger"];

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var toasts = Inject<IToastService>();
        var type = new Signal<string>("Information");
        var status = new Signal<string>("No notification actions yet");
        var stackStatus = new Signal<string>("Ready to send a batch");
        var disposed = false;

        static ToastType Parse(string value) => value switch
        {
            "Success" => ToastType.Success,
            "Warning" => ToastType.Warning,
            "Danger" => ToastType.Danger,
            "Information" => ToastType.Information,
            _ => throw new ArgumentOutOfRangeException(nameof(value), value, null),
        };

        static string Name(ToastType value) => value switch
        {
            ToastType.Success => "Success",
            ToastType.Warning => "Warning",
            ToastType.Danger => "Danger",
            ToastType.Information => "Information",
            _ => throw new ArgumentOutOfRangeException(nameof(value), value, null),
        };

        (string Title, string Text, string Action) Message() => Parse(type.Value) switch
        {
            ToastType.Success => ("Settings saved", "Your workspace preferences are up to date.", "Undo"),
            ToastType.Warning => ("Storage is almost full", "Review your files to keep space for your next project.", "Review files"),
            ToastType.Danger => ("Upload interrupted", "Your connection changed. The original file is still safe.", "Try again"),
            _ => ("Your report is ready", "The latest activity report is ready to review.", "View report"),
        };

        Task RecordAction(string action)
        {
            if (!disposed) Scheduler.Batch(() => status.Value = "Action completed: " + action);
            return Task.CompletedTask;
        }

        void ShowToast()
        {
            var message = Message();
            status.Value = type.Value + " notification opened · choose " + message.Action;
            toasts.Show(new ToastConfig
            {
                TextLocalizer = s.Text,
                Title = message.Title, Text = message.Text, ToastType = Parse(type.Value),
                ToastPostion = ToastPostion.BottomRight, Duration = 8000,
                Actions = [new ToastAction { Label = message.Action, OnClick = () => RecordAction(message.Action) }, new ToastAction { Label = "Dismiss", Quiet = true, OnClick = () => RecordAction("Dismissed") }],
            });
        }

        void ShowToastStack()
        {
            foreach (var toastType in new[] { ToastType.Success, ToastType.Information, ToastType.Warning, ToastType.Danger })
            {
                toasts.Show(new ToastConfig { TextLocalizer = s.Text, Title = Name(toastType) + " notification", Text = "One place for every update, without covering your work.", ToastType = toastType, ToastPostion = ToastPostion.BottomRight, Duration = 12000, MaxVisible = 4 });
            }

            toasts.Show(new ToastConfig { TextLocalizer = s.Text, Title = "The next update", Text = "This notification waited until there was room in the stack.", ToastType = ToastType.Information, ToastPostion = ToastPostion.BottomRight, Duration = 12000, MaxVisible = 4 });
            stackStatus.Value = "Batch sent · four visible notifications and one queued";
        }

        OnCleanup(() => disposed = true);

        static Node Tone(string tone, string titleKey, string typeKey, SampleLocalizer s) =>
            Div(Span(Class("toast-tone is-" + tone)), Strong(s.T(titleKey)), Small(s.T(typeKey)));

        return new DemoPage
        {
            Id = "demo-toast",
            Title = () => s["Toast.Toast"],
            Category = () => s["Toast.ComponentsFeedback"],
            Description = () => s["Toast.KeepPeopleInformedWithTimelyMessagesAndA"],
            Badge = () => s["Toast.FourMessageTypes"],
            ChildContent = new Slot(() => Div(Class("demo-grid"),
                new DemoCard
                {
                    Id = "toast-basic", Title = () => s["Toast.TheRightMessageForTheMoment"], Eyebrow = () => s["Toast.01Notification"], Description = () => s["Toast.ChooseAToneAndOpenANotificationIts"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Div(Class("toast-message-preview demo-preview"),
                            Span(Class("toast-preview-icon"), Attr("aria-hidden", "true"),
                                SvgEl("svg", Attr("width", "24"), Attr("height", "24"), Attr("viewBox", "0 0 24 24"), Attr("fill", "none"), Attr("stroke", "currentColor"), Attr("stroke-width", "1.6"),
                                    SvgEl("path", Attr("d", "M18 8a6 6 0 0 0-12 0c0 7-3 7-3 9h18c0-2-3-2-3-9Z")), SvgEl("path", Attr("d", "M10 21h4")))),
                            Div(Strong(Text(() => s.Display(Message().Title))), P(Text(() => s.Display(Message().Text))))),
                        Html.Form(OnSubmit(_ => { }), new DnetFormField
                        {
                            Label = new(() => s["Toast.ToastType"]),
                            ChildContent = new Slot(() => new DnetSelect<string, string>
                            {
                                Value = type, Items = new List<string>(Types), DisplayValueConverter = t => s.Text(t), ValueConverter = t => t,
                                ResponsiveLabel = new(() => s["Toast.ToastType"]),
                            }.Render()),
                        }),
                        Div(Class("demo-actions"), new DnetButton { OnClick = ShowToast, Attributes = [Id("toast-show")], ChildContent = s.TS("Toast.ShowToast") }),
                        P(Class("demo-muted"), s.T("Toast.TheMessageStaysVisibleForEightSecondsHover")))),
                    Footer = new Slot(() => P(Id("toast-action-result"), Class("toast-status"), Attr("role", "status"), Text(() => s.Display(status.Value)))),
                },
                new DemoCard
                {
                    Id = "toast-stack", Title = () => s["Toast.ACalmPlaceForBusyMoments"], Eyebrow = () => s["Toast.02StackingQueue"], Description = () => s["Toast.SendFiveNotificationsTogetherFourAppearFirstWith"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Div(Class("toast-stack-preview demo-preview"), Attr("aria-hidden", "true"),
                            Tone("success", "Toast.ReportReady", "Toast.Success", s),
                            Tone("info", "Toast.NewActivity", "Toast.Information", s),
                            Tone("warning", "Toast.ReviewNeeded", "Toast.Warning", s),
                            Tone("danger", "Toast.UploadFailed", "Toast.Danger", s),
                            P(s.T("Toast.1NotificationInTheQueue"))),
                        Div(Class("demo-actions"), new DnetButton { OnClick = ShowToastStack, Attributes = [Id("toast-show-stack")], ChildContent = s.TS("Toast.ShowToastStack") }),
                        P(Class("demo-muted"), s.T("Toast.DismissAnyMessageToRevealTheNextOne")))),
                    Footer = new Slot(() => Span(Id("toast-stack-result"), Attr("role", "status"), Text(() => s.Display(stackStatus.Value)))),
                })),
        }.Render();
    }
}
