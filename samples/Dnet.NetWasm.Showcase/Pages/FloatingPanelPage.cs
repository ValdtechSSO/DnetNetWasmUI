using System.Collections.Generic;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.Select;
using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Enums;
using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.FloatingPanel.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// /FloatingPanel — port of samples/Dnet.Shared/Pages/FloatingPanel.razor: the profile editor docked to an edge.
/// </summary>
public sealed class FloatingPanelPage : Component
{
    private static readonly string[] Positions = ["Right", "Left", "Top", "Bottom"];

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var panels = Inject<IFloatingPanelService>();
        var position = new Signal<string>("Right");
        var result = new Signal<string>("No changes yet");
        OverlayReference? reference = null;
        var disposed = false;

        string PlacementClass() => position.Value switch
        {
            "Left" => "is-left",
            "Top" => "is-top",
            "Bottom" => "is-bottom",
            _ => "is-right",
        };

        void PanelClosed(OverlayResult closed)
        {
            if (reference is not null) reference.Close -= PanelClosed;
            reference = null;
            if (disposed) return;
            result.Value = closed.CloseReason == CloseReason.Ok ? "Saved: " + closed.ComponentData : "Panel dismissed · no changes saved";
        }

        void ShowFloatingPanel()
        {
            if (reference?.IsAttached == true) return;
            var placement = position.Value switch
            {
                "Left" => FloatingPanelPostion.TopLeft,
                "Top" => FloatingPanelPostion.TopCenter,
                "Bottom" => FloatingPanelPostion.BottomCenter,
                _ => FloatingPanelPostion.TopRight,
            };

            // As in the Blazor page: a side panel takes the full height (no Height: 100vh flush with the top,
            // capped to the viewport less 32px, with 16px above and below); top and bottom panels are 560px.
            var isSidePanel = placement is FloatingPanelPostion.TopLeft or FloatingPanelPostion.TopRight;
            int? height = isSidePanel ? null : 560;
            var panelStyle = "max-width:calc(100vw - 32px);max-height:calc(100dvh - 32px);" + (isSidePanel ? "margin-top:16px;" : string.Empty);
            reference = panels.Show(r => new ProfileEditorContent { Reference = r, Floating = true }.Render(), new FloatingPanelConfig
            {
                Postion = placement, Width = 440, Height = height, FloatingPanelClass = "showcase-profile-floating-panel",
                OffsetTop = 16, OffsetBottom = 16, OffsetLeft = 16, OffsetRight = 16,
                HasBackdrop = true, HasTransparentBackdrop = false,
                Role = "dialog", AriaLabelledBy = "showcase-profile-heading", TrapFocus = true,
                InitialFocusSelector = "#showcase-profile-name",
                PanelStyle = panelStyle,
            });
            reference.Close += PanelClosed;
        }

        OnCleanup(() =>
        {
            disposed = true;
            if (reference is null) return;
            reference.Close -= PanelClosed;
            reference.Dispose();
        });

        return new DemoPage
        {
            Id = "demo-floating-panel",
            Title = () => s["FloatingPanel.FloatingPanel"],
            Category = () => s["ConnectedPanel.ComponentsOverlays"],
            Description = () => s["FloatingPanel.MakeRoomForAFocusedTaskWhileKeeping"],
            Badge = () => s["FloatingPanel.FlexiblePlacement"],
            ChildContent = new Slot(() => Div(Class("demo-grid"),
                new DemoCard
                {
                    Id = "floating-panel-basic", Title = () => s["FloatingPanel.AnEditorAtYourSide"], Eyebrow = () => s["FloatingPanel.01Placement"], Description = () => s["FloatingPanel.ChooseAnEdgeThenOpenTheSameProfile"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Div(Class("floating-placement-demo demo-preview"), Attr("aria-hidden", "true"),
                            Div(Class("floating-placement-canvas"), Span(), Span(), Span(),
                                Div(Class(() => "floating-placement-panel " + PlacementClass()), El("i"), El("i"), El("i"))),
                            Span(Text(() => s.Format("Common.0Placement", s.Text(position.Value))))),
                        Html.Form(OnSubmit(_ => { }), new DnetFormField
                        {
                            Label = new(() => s["FloatingPanel.PanelPosition"]),
                            ChildContent = new Slot(() => new DnetSelect<string, string>
                            {
                                Value = position, Items = new List<string>(Positions), DisplayValueConverter = p => s.Text(p), ValueConverter = p => p,
                                ResponsiveLabel = new(() => s["FloatingPanel.PanelPosition"]),
                            }.Render()),
                        }),
                        Div(Class("demo-actions"), new DnetButton { OnClick = ShowFloatingPanel, Attributes = [Id("floating-panel-open")], ChildContent = s.TS("FloatingPanel.ShowPanel") }))),
                    Footer = new Slot(() => Div(Id("floating-panel-result"), Class("demo-value"), Attr("role", "status"),
                        Span(Class("demo-muted"), s.T("Dialog.LatestResult")), Strong(Text(() => s.Display(result.Value))))),
                },
                new DemoCard
                {
                    Id = "floating-panel-guide", Title = () => s["FloatingPanel.SpaceForTheTask"], Eyebrow = () => s["ConnectedPanel.02Interaction"], Description = () => s["FloatingPanel.UseAFloatingPanelForDetailsThatBelong"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Div(Class("demo-info"), Strong(s.T("FloatingPanel.OneEditorFourPositions")), P(s.T("FloatingPanel.MoveBetweenLeftRightTopAndBottomPlacement"))),
                        Div(Class("demo-info"), Strong(s.T("FloatingPanel.AClearOutcome")), P(s.T("FloatingPanel.SaveProfileReturnsTheEditedDetailsHereCancel"))),
                        Div(Class("demo-info"), Strong(s.T("FloatingPanel.ComfortableOnSmallerScreens")), P(s.T("FloatingPanel.TheEditorStaysWithinTheViewportAndScrolls"))))),
                })),
        }.Render();
    }
}
