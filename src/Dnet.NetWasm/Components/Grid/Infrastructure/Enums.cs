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

    /// <summary>How many rows can be selected.</summary>
    public enum RowSelectionType
    {
        /// <summary>One row.</summary>
        Single = 1,

        /// <summary>Several rows.</summary>
        Multiple = 2,
    }
}
