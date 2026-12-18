namespace Dnet.NetWasm.Components.Grid.Infrastructure.Enums
{
    /// <summary>The values of <c>GridColumn.AlingContent</c> (CSS <c>justify-content</c>).</summary>
    public static class AlingContent
    {
        /// <summary>Centred.</summary>
        public static string Center = "center";

        /// <summary>At the start.</summary>
        public static string Start = "flex-start";

        /// <summary>At the end.</summary>
        public static string End = "flex-end";
    }

    /// <summary>The part of the grid that sent a message.</summary>
    public enum BlGridMessageEmitter
    {
        /// <summary>The centre body.</summary>
        BlgBodyCenter = 1,

        /// <summary>The body pinned to the left.</summary>
        BlgBodyLeft = 2,

        /// <summary>The body pinned to the right.</summary>
        BlgBodyRight = 3,

        /// <summary>The grid.</summary>
        BlgGrid = 4,
    }

    /// <summary>A grouping change.</summary>
    public enum GroupOperation
    {
        /// <summary>A column was added to the grouping.</summary>
        Add = 0,

        /// <summary>A column was removed from the grouping.</summary>
        Delete = 1,
    }

    /// <summary>Where a column is pinned.</summary>
    public enum Pinned
    {
        /// <summary>Not pinned: the column scrolls with the centre.</summary>
        None = 0,

        /// <summary>Pinned to the left.</summary>
        Left = 1,

        /// <summary>Pinned to the right.</summary>
        Right = 2,
    }

    /// <summary>A column's built-in aggregate, shown in the totals row and in group rows. Not in Dnet.Blazor (ADR-0020).</summary>
    public enum GridAggregate
    {
        /// <summary>No aggregate.</summary>
        None = 0,

        /// <summary>The sum of the numeric values.</summary>
        Sum = 1,

        /// <summary>The mean of the numeric values.</summary>
        Average = 2,

        /// <summary>The smallest number, or the earliest date of a date column.</summary>
        Min = 3,

        /// <summary>The largest number, or the latest date of a date column.</summary>
        Max = 4,

        /// <summary>How many rows have a value.</summary>
        Count = 5,
    }

    /// <summary>The rows the totals row aggregates. Not in Dnet.Blazor (ADR-0020).</summary>
    public enum GridTotalsScope
    {
        /// <summary>Every row that passes the filters, on any page and inside collapsed groups.</summary>
        Filtered = 0,

        /// <summary>The data rows of the current page.</summary>
        Page = 1,
    }

    /// <summary>How many rows can be selected.</summary>
    public enum RowSelectionType
    {
        /// <summary>One row.</summary>
        Single = 1,

        /// <summary>Several rows.</summary>
        Multiple = 2,
    }
}
