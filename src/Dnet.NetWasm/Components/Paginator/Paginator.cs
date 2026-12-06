using System;
using Dnet.NetWasm.Localization;

namespace Dnet.NetWasm.Components.Paginator
{
    /// <summary>Page arithmetic (Dnet.Blazor's <c>IPaginator</c>).</summary>
    public interface IPaginator
    {
        /// <summary>The start index and count of a page.</summary>
        Tuple<int, int> GetRangePage(int currentPage, int pageSize, int totalItems);

        /// <summary>"1 - 5 of 20".</summary>
        string GetRangeLabel(int page, int pageSize, int length);
    }

    /// <summary>The default <see cref="IPaginator"/>.</summary>
    public class Paginator : IPaginator
    {
        private readonly DnetLocalizer? localizer;

        /// <summary>Creates the paginator; the range label uses <paramref name="localizer"/> (Spanish by default).</summary>
        public Paginator(DnetLocalizer? localizer = null) => this.localizer = localizer;

        /// <inheritdoc />
        public Tuple<int, int> GetRangePage(int currentPage, int pageSize, int totalItems) =>
            new((currentPage - 1) * pageSize, Math.Min(pageSize, totalItems - (currentPage - 1) * pageSize));

        /// <inheritdoc />
        public string GetRangeLabel(int page, int pageSize, int length) =>
            DnetPaginator.RangeLabel(page, pageSize, length, (localizer ?? DnetLocalizer.SpanishFallback)["Paginator.Of"]);
    }
}
