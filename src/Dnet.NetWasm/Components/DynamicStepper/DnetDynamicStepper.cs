using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.DynamicStepper;

/// <summary>
/// A horizontal stepper that shows as many step headers as fit and slides the window as the selection nears an edge,
/// with optional Previous and Next buttons. Port of Dnet.Blazor's <c>DnetDynamicStepper</c>.
/// </summary>
/// <remarks>
/// <para>The steps are <see cref="DnetDynamicStep"/> children. As in Dnet.Blazor, the window is measured once, after the
/// first render: the container's width over the step width (110 px up to 768 px windows, 150 px above).</para>
/// <para><see cref="ShowButtons"/> and <see cref="Editable"/> are reactive; <see cref="SelectedStepId"/> is read once. Like
/// Dnet.Blazor, caller attributes are not rendered and <see cref="LabelPosition"/> is not used.</para>
/// </remarks>
public sealed partial class DnetDynamicStepper
{
    internal static readonly Context<DnetDynamicStepper?> Current = new("DnetDynamicStepper", null);
    private static int instances;

    private readonly string containerId = "dnet-stepper-" + Interlocked.Increment(ref instances).ToString(CultureInfo.InvariantCulture);
    private readonly Signal<IReadOnlyList<DnetDynamicStep>> steps = new(Array.Empty<DnetDynamicStep>());
    private readonly Signal<int> selectedId = new(1);
    private readonly Signal<int> visibleSteps = new(0);
    private readonly Signal<int> stepWidth = new(150);
    private readonly Signal<int> startIndex = new(0);
    private DnetLocalizer localizer = null!;
    private Computed<IReadOnlyList<DnetDynamicStep>> ordered = null!;
    private Computed<IReadOnlyList<DnetDynamicStep>> activeStep = null!;
    private Selector<int> isSelected = null!;
    private int nextId;
    private bool measured;
    private bool alive = true;

    /// <summary>Raised with (selected step id, previous step id) when the selection changes.</summary>
    public Action<Tuple<int, int>>? OnSelectionChange { get; set; }

    /// <summary>The <see cref="DnetDynamicStep"/> children.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>Shows the Previous and Next buttons.</summary>
    public Prop<bool> ShowButtons { get; set; } = true;

    /// <summary>The step selected first (1 when unset).</summary>
    public int SelectedStepId { get; set; }

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).</summary>
    public int LabelPosition { get; set; }

    /// <summary>Moves forward one completed step at a time.</summary>
    public bool Linear { get; set; }

    /// <summary>When false, the selection stays on the current step.</summary>
    public Prop<bool> Editable { get; set; } = true;

    /// <summary>Selects the next step, as the Next button does.</summary>
    public void NextStep()
    {
        var all = steps.Peek();
        var index = SelectedIndexPeek() + 1;
        if (index < 0 || index >= all.Count) return;
        var step = all[index];
        if (!CanNavigateToStep(step)) return;
        Scheduler.Batch(() =>
        {
            var lastVisible = startIndex.Peek() + visibleSteps.Peek() - 1;
            if (index == lastVisible && lastVisible < all.Count - 1) startIndex.Value = startIndex.Peek() + 1;
            Select(step);
        });
    }

    /// <summary>Selects the previous step, as the Previous button does.</summary>
    public void PreviousStep()
    {
        var all = steps.Peek();
        var index = SelectedIndexPeek() - 1;
        if (index < 0 || index >= all.Count) return;
        var step = all[index];
        if (!CanNavigateToStep(step)) return;
        Scheduler.Batch(() =>
        {
            if (startIndex.Peek() > 0 && startIndex.Peek() == index) startIndex.Value = startIndex.Peek() - 1;
            else if (startIndex.Peek() > 0 && visibleSteps.Peek() == 2) startIndex.Value = startIndex.Peek() - 1;
            Select(step);
        });
    }

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        selectedId.Value = SelectedStepId > 0 ? SelectedStepId : 1;
        isSelected = new Selector<int>(selectedId);
        Provide(Current, this);
        ordered = new Computed<IReadOnlyList<DnetDynamicStep>>(() => steps.Value.OrderBy(p => p.Order).ToArray());
        activeStep = new Computed<IReadOnlyList<DnetDynamicStep>>(() =>
            steps.Value.FirstOrDefault(p => p.Id == selectedId.Value) is { } step ? new[] { step } : Array.Empty<DnetDynamicStep>());
        OnCleanup(() => alive = false);
    }

    internal void AddStep(DnetDynamicStep step)
    {
        step.Id = ++nextId;
        steps.Value = new List<DnetDynamicStep>(steps.Peek()) { step };
    }

    internal void RemoveStep(DnetDynamicStep step)
    {
        var current = steps.Peek();
        if (!current.Contains(step)) return;
        Scheduler.Batch(() =>
        {
            var remaining = new List<DnetDynamicStep>(current.Count - 1);
            foreach (var item in current)
            {
                if (!ReferenceEquals(item, step)) remaining.Add(item);
            }

            steps.Value = remaining;
            if (selectedId.Peek() == step.Id && remaining.Count > 0)
            {
                var fallback = remaining.OrderBy(p => p.Order).First();
                selectedId.Value = fallback.Id;
                SelectedStepId = fallback.Id;
            }
        });
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    // Dnet.Blazor's first OnAfterRenderAsync: the container's width and the window's, measured once, when the container is
    // first laid out (a resize observer reports it).
    private Content[] MeasureOnce() => [global::Dnet.NetWasm.Infrastructure.DnetAttributes.OnElement(element => OnResize(element, rect =>
    {
        if (measured || rect.Width <= 0) return;
        measured = true;
        ApplyWindow((int)Math.Round(rect.Width), Viewport().Width);
    }))];

    // Applied on the next task, as Dnet.Blazor applies it after its interop call: changing the headers inside the resize
    // observer's callback would resize the observed container in the same frame (WebKit reports a ResizeObserver loop).
    private async void ApplyWindow(int containerWidth, double windowWidth)
    {
        try
        {
            await Task.Delay(1);
            if (!alive) return;
            Scheduler.Batch(() =>
            {
                stepWidth.Value = windowWidth <= 768 ? 110 : 150;
                visibleSteps.Value = Math.Max(containerWidth / stepWidth.Peek(), 1);
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
        }
    }

    private string GridStyle() =>
        "grid-template-columns: repeat(" + Number(visibleSteps.Value) + ", minmax(" + Number(stepWidth.Value) + "px, 1fr));";

    private bool IsNextStepVisible(DnetDynamicStep step)
    {
        var index = IndexOf(step);
        return index >= startIndex.Value && index <= startIndex.Value + (visibleSteps.Value - 1);
    }

    private int IndexOf(DnetDynamicStep step)
    {
        var all = steps.Value;
        for (var i = 0; i < all.Count; i++)
        {
            if (ReferenceEquals(all[i], step)) return i;
        }

        return -1;
    }

    private string HeaderClass(DnetDynamicStep step) =>
        "dnet-dstep-header dnet-horizontal-dstepper-header " + (IsNextStepVisible(step) ? "visible" : "hidden") +
        (isSelected.Is(step.Id) ? " dnet-dstep-selected" : string.Empty);

    private string HeaderStyle(DnetDynamicStep step) => IsNextStepVisible(step)
        ? "grid-column: " + Number(IndexOf(step) - startIndex.Value + 1) + " / span 1;"
        : "grid-column: unset;";

    private int SelectedIndex()
    {
        var all = steps.Value;
        var id = selectedId.Value;
        for (var i = 0; i < all.Count; i++)
        {
            if (all[i].Id == id) return i;
        }

        return -1;
    }

    private int SelectedIndexPeek()
    {
        var all = steps.Peek();
        var id = selectedId.Peek();
        for (var i = 0; i < all.Count; i++)
        {
            if (all[i].Id == id) return i;
        }

        return -1;
    }

    private void StepClicked(DnetDynamicStep step)
    {
        if (!CanNavigateToStep(step)) return;
        var all = steps.Peek();
        var index = all.ToList().IndexOf(step);
        Scheduler.Batch(() =>
        {
            var lastVisible = startIndex.Peek() + visibleSteps.Peek() - 1;
            if (index == lastVisible && lastVisible < all.Count - 1) startIndex.Value = startIndex.Peek() + 1;
            else if (index == startIndex.Peek() && startIndex.Peek() > 0) startIndex.Value = startIndex.Peek() - 1;
            Select(step);
        });
    }

    private void PreviousPressed() => PreviousStep();

    private void NextPressed() => NextStep();

    private void Select(DnetDynamicStep step)
    {
        var previous = selectedId.Peek();
        selectedId.Value = step.Id;
        OnSelectionChange?.Invoke(new Tuple<int, int>(step.Id, previous));
    }

    private bool CanNavigateToStep(DnetDynamicStep step)
    {
        var current = selectedId.Peek();
        if (!Editable.Value && step.Id != current) return false;
        var previousStep = steps.Peek().FirstOrDefault(p => p.Id == current);
        if (Linear && step.Id > current)
        {
            if (step.Id - current != 1 || (previousStep is not null && !previousStep.Completed.Value && step.Id > 1)) return false;
        }

        return true;
    }
}
