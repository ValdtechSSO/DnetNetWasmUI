using Dnet.NetWasm.Components.Spinner;
using Dnet.NetWasm.Components.Spinner.Infrastructure;

namespace Dnet.NetWasm.UnitTests;

public class SpinnerTests
{
    private static async Task WaitUntil(TestRenderer r, Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(10);
            Scheduler.Flush();
        }
    }

    [Fact]
    public void Shows_after_the_debounce_while_work_is_pending_and_hides_at_zero() => SingleThread.Run(async () =>
    {
        var service = new SpinnerService();
        using var r = TestRenderer.Render(new DnetSpinner { CanRun = true, ShowMask = true, DebounceTime = 20 },
            new Services().AddDnet().Add<ISpinnerService>(service));

        Assert.Empty(r.FindAll(".dnet-spinner"));
        service.Show();
        Assert.Empty(r.FindAll(".dnet-spinner"));
        await WaitUntil(r, () => r.FindAll(".dnet-spinner").Count > 0);

        var spinner = r.Find(".dnet-spinner");
        Assert.Equal("status", spinner.GetAttribute("role"));
        Assert.Equal("Cargando…", spinner.GetAttribute("aria-label"));
        Assert.Equal("polite", spinner.GetAttribute("aria-live"));
        Assert.Equal("top:50%; left: 50%; position: absolute", spinner.GetAttribute("style"));
        Assert.Equal("width: 50%; height: 50%; position: absolute", r.Find(".dnet-spinner-mask").GetAttribute("style"));

        service.Show();
        service.Hide();
        Assert.Single(r.FindAll(".dnet-spinner"));
        service.Hide();
        Assert.Empty(r.FindAll(".dnet-spinner"));
        Assert.Empty(r.FindAll(".dnet-spinner-mask"));
    });

    [Fact]
    public void Work_that_ends_inside_the_debounce_never_shows_the_spinner() => SingleThread.Run(async () =>
    {
        var service = new SpinnerService();
        using var r = TestRenderer.Render(new DnetSpinner { CanRun = true, DebounceTime = 30 },
            new Services().AddDnet().Add<ISpinnerService>(service));

        service.Show();
        service.Hide();
        await Task.Delay(80);
        Scheduler.Flush();
        Assert.Empty(r.FindAll(".dnet-spinner"));
    });

    [Fact]
    public void Bound_to_view_uses_fixed_positioning_and_CanRun_false_never_shows() => SingleThread.Run(async () =>
    {
        var service = new SpinnerService();
        var canRun = new Signal<bool>(false);
        using var r = TestRenderer.Render(new DnetSpinner { CanRun = canRun, BindToView = true, ShowMask = true, DebounceTime = 0 },
            new Services().AddDnet().Add<ISpinnerService>(service));

        service.Show();
        await Task.Delay(30);
        Scheduler.Flush();
        Assert.Empty(r.FindAll(".dnet-spinner"));

        canRun.Value = true;
        Assert.Equal("top:50%; left: 50%; position: fixed", r.Find(".dnet-spinner").GetAttribute("style"));
        Assert.Equal("width: 100vw; height: 100vh; position: fixed", r.Find(".dnet-spinner-mask").GetAttribute("style"));
    });

    [Fact]
    public void Disposing_unsubscribes_from_the_service()
    {
        var service = new SpinnerService();
        var r = TestRenderer.Render(new DnetSpinner { CanRun = true }, new Services().AddDnet().Add<ISpinnerService>(service));
        r.Dispose();
        service.Show();   // must not throw or touch the disposed component
    }
}
