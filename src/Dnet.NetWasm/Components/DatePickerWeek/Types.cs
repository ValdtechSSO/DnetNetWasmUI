using System;
using System.Collections.Generic;

namespace Dnet.NetWasm.Components.DatePickerWeek.Infrastructure.Enums
{
    /// <summary>The view a week picker panel shows.</summary>
    public enum ActiveViewType
    {
        /// <summary>Days.</summary>
        Day = 1,

        /// <summary>Years.</summary>
        Year = 2,

        /// <summary>Months.</summary>
        Month = 3,
    }
}

namespace Dnet.NetWasm.Components.DatePickerWeek.Infrastructure.Models
{
    /// <summary>A day of a <see cref="DnetDatePickerWeekPanel"/>.</summary>
    public class CalendarDay
    {
        /// <summary>The day of the month.</summary>
        public int DayNumber { get; set; }

        /// <summary>The day's English name.</summary>
        public string? DayName { get; set; }

        /// <summary>The day of the week (0 = Sunday).</summary>
        public int DayWeek { get; set; }

        /// <summary>The position in the grid.</summary>
        public int DayIndex { get; set; }

        /// <summary>Whether it is today.</summary>
        public bool IsToday { get; set; }

        /// <summary>Whether its week is selected.</summary>
        public bool IsSelected { get; set; }

        /// <summary>The year.</summary>
        public int Year { get; set; }

        /// <summary>The month.</summary>
        public int Month { get; set; }

        /// <summary>The date.</summary>
        public DateTime Date { get; set; }

        /// <summary>The date as <c>yyyy-MM-dd</c>.</summary>
        public string? FormattedDate { get; set; }

        /// <summary>The week of the year (weeks start on Monday; the first week contains January 1).</summary>
        public int WeekOfYear { get; set; }
    }

    /// <summary>Kept for compatibility with Dnet.Blazor.</summary>
    public class DatePickerConfig
    {
        /// <summary>The title.</summary>
        public string? Title { get; set; }

        /// <summary>The dialog class.</summary>
        public string? DialogClass { get; set; }

        /// <summary>The overlay reference id.</summary>
        public int OverlayReferenceId { get; set; }

        /// <summary>The panel class.</summary>
        public string? PanelClass { get; set; }

        /// <summary>Whether the overlay has a backdrop.</summary>
        public bool HasBackdrop { get; set; } = true;

        /// <summary>Whether the backdrop is transparent.</summary>
        public bool HasTransparentBackdrop { get; set; }

        /// <summary>The backdrop class.</summary>
        public string? BackdropClass { get; set; }

        /// <summary>The width.</summary>
        public string Width { get; set; } = "100%";

        /// <summary>The height.</summary>
        public string Height { get; set; } = "100%";

        /// <summary>The minimum width.</summary>
        public string? MinWidth { get; set; }

        /// <summary>The minimum height.</summary>
        public string? MinHeight { get; set; }

        /// <summary>The maximum width.</summary>
        public string? MaxWidth { get; set; }

        /// <summary>The maximum height.</summary>
        public string? MaxHeight { get; set; }
    }
}

namespace Dnet.NetWasm.Components.DatePickerWeek.Infrastructure.Services
{
    using Dnet.NetWasm.Components.DatePickerWeek.Infrastructure.Models;

    /// <summary>The channel between a <see cref="DnetDatePickerWeek"/> and its <see cref="DnetDatePickerWeekPanel"/>.</summary>
    public class DatePickerWeekService
    {
        /// <summary>Raised by <see cref="UdateDays"/>.</summary>
        public event Action<List<CalendarDay>>? OnUpdateList;

        /// <summary>Raised with the seven days of the week the user chose in the panel.</summary>
        public event Action<List<CalendarDay>>? OnDaySelected;

        /// <summary>Raises <see cref="OnUpdateList"/> (the name keeps Dnet.Blazor's spelling).</summary>
        public void UdateDays(List<CalendarDay> days) => OnUpdateList?.Invoke(days);

        /// <summary>Raises <see cref="OnDaySelected"/>.</summary>
        public void UpdateSelectedDay(List<CalendarDay> days) => OnDaySelected?.Invoke(days);
    }
}

#if NET
namespace Dnet.NetWasm.Components.DatePickerWeek.Infrastructure.Interfaces
{
    using Dnet.NetWasm.Components.DatePicker.Infrastructure.Models;

    /// <summary>
    /// Kept for compatibility with Dnet.Blazor, where it is declared with the date picker's <see cref="CalendarDay"/> and
    /// nothing implements it. net10.0 build only, like the date picker (ADR-0011).
    /// </summary>
    public interface IDatePickerWeekService
    {
        /// <summary>Raised by <see cref="UdateList"/>.</summary>
        event Action<List<CalendarDay>> OnUpdateDays;

        /// <summary>Updates the days (the name keeps Dnet.Blazor's spelling).</summary>
        void UdateList(List<CalendarDay> days);
    }
}
#endif
