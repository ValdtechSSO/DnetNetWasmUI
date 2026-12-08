using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Stepper;

/// <summary>
/// A horizontal or vertical stepper of <see cref="DnetStep"/>s, optionally linear (forward one completed step at a
/// time). Port of Dnet.Blazor's <c>DnetStepper</c>.
/// </summary>
public sealed partial class DnetStepper
{
    internal static readonly Context<DnetStepper?> Current = new("DnetStepper", null);

    private readonly Signal<IReadOnlyList<DnetStep>> steps = new(Array.Empty<DnetStep>());
    private readonly Signal<int> selectedId = new(1);
    private readonly Signal<int> lastId = new(0);
    private Computed<IReadOnlyList<DnetStep>> ordered = null!;
    private Computed<IReadOnlyList<DnetStep>> activeStep = null!;
    private Computed<IReadOnlyList<HeaderEntry>> headerEntries = null!;
    private Selector<int> isSelected = null!;

    /// <summary>Raised with (selected, previous) step ids after the selection changes.</summary>
    public Action<Tuple<int, int>>? OnSelectionChange { get; set; }

    /// <summary>The <see cref="DnetStep"/>s.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>The step selected first (1-based). Read once, as in Dnet.Blazor.</summary>
    public int SelectedStepId { get; set; }

    /// <summary>The layout, as Dnet.Blazor's integer: <c>(int)StepperOrientation.Horizontal</c> (default) or <c>Vertical</c>.</summary>
    public Prop<int> Orientation { get; set; } = (int)StepperOrientation.Horizontal;

    /// <summary>Declared for compatibility; Dnet.Blazor 6.2.1 does not use it.</summary>
    public int LabelPosition { get; set; }

    /// <summary>Whether the user moves forward one completed step at a time.</summary>
    public bool Linear { get; set; }

    /// <summary>Declared for compatibility; Dnet.Blazor 6.2.1 does not use it.</summary>
    public bool Editable { get; set; } = true;

    /// <summary>Selects a step as a click on its header does (the linear rules apply).</summary>
    public void GoToStep(int stepId)
    {
        var step = steps.Peek().FirstOrDefault(p => p.Id == stepId);
        if (step is not null) StepClicked(step);
    }

    private sealed class HeaderEntry
    {
        internal HeaderEntry(DnetStep step, bool isLine)
        {
            Step = step;
            IsLine = isLine;
            Key = (step, isLine);
        }

        internal DnetStep Step { get; }

        internal bool IsLine { get; }

        internal object Key { get; }
    }

    partial void OnInit()
    {
        selectedId.Value = SelectedStepId > 0 ? SelectedStepId : 1;
        isSelected = new Selector<int>(selectedId);
        Provide(Current, this);
        ordered = new Computed<IReadOnlyList<DnetStep>>(() => steps.Value.OrderBy(p => p.Order).ToArray());
        activeStep = new Computed<IReadOnlyList<DnetStep>>(() =>
            steps.Value.FirstOrDefault(p => p.Id == selectedId.Value) is { } step ? new[] { step } : Array.Empty<DnetStep>());
        headerEntries = new Computed<IReadOnlyList<HeaderEntry>>(() =>
        {
            var entries = new List<HeaderEntry>();
            foreach (var step in ordered.Value)
            {
                entries.Add(new HeaderEntry(step, false));
                if (step.Id != lastId.Value) entries.Add(new HeaderEntry(step, true));
            }

            return entries;
        });
    }

    internal void AddStep(DnetStep step)
    {
        step.Id = lastId.Peek() + 1;
        Scheduler.Batch(() =>
        {
            lastId.Value = step.Id;
            steps.Value = new List<DnetStep>(steps.Peek()) { step };
        });
    }

    private string HorizontalEntryClass(HeaderEntry entry) =>
        entry.IsLine ? "dnet-stepper-horizontal-line"
        : isSelected.Is(entry.Step.Id) ? "dnet-step-header dnet-horizontal-stepper-header dnet-step-selected"
        : "dnet-step-header dnet-horizontal-stepper-header";

    private void EntryClicked(HeaderEntry entry)
    {
        if (!entry.IsLine) StepClicked(entry.Step);
    }

    private void StepClicked(DnetStep step)
    {
        if (!CanNavigateToStep(step)) return;
        var previous = selectedId.Peek();
        selectedId.Value = step.Id;
        SelectedStepId = step.Id;
        OnSelectionChange?.Invoke(new Tuple<int, int>(step.Id, previous));
    }

    private bool CanNavigateToStep(DnetStep step)
    {
        var current = selectedId.Peek();
        var previousStep = steps.Peek().FirstOrDefault(p => p.Id == current);
        if (Linear && step.Id > current)
        {
            if (step.Id - current != 1 || (previousStep is not null && !previousStep.Completed.Value && step.Id > 1)) return false;
        }

        return true;
    }
}
