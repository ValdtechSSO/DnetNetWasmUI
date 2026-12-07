using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Checkbox;
using Dnet.NetWasm.Components.Dialog.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Dialog.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/Dialog — port of samples/Dnet.Shared/Pages/Dialog.razor: a profile editor in a modal dialog.</summary>
public sealed class DialogPage : Component
{
    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var dialogs = Inject<IDialogService>();
        var requireAction = new Signal<bool>(false);
        var result = new Signal<string>("No changes yet");
        OverlayReference? reference = null;
        var disposed = false;

        void DialogClosed(OverlayResult closed)
        {
            if (reference is not null) reference.Close -= DialogClosed;
            reference = null;
            if (disposed) return;
            result.Value = closed.CloseReason == CloseReason.Ok ? "Saved: " + closed.ComponentData : "Editor dismissed · no changes saved";
        }

        void ShowDialog()
        {
            if (reference?.IsAttached == true) return;
            reference = dialogs.Open(r => new ProfileEditorContent { Reference = r }.Render(), new DialogConfig
            {
                TextLocalizer = s.Text,
                Title = "Edit profile", Width = "520px", Height = "auto",
                MaxWidth = "calc(100vw - 32px)", MaxHeight = "calc(100dvh - 32px)",
                DisableBackdropClick = requireAction.Value, InitialFocusSelector = "#showcase-profile-name",
            });
            reference.Close += DialogClosed;
        }

        OnCleanup(() =>
        {
            disposed = true;
            if (reference is null) return;
            reference.Close -= DialogClosed;
            reference.Dispose();
        });

        return new DemoPage
        {
            Id = "demo-dialog",
            Title = () => s["Dialog.Dialog"],
            Category = () => s["Toast.ComponentsFeedback"],
            Description = () => s["Dialog.BringAFocusedTaskToTheForegroundThen"],
            Badge = () => s["Dialog.ModalOverlay"],
            ChildContent = new Slot(() => Div(Class("demo-grid"),
                new DemoCard
                {
                    Id = "dialog-basic", Title = () => s["Dialog.AMomentToFocus"], Eyebrow = () => s["Dialog.01ProfileEditor"], Description = () => s["Dialog.OpenAProfileEditorMakeAChangeAnd"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Div(Class("dialog-profile demo-preview"),
                            Span(Class("dialog-avatar"), Attr("aria-hidden", "true"), s.T("Dialog.TM")),
                            Div(Strong(s.T("Dialog.TaylorMorgan")), Span(s.T("Dialog.ProductDesigner")), Small("taylor.morgan@example.com"))),
                        Div(Class("demo-option-row dialog-option"),
                            new DnetInputCheckbox
                            {
                                Value = requireAction, Attributes = [Id("dialog-require-action")],
                                ChildContent = new Slot(() => Span(Class("dialog-option-text"), Strong(s.T("Dialog.RequireAnExplicitAction")), Small(s.T("Dialog.KeepTheDialogOpenWhenTheBackdropIs")))),
                            }),
                        Div(Class("demo-actions"), new DnetButton { OnClick = ShowDialog, Attributes = [Id("dialog-open")], ChildContent = s.TS("Dialog.ShowDialog") }))),
                    Footer = new Slot(() => Div(Id("dialog-result"), Class("demo-value"), Attr("role", "status"),
                        Span(Class("demo-muted"), s.T("Dialog.LatestResult")), Strong(Text(() => s.Display(result.Value))))),
                },
                new DemoCard
                {
                    Id = "dialog-guide", Title = () => s["Dialog.ACompleteConversation"], Eyebrow = () => s["ConnectedPanel.02Interaction"], Description = () => s["Dialog.UseADialogForAShortTaskThat"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Div(Class("demo-info"), Strong(s.T("Dialog.Open")), P(s.T("Dialog.TheEditorReceivesItsOwnCopyOfThe"))),
                        Div(Class("demo-info"), Strong(s.T("Dialog.CompleteOrDismiss")), P(s.T("Dialog.SaveReturnsTheUpdatedDetailsCancelTheClose"))),
                        Div(Class("demo-info"), Strong(s.T("Dialog.ContinueWhereYouLeftOff")), P(s.T("Dialog.FocusReturnsToTheOpeningButtonWhenThe"))))),
                })),
        }.Render();
    }
}
