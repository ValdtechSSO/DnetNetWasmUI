using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Skeleton;
using Dnet.NetWasm.Showcase.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/Skeleton — port of samples/Dnet.Shared/Pages/Skeleton.razor (same ids and inline styles).</summary>
public sealed class SkeletonPage : Component
{
    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var loading = new Signal<bool>(true);
        var note = new Signal<string>("Un fin de semana para descubrir algo nuevo");
        var saved = new Signal<int>(0);

        return Div(Class("container-fluid"), Style("padding-top: 10px;"),
            Div(Class("dnet-page-content-left-margin dnet-m-t-20"), Style("max-width: 800px;"),
                H1(Class("dnet-app-comp-name"), Text(() => s["Skeleton.Skeleton"])),
                P(Text(() => s["Skeleton.PreviewTheContentLayoutWhileDataIsLoading"])),
                Section(Class("dnet-m-t-20"), Attr("aria-labelledby", "skeleton-shapes-title"),
                    Style("padding: 24px; border-radius: 12px; background: var(--dnet-sys-surface); border: 1px solid var(--dnet-sys-border);"),
                    H2(Id("skeleton-shapes-title"), Style("font-size: 1.125rem; margin-top: 0;"), Text(() => s["Skeleton.AProfileAboutToAppear"])),
                    Div(Style("display: flex; align-items: center; gap: 16px;"),
                        new DnetSkeleton { Height = "64px", Width = "140px", Circle = true, Attributes = [Id("skeleton-circle")] },
                        Div(Style("flex: 1; min-width: 0;"),
                            new DnetSkeleton { Height = "12px", Width = "65%", Attributes = [Id("skeleton-placeholder")] },
                            new DnetSkeleton { Height = "10px", Attributes = [Style("margin-top: 12px;")] },
                            new DnetSkeleton { Height = "10px", Width = "80%", Attributes = [Style("margin-top: 8px;")] })),
                    new DnetSkeleton { Height = "110px", Attributes = [Style("--dnet-skeleton-border-radius: 10px; margin-top: 20px;")] }),
                Section(Class("dnet-m-t-20"), Attr("aria-labelledby", "skeleton-content-title"),
                    H2(Id("skeleton-content-title"), Style("font-size: 1.125rem;"), Text(() => s["Skeleton.FromLoadingStateToContent"])),
                    new DnetButton
                    {
                        Variant = DnetButtonVariant.Outlined,
                        Attributes = [Id("skeleton-loading-toggle")],
                        OnClick = () => loading.Value = !loading.Value,
                        ChildContent = new Slot(() => Text(() => s.Display(loading.Value ? "Mostrar contenido" : "Simular carga"))),
                    },
                    P(Id("skeleton-loading-status"), Attr("role", "status"), Text(() => s.Display(loading.Value ? "Cargando el perfil…" : "Perfil disponible"))),
                    Div(Style("width: 128px; margin-bottom: 16px;"),
                        new DnetSkeleton
                        {
                            Circle = true, Height = "50%", Visible = loading, Attributes = [Id("skeleton-circle-wrapped")],
                            ChildContent = new Slot(() => Div(
                                Style("display: flex; align-items: center; justify-content: center; width: 64px; height: 64px; border-radius: 50%; color: var(--dnet-sys-on-primary); background: var(--dnet-sys-primary-emphasis); font-weight: 700;"),
                                Text(() => s["Skeleton.AL"]))),
                        }),
                    new DnetSkeleton
                    {
                        Visible = loading,
                        Attributes = [Id("skeleton-wrapped"), Style("--dnet-skeleton-border-radius: 12px;")],
                        ChildContent = new Slot(() => Div(
                            Style("padding: 24px; border: 1px solid var(--dnet-sys-border); border-radius: 12px; background: var(--dnet-sys-surface);"),
                            El("h3", Style("font-size: 1rem; margin: 0 0 8px;"), Text(() => s["Skeleton.YourNextProject"])),
                            P(Style("margin: 0 0 16px;"), Text(() => s["Skeleton.WriteAnIdeaItWillStayHereAfter"])),
                            Label(Attr("for", "skeleton-state-input"), Style("display: block; margin-bottom: 6px;"), Text(() => s["Skeleton.AnIdeaToRemember"])),
                            Input(Id("skeleton-state-input"), Spread(Bind(note)),
                                Style("width: 100%; box-sizing: border-box; padding: 10px; color: var(--dnet-sys-on-surface); background: var(--dnet-sys-surface); border: 1px solid var(--dnet-sys-border-strong); border-radius: 4px;")),
                            new DnetButton { Attributes = [Id("skeleton-content-action"), Style("margin-top: 12px;")], OnClick = () => saved.Value++, ChildContent = new Slot(() => Text(() => s["Skeleton.SaveIdea"])) },
                            P(Id("skeleton-action-count"), Style("margin: 8px 0 0;"), Text(() => s.Format("Common.SavedIdeas0", saved.Value))))),
                    }),
                Section(Class("dnet-m-t-20"), Attr("aria-labelledby", "skeleton-static-title"), Attr("dir", "rtl"),
                    H2(Id("skeleton-static-title"), Style("font-size: 1rem;"), Text(() => s["Skeleton.WithoutAnimationToo"])),
                    new DnetSkeleton { Animate = false, Height = "14px", Width = "75%", Attributes = [Id("skeleton-static")] },
                    new DnetSkeleton { Animate = false, Height = "14px", Width = "55%", Attributes = [Style("margin-top: 10px;")] })));
    }
}
