# ADR-0031: Typed values for a grid column

- **Status:** accepted (2026-12-18).

## Context

A column gives the grid its values through `CellDataFn`, which returns an `object` as in Dnet.Blazor. A number, a date or a
boolean becomes an object for each row every time the grid reads it. Sorting a million rows by an `int` leaves 19.8 MiB in the
heap after the sort keeps its own buffers ([performance](../performance.md#sorting-and-grouping-again-in-one-page-2026-12-18));
most of it is those objects.

Dnet.Blazor's sorts also go through the value's text. An integer or a decimal is parsed from its text with the invariant
culture, and a date from the text the current culture writes. So negative numbers sort first, in no order, in a culture that
writes another minus sign; dates do in a culture whose dates the invariant parse does not read (Spain's 13/5/2024); and no
date sorts by less than a second. The port keeps these results for `CellDataFn`.

The grid may not read a property by its name: there is no reflection in `src`. The app has to hand over a function, as it
already does with `CellDataFn` and `GroupSum`.

## Decision

1. **Four optional functions on `GridColumn<TItem>`,** each from the row to a nullable value: `IntegerDataFn` (`long?`),
   `DecimalDataFn` (`double?`), `DateDataFn` (`DateTime?`) and `BooleanDataFn` (`bool?`). A row without a value returns null.
   A column sets one; if it sets several, the first in that order is used.
2. **A typed function decides how the column sorts, groups and aggregates.** `CellDataFn` stays what the cells show and what
   the filters read, so a column may show a formatted text and sort by the number behind it.
3. **Sorting is by the value itself,** whatever the column's `CellDataType`: the integer, the double, the date's ticks, false
   before true. A row without a value has the smallest key, as before, and so has a double that is not a number.
   `NullValueSortedToEnd` asks the typed function whether a row has a value.
4. **Grouping makes the groups `CellDataFn` would make for the same values:** a group is named by the value's text in the
   current culture, in order of first appearance, with the rows without a value last. The value is found by a number (the
   integer, the double's bits, the date's ticks) and its text is made once per value.
5. **The built-in aggregates read the typed function:** `Sum`, `Average`, `Min` and `Max` of an integer or decimal column,
   `Min` and `Max` of a date column, and `Count` of the rows with a value.
6. **An update uses the same keys.** The paths that place changed rows in a sorted list, and that check whether a row
   changed groups, read the typed function too.
7. **The functions take the row, not a `CellParams`,** as `GroupSum` does, and may be called more than once for a row.

## Consequences

- Off by default: a column without a typed function sorts, groups and aggregates as Dnet.Blazor's.
- **A typed column can sort differently from the same column without one,** where Dnet.Blazor's order comes from the value's
  text: negative numbers and dates in the cultures above, dates within a second, doubles beyond decimal's range.
  [GridTypedDataTests](../../../tests/Dnet.NetWasm.UnitTests/GridTypedDataTests.cs) check that the two agree on integers,
  one-decimal doubles, dates to the second and booleans in the invariant culture and en-US, equal rows included.
- The two functions of a column are the app's to keep consistent. If `CellDataFn` shows another value than the typed function
  returns, the column sorts by the one and filters by the other.
- Measured in the AOT build with a million rows ([performance](../performance.md#typed-column-values-2026-12-18)): sorting by
  an integer or a decimal column and grouping by an integer one take about 30% less, and leave a quarter to a third of what
  they left in the heap.
- Filters still read `CellDataFn`: a number filter makes an object per row. Not changed here.
- A text column needs none of this: a string is already a reference.
