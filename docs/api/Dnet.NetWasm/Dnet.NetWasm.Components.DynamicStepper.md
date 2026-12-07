# Dnet.NetWasm.Components.DynamicStepper

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetDynamicStep

```csharp
public sealed class DnetDynamicStep : Component
```

A step of a `DnetDynamicStepper`. Port of Dnet.Blazor's `DnetDynamicStep`.

- `public DnetDynamicStep()`
- `public Slot ChildContent { get; set; }`: The content shown while the step is selected.
- `public Prop<bool> Completed { get; set; }`: Whether the step is completed (linear navigation moves past completed steps only).
- `public Prop<string> Label { get; set; }`: The label shown in the header.
- `public int Order { get; set; }`: The header's position; steps are sorted by it.
- `public Slot StepHeaderTemplate { get; set; }`: Replaces the step's number and label in the header.

## DnetDynamicStepper

```csharp
public sealed class DnetDynamicStepper : Component
```

A horizontal stepper that shows as many step headers as fit and slides the window as the selection nears an edge, with optional Previous and Next buttons. Port of Dnet.Blazor's `DnetDynamicStepper`.

- `public DnetDynamicStepper()`
- `public Slot ChildContent { get; set; }`: The `DnetDynamicStep` children.
- `public Prop<bool> Editable { get; set; }`: When false, the selection stays on the current step.
- `public int LabelPosition { get; set; }`: Kept for compatibility (Dnet.Blazor 6.2.1 does not use it).
- `public bool Linear { get; set; }`: Moves forward one completed step at a time.
- `public Action<Tuple<int, int>> OnSelectionChange { get; set; }`: Raised with (selected step id, previous step id) when the selection changes.
- `public int SelectedStepId { get; set; }`: The step selected first (1 when unset).
- `public Prop<bool> ShowButtons { get; set; }`: Shows the Previous and Next buttons.
- `public void NextStep()`: Selects the next step, as the Next button does.
- `public void PreviousStep()`: Selects the previous step, as the Previous button does.
