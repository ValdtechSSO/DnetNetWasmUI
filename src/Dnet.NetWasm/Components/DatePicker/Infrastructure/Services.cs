using System;
using System.Collections.Generic;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Models;

namespace Dnet.NetWasm.Components.DatePicker.Infrastructure.Interfaces
{
    /// <summary>Kept for compatibility with Dnet.Blazor's earlier picker.</summary>
    public interface IDatePickerService
    {
        /// <summary>The days changed.</summary>
        event Action<List<CalendarDay>> OnUpdateDays;

        /// <summary>Raises <see cref="OnUpdateDays"/> (the misspelling is Dnet.Blazor's).</summary>
        void UdateList(List<CalendarDay> days);
    }

    /// <summary>Controls how date clicks and pointer previews construct a range.</summary>
    public interface IDnetDateRangeSelectionStrategy
    {
        /// <summary>The range after the user chose <paramref name="date"/>.</summary>
        DnetDateRange SelectionFinished(DateOnly? date, DnetDateRange currentRange);

        /// <summary>The range previewed while the pointer is over <paramref name="activeDate"/>.</summary>
        DnetDateRange CreatePreview(DateOnly? activeDate, DnetDateRange currentRange);
    }
}

namespace Dnet.NetWasm.Components.DatePicker.Infrastructure.Services
{
    /// <summary>Channel of Dnet.Blazor's earlier picker panel, kept for its legacy parameters.</summary>
    public class DatePickerService
    {
        /// <summary>The days changed.</summary>
        public event Action<List<CalendarDay>>? OnUpdateList;

        /// <summary>A day was chosen.</summary>
        public event Action<CalendarDay>? OnDaySelected;

        /// <summary>The calendar was reset.</summary>
        public event Action? OnResetCalendar;

        /// <summary>Raises <see cref="OnUpdateList"/> (the misspelling is Dnet.Blazor's).</summary>
        public void UdateDays(List<CalendarDay> days) => OnUpdateList?.Invoke(days);

        /// <summary>Raises <see cref="OnDaySelected"/>.</summary>
        public void UpdateSelectedDay(CalendarDay day) => OnDaySelected?.Invoke(day);

        /// <summary>Raises <see cref="OnResetCalendar"/>.</summary>
        public void ResetCalendar() => OnResetCalendar?.Invoke();
    }

    /// <summary>Selects the start first and completes the range with the next date.</summary>
    public sealed class DefaultDateRangeSelectionStrategy : IDnetDateRangeSelectionStrategy
    {
        /// <inheritdoc />
        public DnetDateRange SelectionFinished(DateOnly? date, DnetDateRange currentRange)
        {
            if (!date.HasValue) return new DnetDateRange();
            if (!currentRange.Start.HasValue || currentRange.End.HasValue) return new DnetDateRange(date, null);
            return date < currentRange.Start ? new DnetDateRange(date, currentRange.Start) : new DnetDateRange(currentRange.Start, date);
        }

        /// <inheritdoc />
        public DnetDateRange CreatePreview(DateOnly? activeDate, DnetDateRange currentRange)
        {
            if (!activeDate.HasValue || !currentRange.Start.HasValue || currentRange.End.HasValue) return new DnetDateRange();
            return activeDate < currentRange.Start ? new DnetDateRange(activeDate, currentRange.Start) : new DnetDateRange(currentRange.Start, activeDate);
        }
    }
}
