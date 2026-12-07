using System;
using System.Collections.Generic;
using Dnet.NetWasm.Components.Grid.Infrastructure.Entities;
using Dnet.NetWasm.Components.Grid.Infrastructure.Models;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Infrastructure.Models.SearchModels.FilterModels;

namespace Dnet.NetWasm.Components.Grid.Infrastructure.Interfaces
{
    /// <summary>The grid's advanced filters. Register a closed implementation (<c>IAdvancedFiltering&lt;Person&gt;</c>) to replace the default.</summary>
    public interface IAdvancedFiltering<TItem>
    {
        /// <summary>Gives each filterable column a default filter model.</summary>
        List<GridColumn<TItem>> InitAdvancedFilterModels(List<GridColumn<TItem>> GridColumns, FilterOperator DefaultAdvancedFilterOperator);

        /// <summary>Sets <c>AdvShow</c> on the tree's rows.</summary>
        TreeRowNode<TItem> FilterBy(TreeRowNode<TItem> Tree, List<AdvancedFilterModel> advancedFilterList, List<GridColumn<TItem>> GridColumns, CellParams<TItem> cellParams);
    }

    /// <summary>Messages between the parts of a grid.</summary>
    public interface IBlGridMessageService<T>
    {
        /// <summary>Raised for every message.</summary>
        event Action<BlGridActionMessage<T>> OnMessage;

        /// <summary>Sends a message.</summary>
        void SendMessage(BlGridActionMessage<T> actionMessage);
    }

    /// <summary>The grid's simple filters. Register a closed implementation to replace the default.</summary>
    public interface IFiltering<TItem>
    {
        /// <summary>Sets <c>Show</c> on the tree's rows.</summary>
        TreeRowNode<TItem> FilterBy(TreeRowNode<TItem> tree, List<FilterModel> filters, List<GridColumn<TItem>> gridColumns, CellParams<TItem> cellParams);
    }

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 has no implementation).</summary>
    public interface IGridApi<TItem>
    {
        /// <summary>Initializes the API.</summary>
        void Init(List<GridColumn<TItem>> gridColumns);

        /// <summary>Resets the columns.</summary>
        List<GridColumn<TItem>> Reset();
    }

    /// <summary>The grid's grouping. Register a closed implementation to replace the default.</summary>
    public interface IGrouping<TItem>
    {
        /// <summary>Groups the tree by <paramref name="gridColumn"/>.</summary>
        TreeRowNode<TItem> AddGroupByColumn(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, List<GridColumn<TItem>> gridColumns, ref long lastId, CellParams<TItem> cellParams);

        /// <summary>Removes <paramref name="gridColumn"/> from the tree's grouping.</summary>
        TreeRowNode<TItem> RemoveGroupByColumn(TreeRowNode<TItem> tree, GridColumn<TItem> gridColumn, List<GridColumn<TItem>> gridColumns, ref long lastId, CellParams<TItem> cellParams);
    }

    /// <summary>Kept for compatibility (Dnet.Blazor 6.2.1 has no implementation).</summary>
    public interface ILicensing
    {
        /// <summary>Decrypts a license.</summary>
        string Decrypt(string license, string privateKey);
    }

    /// <summary>The grid's sorting. Register a closed implementation to replace the default.</summary>
    public interface ISorting<TItem>
    {
        /// <summary>Moves <paramref name="gridColumn"/> to its next sort state and clears the others.</summary>
        void UpdateOrder(List<GridColumn<TItem>> gridColumns, GridColumn<TItem> gridColumn);

        /// <summary>Sorts the tree's rows by <paramref name="gridColumn"/>.</summary>
        TreeRowNode<TItem> SortBy(TreeRowNode<TItem> Tree, GridColumn<TItem> gridColumn, CellParams<TItem> cellParams);

        /// <summary>Sorts the groups of <paramref name="gridColumn"/> by their value.</summary>
        TreeRowNode<TItem> SortGroupingBy(TreeRowNode<TItem> Tree, GridColumn<TItem> gridColumn, CellParams<TItem> cellParams);
    }
}
