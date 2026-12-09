using System;
using System.Threading;
using System.Threading.Tasks;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Spinner.Infrastructure;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/Spinner — port of samples/Dnet.Shared/Pages/Spinner.razor: one operation, then three coordinated requests.</summary>
public sealed class SpinnerPage : Component
{
    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var spinner = Inject<ISpinnerService>();
        var running = new Signal<bool>(false);
        var status = new Signal<string>("Ready to save your workspace");
        var batchStatus = new Signal<string>("Three requests, one loading indicator");
        var active = 0;
        var completed = 0;
        var disposed = false;
        CancellationTokenSource? operation = null;

        async Task CompleteRequest(int duration, CancellationToken token, bool batch)
        {
            try
            {
                await Task.Delay(duration, token);
                if (!disposed)
                {
                    completed++;
                    if (batch) Scheduler.Batch(() => batchStatus.Value = "Loading dashboard · " + completed.ToString() + " of 3 requests complete");
                }
            }
            finally
            {
                if (active > 0)
                {
                    active--;
                    spinner.Hide();
                }
            }
        }

        async void Run(int[] durations, bool batch)
        {
            if (running.Peek() || disposed) return;
            completed = 0;
            var cancellation = operation = new CancellationTokenSource();
            Scheduler.Batch(() =>
            {
                running.Value = true;
                if (batch) batchStatus.Value = "Loading dashboard · 0 of 3 requests complete";
                else status.Value = "Saving workspace…";
            });
            active = durations.Length;
            spinner.UpdateCounter(active);
            try
            {
                var tasks = new Task[durations.Length];
                for (var i = 0; i < durations.Length; i++) tasks[i] = CompleteRequest(durations[i], cancellation.Token, batch);
                await Task.WhenAll(tasks);
                if (!disposed)
                {
                    Scheduler.Batch(() =>
                    {
                        if (batch) batchStatus.Value = "Dashboard ready · all 3 requests completed";
                        else status.Value = "Workspace saved · you're ready to continue";
                    });
                }
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                if (!disposed) Scheduler.Batch(() => running.Value = false);
                if (ReferenceEquals(operation, cancellation)) operation = null;
                cancellation.Dispose();
            }
        }

        OnCleanup(() =>
        {
            disposed = true;
            operation?.Cancel();
            if (active > 0)
            {
                spinner.UpdateCounter(-active);
                active = 0;
            }
        });

        static Node Request(string number, string title, string detail, SampleLocalizer s) =>
            Div(Span(Class("spinner-request-number"), number), Div(Strong(Text(() => s[title])), Span(Text(() => s[detail]))));

        return new DemoPage
        {
            Id = "demo-spinner",
            Title = () => s["Spinner.Spinner"],
            Category = () => s["Toast.ComponentsFeedback"],
            Description = () => s["Spinner.MakeShortWaitsUnderstandableFromASingleAction"],
            Badge = () => s["Spinner.LoadingFeedback"],
            ChildContent = new Slot(() => Div(Class("demo-grid"),
                new DemoCard
                {
                    Id = "spinner-basic",
                    Title = () => s["Spinner.AShortClearWait"],
                    Eyebrow = () => s["Spinner.01OneOperation"],
                    Description = () => s["Spinner.SimulateSavingAWorkspaceTheLoadingIndicatorClears"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Div(Class("spinner-workspace demo-preview"),
                            Span(Class("spinner-workspace-icon"), Attr("aria-hidden", "true"),
                                SvgEl("svg", Attr("width", "28"), Attr("height", "28"), Attr("viewBox", "0 0 24 24"), Attr("fill", "none"), Attr("stroke", "currentColor"), Attr("stroke-width", "1.6"),
                                    SvgEl("rect", Attr("x", "3"), Attr("y", "4"), Attr("width", "18"), Attr("height", "16"), Attr("rx", "3")),
                                    SvgEl("path", Attr("d", "M3 9h18M8 9v11M12 13h5m-5 3h3")))),
                            Div(Strong(Text(() => s["Spinner.DesignWorkspace"])), P(Text(() => s["Spinner.YourLayoutFiltersAndPreferences"]))),
                            Span(Class("spinner-duration"), Text(() => s["Spinner.2Seconds"]))),
                        Div(Class("demo-actions"),
                            new DnetButton { Attributes = [Id("spinner-run"), Disabled(() => running.Value)], OnClick = () => Run([2000], false), ChildContent = new Slot(() => Text(() => s["Spinner.SaveWorkspace"])) }),
                        P(Class("demo-muted"), Text(() => s["Spinner.ASubtleMaskKeepsTheFocusOnThe"])))),
                    Footer = new Slot(() => P(Id("spinner-status"), Class("spinner-status"), Attr("role", "status"), Text(() => s.Display(status.Value)))),
                },
                new DemoCard
                {
                    Id = "spinner-batch",
                    Title = () => s["Spinner.ReadyWhenEverythingIsReady"],
                    Eyebrow = () => s["Spinner.02CoordinatedRequests"],
                    Description = () => s["Spinner.LoadThreePartsOfADashboardTogetherThe"],
                    ChildContent = new Slot(() => Div(Class("demo-stack"),
                        Div(Class("spinner-requests"),
                            Request("01", "Spinner.ProfileDetails", "Spinner.ReadyAfter08Seconds", s),
                            Request("02", "Spinner.RecentActivity", "Spinner.ReadyAfter16Seconds", s),
                            Request("03", "Theming.WorkspaceSettings", "Spinner.ReadyAfter24Seconds", s)),
                        Div(Class("demo-actions"),
                            new DnetButton { Attributes = [Id("spinner-run-batch"), Disabled(() => running.Value)], OnClick = () => Run([800, 1600, 2400], true), ChildContent = new Slot(() => Text(() => s["Spinner.LoadDashboard"])) }))),
                    Footer = new Slot(() => P(Id("spinner-batch-status"), Class("spinner-status"), Attr("role", "status"), Text(() => s.Display(batchStatus.Value)))),
                })),
        }.Render();
    }
}
