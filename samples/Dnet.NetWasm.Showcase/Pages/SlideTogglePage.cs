using Dnet.NetWasm.Components.SlideToggle;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/SlideToggle — port of samples/Dnet.Shared/Pages/SlideToggle.razor.</summary>
public sealed class SlideTogglePage : Component
{
    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var notifications = new Signal<bool>(false);
        var automaticUpdates = new Signal<bool>(true);
        var fullWidth = new Signal<bool>(false);
        var disabled = new Signal<bool>(true);
        var lensNotifications = new Signal<bool>(false);
        var lensAutomaticUpdates = new Signal<bool>(true);
        var lensDisabled = new Signal<bool>(true);
        string State(bool value) => s.Text(value ? "on" : "off");

        Node Option(DnetSlideToggle toggle, string label, string info)
        {
            toggle.ChildContent = new Slot(() => Text(() => s[label]));
            return Div(Div(Class("demo-option-row"), toggle), P(Class("demo-info"), Text(() => s[info])));
        }

        return new DemoPage
        {
            Id = "demo-slide-toggle",
            Title = () => s["SlideToggle.SlideToggle"],
            Category = () => s["SlideToggle.SelectionControls"],
            Description = () => s["SlideToggle.TurnASettingOnOrOffWithA"],
            Badge = () => s["SlideToggle.InstantSettings"],
            ChildContent = new Slot(() => Div(Class("demo-grid"),
                new DemoCard
                {
                    Id = "toggle-preferences",
                    Title = () => s["SlideToggle.WorkspacePreferences"],
                    Description = () => s["SlideToggle.TheseSettingsTakeEffectAsSoonAsYou"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Option(new DnetSlideToggle { Value = notifications, Attributes = [Id("toggle-notifications")] }, "SlideToggle.Notifications", "SlideToggle.ReceiveANotificationWhenSomeoneMentionsYou"),
                        Option(new DnetSlideToggle { Value = automaticUpdates, TextPlacedBefore = true, Attributes = [Id("toggle-updates")] }, "SlideToggle.AutomaticUpdates", "SlideToggle.KeepYourWorkspaceUpToDateAutomatically"))),
                    Footer = new Slot(() => Span(Id("toggle-preferences-state"), Class("demo-value"), Attr("role", "status"),
                        Text(() => s.Format("Common.Notifications0AutomaticUpdates1", State(notifications.Value), State(automaticUpdates.Value))))),
                },
                new DemoCard
                {
                    Title = () => s["SlideToggle.SettingsRow"],
                    Description = () => s["SlideToggle.AFullWidthSwitchKeepsTheSettingName"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Option(new DnetSlideToggle { Value = fullWidth, FullWidth = true, Attributes = [Id("toggle-full-width")] }, "SlideToggle.CompactWorkspace", "SlideToggle.UseADenserLayoutForYourWorkspace"),
                        Option(new DnetSlideToggle { Value = disabled, Disabled = true, Attributes = [Id("toggle-disabled")] }, "SlideToggle.AccountProtection", "SlideToggle.ManagedByYourOrganizationAndAlwaysEnabled"))),
                    Footer = new Slot(() => Span(Class("demo-value"), Attr("role", "status"),
                        Text(() => s.Format("Common.CompactWorkspace0AccountProtectionOn", State(fullWidth.Value))))),
                },
                new DemoCard
                {
                    Title = () => s["SlideToggle.ClearImmediateFeedback"],
                    Description = () => s["SlideToggle.UseASwitchForAnIndependentSettingThat"],
                    ChildContent = new Slot(() => Ul(Class("demo-bullets"),
                        Li(Text(() => s["SlideToggle.ClickTheLabelOrPressSpaceWhileThe"])),
                        Li(Text(() => s["SlideToggle.DescribeTheSettingItselfSoTheLabelWorks"])),
                        Li(Text(() => s["SlideToggle.ExplainWhyASettingIsDisabledBesideThe"])))),
                },
                new DemoCard
                {
                    Id = "toggle-lens",
                    Title = () => s["SlideToggle.LensVariant"],
                    Description = () => s["SlideToggle.TheLensVariantTintsTheTrackAndTurns"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Option(new DnetSlideToggle { Value = lensNotifications, Variant = DnetSlideToggleVariant.Lens }, "SlideToggle.Notifications", "SlideToggle.ReceiveANotificationWhenSomeoneMentionsYou"),
                        Option(new DnetSlideToggle { Value = lensAutomaticUpdates, Variant = DnetSlideToggleVariant.Lens, TextPlacedBefore = true }, "SlideToggle.AutomaticUpdates", "SlideToggle.KeepYourWorkspaceUpToDateAutomatically"),
                        Option(new DnetSlideToggle { Value = lensDisabled, Variant = DnetSlideToggleVariant.Lens, Disabled = true }, "SlideToggle.AccountProtection", "SlideToggle.ManagedByYourOrganizationAndAlwaysEnabled"))),
                    Footer = new Slot(() => Span(Class("demo-value"), Attr("role", "status"),
                        Text(() => s.Format("Common.Notifications0AutomaticUpdates1", State(lensNotifications.Value), State(lensAutomaticUpdates.Value))))),
                })),
        }.Render();
    }
}
