# Dnet.NetWasm.Components.Stepper

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetStep

```csharp
public sealed class DnetStep : Component
```

One step of a `DnetStepper`. Port of Dnet.Blazor's `DnetStep`.

- `public DnetStep()`
- `public Slot ChildContent { get; set; }`: The step's content, shown while it is selected.
- `public Prop<bool> Completed { get; set; }`: Whether the step is complete; a linear stepper moves forward only from a completed step.
- `public Prop<string> Label { get; set; }`: The step's label.
- `public int Order { get; set; }`: The header order (stable for equal values).
- `public Slot StepHeaderTemplate { get; set; }`: Replaces the step's header (number and label).

## DnetStepper

```csharp
public sealed class DnetStepper : Component
```

A horizontal or vertical stepper of `DnetStep`s, optionally linear (forward one completed step at a time). Port of Dnet.Blazor's `DnetStepper`.

- `public DnetStepper()`
- `public Slot ChildContent { get; set; }`: The `DnetStep`s.
- `public bool Editable { get; set; }`: Declared for compatibility; Dnet.Blazor 6.2.1 does not use it.
- `public int LabelPosition { get; set; }`: Declared for compatibility; Dnet.Blazor 6.2.1 does not use it.
- `public bool Linear { get; set; }`: Whether the user moves forward one completed step at a time.
- `public Action<Tuple<int, int>> OnSelectionChange { get; set; }`: Raised with (selected, previous) step ids after the selection changes.
- `public Prop<int> Orientation { get; set; }`: The layout, as Dnet.Blazor's integer: `(int)StepperOrientation.Horizontal` (default) or `Vertical`.
- `public int SelectedStepId { get; set; }`: The step selected first (1-based). Read once, as in Dnet.Blazor.
- `public void GoToStep(int stepId)`: Selects a step as a click on its header does (the linear rules apply).

## LabelPosition

```csharp
public enum LabelPosition
```

Where a step's label sits (declared for compatibility; Dnet.Blazor 6.2.1 does not render it).

- `Bottom = 2`: Under the icon.
- `End = 1`: After the icon.

## StepperOrientation

```csharp
public enum StepperOrientation
```

The stepper's layout.

- `Horizontal = 1`: Headers in a row, the selected step's content below.
- `Vertical = 2`: Steps stacked, each with its content under its header.
