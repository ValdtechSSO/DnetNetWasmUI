using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Components.Toast;
using Dnet.NetWasm.Components.Toast.Infrastructure.Enums;
using Dnet.NetWasm.Components.Toast.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.Toast.Infrastructure.Models;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

public class ToastTests
{
    private sealed class Page : Component
    {
        public IToastService Toasts = null!;

        protected override Node Build()
        {
            Toasts = Inject<IToastService>();
            return Div(new DnetOverlay { BaseZindex = 1100 });
        }
    }

    private static (TestRenderer R, Page P) Render()
    {
        var page = new Page();
        var r = TestRenderer.Render(page, new Services().AddDnet());
        r.Viewport = new Rect(0, 0, 1280, 800);
        r.DispatchWindow(new DomEvent("resize"));   // a desktop window, as the overlay container measures it
        return (r, page);
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(10);
            Scheduler.Flush();
        }
    }

    [Fact]
    public void The_progress_bar_animation_end_does_not_close_the_toast_as_in_Dnet_Blazor()
    {
        // Dnet.Blazor 6.2.1 renders @onanimationend as a literal attribute (Blazor has no such event):
        // only the timer closes a toast (blockers.md, B-10).
        var (r, page) = Render();
        using var _ = r;
        page.Toasts.Show(new ToastConfig { Title = "Bar", Duration = 60000 });
        Scheduler.Flush();
        r.Dispatch(r.Find(".dnet-toast__progress-bar"), new DomEvent("animationend"));
        Scheduler.Flush();
        Assert.Equal("open", r.Find(".dnet-toast").GetAttribute("data-state"));
    }

    [Fact]
    public void A_stack_renders_live_regions_and_the_toast_markup()
    {
        var (r, page) = Render();
        using var _ = r;
        page.Toasts.Show(new ToastConfig { Title = "Guardado", Text = "Todo bien", ToastType = ToastType.Success, Duration = 0 });
        page.Toasts.Show(new ToastConfig { Title = "Cuidado", ToastType = ToastType.Danger, Duration = 0 });
        Scheduler.Flush();

        Assert.Single(r.FindAll(".cdk-overlay-pane"));   // one stack per position
        Assert.Contains("justify-content:flex-end;align-items:flex-end;", r.Find(".cdk-global-overlay-wrapper").GetAttribute("style"));
        Assert.Contains("margin-bottom:15px;margin-right:15px;", r.Find(".cdk-overlay-pane").GetAttribute("style"));
        var stack = r.Find(".dnet-toast-stack");
        Assert.Equal("bottom-end", stack.GetAttribute("data-position"));
        Assert.Equal("--dnet-toast-width:392px", stack.GetAttribute("style"));
        var regions = r.FindAll(".dnet-toast-region");
        Assert.Equal("status", regions[0].GetAttribute("role"));
        Assert.Equal("alert", regions[1].GetAttribute("role"));
        var success = regions[0].Find(".dnet-toast");
        Assert.Equal("dnet-toast dnet-toast-container", success.GetAttribute("class"));
        Assert.Equal("success", success.GetAttribute("data-severity"));
        Assert.Equal("open", success.GetAttribute("data-state"));
        Assert.False(success.HasAttribute("role"));   // the region announces it
        Assert.Equal("dnet-toast-icon dnet-toast-success-icon", success.Find(".dnet-toast__icon .dnet-toast-icon").GetAttribute("class"));
        Assert.Equal("Todo bien", success.Find("p.dnet-toast__message").Text);
        Assert.Equal("Cerrar notificación", success.Find("button.dnet-toast__close").GetAttribute("aria-label"));
        Assert.Empty(success.FindAll(".dnet-toast__progress"));
        var danger = regions[1].Find(".dnet-toast");
        Assert.Equal("error", danger.GetAttribute("data-severity"));
        Assert.Equal("true", danger.GetAttribute("data-compact"));
    }

    [Fact]
    public void Close_button_animates_then_removes_and_the_queue_advances() => SingleThread.Run(async () =>
    {
        var (r, page) = Render();
        using var _ = r;
        for (var i = 1; i <= 3; i++) page.Toasts.Show(new ToastConfig { Title = "T" + i, MaxVisible = 2, Duration = 0 });
        Scheduler.Flush();
        Assert.Equal(["T1", "T2"], r.FindAll(".dnet-toast__title").Select(t => t.Text).ToArray());

        r.Click(r.FindAll("button.dnet-toast__close")[0]);
        Assert.Equal("closing", r.FindAll(".dnet-toast")[0].GetAttribute("data-state"));
        await Until(() => r.FindAll(".dnet-toast__title").Select(t => t.Text).SequenceEqual(["T2", "T3"]));
        Assert.Equal(["T2", "T3"], r.FindAll(".dnet-toast__title").Select(t => t.Text).ToArray());

        r.KeyDown(r.FindAll(".dnet-toast")[0], "Escape");
        r.Click(r.FindAll("button.dnet-toast__close")[1]);
        await Until(() => r.FindAll(".cdk-overlay-pane").Count == 0);
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));
    });

    [Fact]
    public void Duration_closes_the_toast_and_hover_pauses_it() => SingleThread.Run(async () =>
    {
        var (r, page) = Render();
        using var _ = r;
        page.Toasts.Show(new ToastConfig { Title = "Auto", Duration = 60 });
        Scheduler.Flush();
        var toast = r.Find(".dnet-toast");
        Assert.Equal("--_duration:60ms", toast.GetAttribute("style"));
        Assert.Single(r.FindAll(".dnet-toast__progress .dnet-toast__progress-bar"));

        r.Dispatch(toast, new DomEvent("mouseenter"));
        await Task.Delay(150);
        Scheduler.Flush();
        Assert.Equal("open", r.Find(".dnet-toast").GetAttribute("data-state"));

        r.Dispatch(toast, new DomEvent("mouseleave"));
        await Until(() => r.FindAll(".dnet-toast").Count == 0);
        Assert.Empty(r.FindAll(".dnet-toast"));
    });

    [Fact]
    public void Actions_run_then_close_and_positions_and_themes_get_their_own_stacks() => SingleThread.Run(async () =>
    {
        var (r, page) = Render();
        using var _ = r;
        var ran = 0;
        page.Toasts.Show(new ToastConfig
        {
            Title = "Con acciones", Duration = 0, ToastPostion = ToastPostion.TopCenter, ThemeScope = "dark",
            Actions = [new ToastAction { Label = "Deshacer", OnClick = () => { ran++; return Task.CompletedTask; } }, new ToastAction { Label = "" }, new ToastAction { Label = "Ver", Quiet = true }, new ToastAction { Label = "Extra" }],
        });
        page.Toasts.Show(new ToastConfig { Title = "Otra", Duration = 0 });
        Scheduler.Flush();

        Assert.Equal(2, r.FindAll(".cdk-overlay-pane").Count);
        Assert.Equal("dark", r.FindAll(".cdk-global-overlay-wrapper")[0].GetAttribute("data-dnet-theme"));
        Assert.Equal("top-center", r.FindAll(".dnet-toast-stack")[0].GetAttribute("data-position"));
        var buttons = r.FindAll(".dnet-toast__actions button.dnet-toast__action");
        Assert.Equal(2, buttons.Count);
        Assert.Equal("true", buttons[1].GetAttribute("data-quiet"));
        Assert.Equal("0", r.FindAll(".dnet-toast")[0].GetAttribute("tabindex"));

        r.Click(buttons[0]);
        await Until(() => r.FindAll(".cdk-overlay-pane").Count == 1);
        Assert.Equal(1, ran);
        Assert.Single(r.FindAll(".cdk-overlay-pane"));
    });
}
