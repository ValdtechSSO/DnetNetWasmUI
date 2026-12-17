# ADR-0022: Grid options Dnet.Blazor declares and does not use, localized booleans and partly selected groups

- **Status:** accepted (2026-12-17).

## Context

Dnet.Blazor's `GridOptions` has `ColumnWidth` (200), `NullValueSortedToEnd` (true) and, in the port, `FilterDebounceMilliseconds`
(250); none has an effect. Its cells show a boolean as `True` or `False` whatever the language, although the control texts have
`Grid.True` and `Grid.False` (the advanced filter uses them). A group's checkbox is checked or not from the group row's own state:
when one row of a selected group is deselected it stays checked. DnetAngular's grid honours the three options, localizes
booleans and shows a partly selected group as indeterminate.

## Decision

1. **What Dnet.Blazor does stays the default.** Each change below is off, or the same as before, unless the app sets it. The
   exception is the group checkbox (point 6), which adds a state Dnet.Blazor does not show and changes none it does.
2. **`GridOptions.ColumnWidth`** is the width of a column declared without one (`Width` of 0 or less), applied when the columns are
   laid out. `null` leaves such a column without a width, as before. Every column of the sample pages declares its width.
3. **`GridOptions.NullValueSortedToEnd`** puts the rows without a value in the sorted column last in ascending order too.
   - Its default is now `false`. Dnet.Blazor declares `true` and ignores it, and its sort takes a row without a value as the
     smallest: first ascending, last descending. Keeping `true` would change the order of every grid.
   - The sorting service is unchanged (its keys, caches and the equivalence tests with Dnet.Blazor's algorithm). After an
     ascending sort the grid moves the rows whose `CellDataFn` returns null after the others, keeping their order, in each group.
     Group rows are not moved.
   - With the option set and an ascending sort, a batch of changed rows (`UpdateRowsByKeyAsync`, `SetRowDataAsync`) takes the full
     update: the incremental one places rows by the service's keys.
4. **`GridOptions.FilterDebounceMilliseconds`** is the pause of the header's filter fields (`DnetInputText.DebounceTime`), 250 by
   default where the input's own default applied (300). Zero filters on each change.
5. **`GridOptions.LocalizeBooleans`** (new, off by default).
   - A cell whose value is a `bool` shows `Grid.True` or `Grid.False`, and follows the language.
   - A boolean column's filter field takes those words: a text found in one of them becomes that value for the filtering
     service (and for the search model with server-side filtering), a text found in both filters nothing, and any other text
     is passed as it is, so `true` and `false` still work. The service itself keeps matching the values' own text.
   - Group rows of a boolean column and aggregates keep the values' own text.
6. **Partly selected groups.** With multiple selection, a group's checkbox has the `indeterminate` property while some of the rows
   under it are selected and some are not. Rows that are not selectable or that `DisableRow` disables do not count.
   - The group row's own state, the checkbox's `checked` and the cascade of a click are Dnet.Blazor's.
   - The stylesheet draws the checkbox itself and has no rule for that state, and it is vendored (ADR-0002): the box gets an
     inline style from the checkbox's own tokens (the checked face and a dash in the mark's colour). The style is there only
     while the group is partial.
   - The state is computed per mounted group, ends at the first pair of a selected and an unselected row, and is kept until
     the selection or the rows change, so scrolling does not walk the groups again.

## Consequences

- `GridOptions.NullValueSortedToEnd` no longer has Dnet.Blazor's default value. An app that set it to `true`, with no effect
  until now, gets the rows without a value last. The sample's `/BlGrid` page does, as in the Blazor sample (`/GroupingExample`
  too, where no column sorts): its rows without an age now come last when the age is sorted ascending, where the Blazor sample
  shows them first.
- A column declared with `Width = 0` to share the free space only now starts from `ColumnWidth`; `ColumnWidth = null` restores it.
- The filter fields react 50 ms sooner by default.
- If Dnet.Blazor gives these options a meaning, or a rule for the indeterminate checkbox, its behaviour and its rule replace these.
