using System;
using System.Collections.Generic;

namespace Dnet.NetWasm.Infrastructure.Models.SearchModels
{
    /// <summary>Page request or state.</summary>
    public class PaginationModel
    {
        /// <summary>Items per page.</summary>
        public int PageSize { get; set; }
        /// <summary>Current page (1-based; 0 when there are no items).</summary>
        public int CurrentPage { get; set; }
        /// <summary>Total items.</summary>
        public int ItemsCount { get; set; }
    }

    /// <summary>Sort request.</summary>
    public class SortModel
    {
        /// <summary>Column.</summary>
        public string? ColumnName { get; set; }
        /// <summary>Direction.</summary>
        public SortOrder Order { get; set; }
    }

    /// <summary>Simple filter (kept for compatibility).</summary>
    public class FilterModel
    {
        /// <summary>Filter text.</summary>
        public string? Filter { get; set; }
        /// <summary>Field (the misspelling is Dnet.Blazor's).</summary>
        public string? DataDield { get; set; }
        /// <summary>Data type.</summary>
        public CellDataType Type { get; set; }
    }

    /// <summary>Data type of a filtered value.</summary>
    public enum CellDataType
    {
        /// <summary>None.</summary>
        None = 0,
        /// <summary>Text.</summary>
        Text = 1,
        /// <summary>Number.</summary>
        Number = 2,
        /// <summary>Boolean.</summary>
        Boolean = 3,
        /// <summary>Date.</summary>
        Date = 4,
    }

    /// <summary>Sort direction.</summary>
    public enum SortOrder
    {
        /// <summary>Ascending.</summary>
        Ascending = 1,
        /// <summary>Descending.</summary>
        Descending = 2,
        /// <summary>Not sorted.</summary>
        None = 3,
    }

    /// <summary>Search request: page, filters, sort and grouped columns.</summary>
    public class SearchModel
    {
        /// <summary>Page.</summary>
        public PaginationModel PaginationModel { get; set; } = new();
        /// <summary>Filters.</summary>
        public List<FilterModels.AdvancedFilterModel> AdvancedFilterModels { get; set; } = new();
        /// <summary>Sort.</summary>
        public SortModel SortModel { get; set; } = new();
        /// <summary>
        /// The data fields of the columns the grid is grouped by, in the order of the groups. Not in Dnet.Blazor (ADR-0023): a
        /// server learns the groups there from <c>OnGroupingChanged</c> alone, one change at a time.
        /// </summary>
        public List<string> GroupByColumns { get; set; } = new();
    }
}

namespace Dnet.NetWasm.Infrastructure.Models.SearchModels.FilterModels
{
    /// <summary>Filter operator.</summary>
    public enum FilterOperator
    {
        /// <summary>None.</summary>
        None = 0,
        /// <summary>Equals.</summary>
        Equals = 1,
        /// <summary>Not equals.</summary>
        NotEquals = 2,
        /// <summary>Starts with.</summary>
        StartsWith = 3,
        /// <summary>Ends with.</summary>
        EndsWith = 4,
        /// <summary>Contains.</summary>
        Contains = 5,
        /// <summary>Does not contain.</summary>
        NotContains = 6,
        /// <summary>Greater than.</summary>
        GreaterThan = 7,
        /// <summary>Less than.</summary>
        LessThan = 8,
        /// <summary>Range.</summary>
        Range = 9,
        /// <summary>Greater than or equal.</summary>
        GreaterThanOrEqual = 10,
        /// <summary>Less than or equal.</summary>
        LessThanOrEqual = 11,
    }

    /// <summary>How filters combine.</summary>
    public enum FilterCondition
    {
        /// <summary>None.</summary>
        None = 0,
        /// <summary>And.</summary>
        And = 1,
        /// <summary>Or.</summary>
        Or = 2,
    }

    /// <summary>A filter on a column.</summary>
    public class AdvancedFilterModel
    {
        /// <summary>Column.</summary>
        public string? Column { get; set; }
        /// <summary>Value.</summary>
        public string? Value { get; set; }
        /// <summary>Second value (ranges).</summary>
        public string? AdditionalValue { get; set; }
        /// <summary>Data type.</summary>
        public SearchModels.CellDataType Type { get; set; }
        /// <summary>Operator.</summary>
        public FilterOperator Operator { get; set; }
        /// <summary>Second operator.</summary>
        public FilterOperator AdditionalOperator { get; set; }
        /// <summary>Condition between the two operators.</summary>
        public FilterCondition Condition { get; set; }
        /// <summary>Date format.</summary>
        public string? DateFormat { get; set; }
        /// <summary>How this filter joins the previous one.</summary>
        public FilterCondition FilterLinkCondition { get; set; } = FilterCondition.And;
    }
}
