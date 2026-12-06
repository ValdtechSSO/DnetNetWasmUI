using System;
using System.Collections.Generic;

namespace Dnet.NetWasm.Infrastructure.Services
{
    /// <summary>How a <see cref="CustomFilter{TItem}"/> compares a member with the searched text.</summary>
    public enum CustomFilterOperator
    {
        /// <summary>No operator.</summary>
        None = 0,
        /// <summary>Equal (case-insensitive).</summary>
        Equals,
        /// <summary>Starts with (case-insensitive).</summary>
        StartsWith,
        /// <summary>Ends with (case-insensitive).</summary>
        EndsWith,
        /// <summary>Contains (case-insensitive).</summary>
        Contains,
    }

    /// <summary>Kept for compatibility with Dnet.Blazor (the predicates are combined with OR).</summary>
    public enum CustomFilterCondition
    {
        /// <summary>None.</summary>
        None = 0,
        /// <summary>And.</summary>
        And = 1,
        /// <summary>Or.</summary>
        Or = 2,
    }

    /// <summary>Sort direction of a <see cref="CustomSort{TItem}"/> key.</summary>
    public enum CustomSortOrder
    {
        /// <summary>Ascending.</summary>
        Ascending = 1,
        /// <summary>Descending.</summary>
        Descending = 2,
        /// <summary>None.</summary>
        None = 3,
    }

    /// <summary>
    /// Text filter over string members of the items: an item matches when any member matches. Port of Dnet.Blazor's
    /// <c>CustomFilter&lt;TItem&gt;</c> with functions instead of expression trees (no reflection):
    /// <code>CustomFilter&lt;Person&gt;.FilterBy(p =&gt; p.Name).ThenFilterBy(p =&gt; p.Company)</code>
    /// </summary>
    public class CustomFilter<TItem>
    {
        private readonly List<(Func<TItem, string> Member, CustomFilterOperator Operator)> predicates = new();

        private CustomFilter(Func<TItem, string> member, CustomFilterOperator filterOperator) => predicates.Add((member, filterOperator));

        /// <summary>Starts a filter on <paramref name="member"/>.</summary>
        public static CustomFilter<TItem> FilterBy(Func<TItem, string> member, CustomFilterOperator filterOperator = CustomFilterOperator.Contains)
            => new(member ?? throw new ArgumentNullException(nameof(member)), filterOperator);

        /// <summary>Also matches on <paramref name="member"/> (OR).</summary>
        public CustomFilter<TItem> ThenFilterBy(Func<TItem, string> member, CustomFilterOperator filterOperator = CustomFilterOperator.Contains)
        {
            predicates.Add((member ?? throw new ArgumentNullException(nameof(member)), filterOperator));
            return this;
        }

        /// <summary>
        /// The items, in their order, that match <paramref name="filterString"/>. Comparisons are upper-cased with
        /// the invariant culture; a <see langword="null"/> member throws <see cref="NullReferenceException"/>, as the
        /// expression Dnet.Blazor compiles does.
        /// </summary>
        public List<TItem> Apply(IEnumerable<TItem> items, string filterString)
        {
            var value = (filterString ?? string.Empty).ToUpperInvariant();
            var result = new List<TItem>();
            foreach (var item in items)
            {
                foreach (var (member, filterOperator) in predicates)
                {
                    var text = member(item).ToUpperInvariant();
                    var match = filterOperator switch
                    {
                        CustomFilterOperator.Contains => text.Contains(value),
                        CustomFilterOperator.Equals => text.Equals(value, StringComparison.Ordinal),
                        CustomFilterOperator.StartsWith => text.StartsWith(value, StringComparison.Ordinal),
                        CustomFilterOperator.EndsWith => text.EndsWith(value, StringComparison.Ordinal),
                        _ => throw new ArgumentOutOfRangeException(nameof(filterOperator), filterOperator, null),
                    };
                    if (!match) continue;
                    result.Add(item);
                    break;
                }
            }

            return result;
        }
    }

    /// <summary>
    /// Multi-key sort over string members. Port of Dnet.Blazor's <c>CustomSort&lt;TItem&gt;</c> with functions instead
    /// of expression trees:
    /// <code>CustomSort&lt;Person&gt;.ByAscending&lt;string&gt;(p =&gt; p.Name).ThenDescending&lt;string&gt;(p =&gt; p.LastName)</code>
    /// </summary>
    /// <remarks>
    /// Dnet.Blazor sorts with the current culture's comparer. NetWasm has no culture data (B-01), so text is
    /// compared case-insensitively first and lowercase before uppercase on ties (<see cref="DnetTextComparer"/>),
    /// which matches culture-aware order for unaccented text; accented letters sort after <c>z</c>.
    /// </remarks>
    public class CustomSort<TItem>
    {
        private readonly List<(Func<TItem, string> Member, CustomSortOrder Order)> keys = new();

        private CustomSort(Func<TItem, string> member, CustomSortOrder order) => keys.Add((member, order));

        /// <summary>Sorts ascending by <paramref name="member"/> (the type argument is kept from Dnet.Blazor).</summary>
        public static CustomSort<TItem> ByAscending<U>(Func<TItem, string> member) => new(member ?? throw new ArgumentNullException(nameof(member)), CustomSortOrder.Ascending);

        /// <summary>Sorts descending by <paramref name="member"/>.</summary>
        public static CustomSort<TItem> ByDescending<U>(Func<TItem, string> member) => new(member ?? throw new ArgumentNullException(nameof(member)), CustomSortOrder.Descending);

        /// <summary>Then ascending by <paramref name="member"/>.</summary>
        public CustomSort<TItem> ThenAscending<U>(Func<TItem, string> member)
        {
            keys.Add((member ?? throw new ArgumentNullException(nameof(member)), CustomSortOrder.Ascending));
            return this;
        }

        /// <summary>Then descending by <paramref name="member"/>.</summary>
        public CustomSort<TItem> ThenDescending<U>(Func<TItem, string> member)
        {
            keys.Add((member ?? throw new ArgumentNullException(nameof(member)), CustomSortOrder.Descending));
            return this;
        }

        /// <summary>
        /// The items sorted by the keys (stable). With <paramref name="orderStartingBySearchedString"/>, items whose
        /// first key starts with <paramref name="filterString"/> come first, as in Dnet.Blazor.
        /// </summary>
        public List<TItem> Apply(IEnumerable<TItem> items, string filterString, bool orderStartingBySearchedString)
        {
            var list = new List<(TItem Item, int Index)>();
            var index = 0;
            foreach (var item in items) list.Add((item, index++));
            var prefix = (filterString ?? string.Empty).ToUpperInvariant();
            var comparer = DnetTextComparer.Instance;
            list.Sort((a, b) =>
            {
                if (orderStartingBySearchedString)
                {
                    var sa = (keys[0].Member(a.Item) ?? string.Empty).ToUpperInvariant().StartsWith(prefix, StringComparison.Ordinal);
                    var sb = (keys[0].Member(b.Item) ?? string.Empty).ToUpperInvariant().StartsWith(prefix, StringComparison.Ordinal);
                    if (sa != sb) return sa ? -1 : 1;
                }

                foreach (var (member, order) in keys)
                {
                    var c = comparer.Compare(member(a.Item), member(b.Item));
                    if (c != 0) return order == CustomSortOrder.Descending ? -c : c;
                }

                return a.Index.CompareTo(b.Index);
            });
            var result = new List<TItem>(list.Count);
            foreach (var entry in list) result.Add(entry.Item);
            return result;
        }
    }

    /// <summary>
    /// Text order without culture data: case-insensitive (invariant upper case), then lowercase first; <see langword="null"/> first.
    /// </summary>
    public sealed class DnetTextComparer : IComparer<string?>
    {
        /// <summary>The shared instance.</summary>
        public static DnetTextComparer Instance { get; } = new();

        /// <inheritdoc />
        public int Compare(string? x, string? y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x is null) return -1;
            if (y is null) return 1;
            var primary = string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
            if (primary != 0) return primary;
            return -string.CompareOrdinal(x, y);
        }
    }
}
