namespace Dnet.NetWasm.Components.DatePicker.Infrastructure.Enums;

/// <summary>Kept for compatibility with Dnet.Blazor's earlier picker.</summary>
public enum ActiveViewType
{
    /// <summary>Days.</summary>
    Day = 1,

    /// <summary>Years.</summary>
    Year = 2,

    /// <summary>Months.</summary>
    Month = 3,
}

/// <summary>Defines the view displayed by a Dnet calendar.</summary>
public enum DnetCalendarView
{
    /// <summary>Displays the days in a month.</summary>
    Month,

    /// <summary>Displays the months in a year.</summary>
    Year,

    /// <summary>Displays a page of years.</summary>
    MultiYear,
}
