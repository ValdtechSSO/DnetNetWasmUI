namespace Dnet.NetWasm.Components.Stepper;

/// <summary>Where a step's label sits (declared for compatibility; Dnet.Blazor 6.2.1 does not render it).</summary>
public enum LabelPosition
{
    /// <summary>After the icon.</summary>
    End = 1,

    /// <summary>Under the icon.</summary>
    Bottom = 2,
}

/// <summary>The stepper's layout.</summary>
public enum StepperOrientation
{
    /// <summary>Headers in a row, the selected step's content below.</summary>
    Horizontal = 1,

    /// <summary>Steps stacked, each with its content under its header.</summary>
    Vertical = 2,
}
