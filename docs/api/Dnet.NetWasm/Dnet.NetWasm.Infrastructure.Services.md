# Dnet.NetWasm.Infrastructure.Services

Assembly `Dnet.NetWasm`. [Index](../README.md)

## CustomFilter<TItem>

```csharp
public class CustomFilter<TItem>
```

Text filter over string members of the items: an item matches when any member matches. Port of Dnet.Blazor's `CustomFilter<TItem>` with functions instead of expression trees (no reflection): CustomFilter<Person>.FilterBy(p => p.Name).ThenFilterBy(p => p.Company)

- `public List<TItem> Apply(IEnumerable<TItem> items, string filterString)`: The items, in their order, that match `filterString`. Comparisons are upper-cased with the invariant culture; a `null` member throws `NullReferenceException`, as the expression Dnet.Blazor compiles does.
- `public static CustomFilter<TItem> FilterBy(Func<TItem, string> member, CustomFilterOperator filterOperator = 4)`: Starts a filter on `member`.
- `public CustomFilter<TItem> ThenFilterBy(Func<TItem, string> member, CustomFilterOperator filterOperator = 4)`: Also matches on `member` (OR).

## CustomFilterCondition

```csharp
public enum CustomFilterCondition
```

Kept for compatibility with Dnet.Blazor (the predicates are combined with OR).

- `And = 1`: And.
- `None = 0`: None.
- `Or = 2`: Or.

## CustomFilterOperator

```csharp
public enum CustomFilterOperator
```

How a `CustomFilter` compares a member with the searched text.

- `Contains = 4`: Contains (case-insensitive).
- `EndsWith = 3`: Ends with (case-insensitive).
- `Equals = 1`: Equal (case-insensitive).
- `None = 0`: No operator.
- `StartsWith = 2`: Starts with (case-insensitive).

## CustomSort<TItem>

```csharp
public class CustomSort<TItem>
```

Multi-key sort over string members. Port of Dnet.Blazor's `CustomSort<TItem>` with functions instead of expression trees: CustomSort<Person>.ByAscending<string>(p => p.Name).ThenDescending<string>(p => p.LastName)

- `public List<TItem> Apply(IEnumerable<TItem> items, string filterString, bool orderStartingBySearchedString)`: The items sorted by the keys (stable). With `orderStartingBySearchedString`, items whose first key starts with `filterString` come first, as in Dnet.Blazor.
- `public static CustomSort<TItem> ByAscending<U>(Func<TItem, string> member)`: Sorts ascending by `member` (the type argument is kept from Dnet.Blazor).
- `public static CustomSort<TItem> ByDescending<U>(Func<TItem, string> member)`: Sorts descending by `member`.
- `public CustomSort<TItem> ThenAscending<U>(Func<TItem, string> member)`: Then ascending by `member`.
- `public CustomSort<TItem> ThenDescending<U>(Func<TItem, string> member)`: Then descending by `member`.

## CustomSortOrder

```csharp
public enum CustomSortOrder
```

Sort direction of a `CustomSort` key.

- `Ascending = 1`: Ascending.
- `Descending = 2`: Descending.
- `None = 3`: None.

## DnetTextComparer

```csharp
public sealed class DnetTextComparer : IComparer<string>
```

Text order without culture data: case-insensitive (invariant upper case), then lowercase first; `null` first.

- `public DnetTextComparer()`
- `public static DnetTextComparer Instance { get; }`: The shared instance.
- `public int Compare(string x, string y)`
