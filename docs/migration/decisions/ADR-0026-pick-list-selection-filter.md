# ADR-0026: PickList selection filter, beyond Dnet.Blazor

- **Status:** accepted (2026-12-17).

## Context

`PickList` is a port of Dnet.Blazor's: a search, a counter with "select page" and "clear", a switch per item and a paginator. A
long list with a selection spread over its pages gives no way to see only what is selected, or only what is not.

DnetAngular's PickList has a third action for it: a button that cycles the list through every item, the selected ones and the
ones that are not, with the filter as two-way state and, with a provider, as part of the request.

## Decision

1. **Opt-in, and nothing changes when off.** Without `ShowSelectionFilter` and with the default filter, the markup, the requests
   and the behaviour are Dnet.Blazor's.
2. **API.**
   - `PickListSelectionFilter`: `All`, `Selected`, `Unselected`.
   - `PickList.ShowSelectionFilter` renders the button, first among the actions as in DnetAngular.
   - `SelectionFilter` (a `Signal<PickListSelectionFilter>?`), `DefaultSelectionFilter` and `SelectionFilterChanged`, the port's
     two-way pattern: the button writes the signal and raises the action once; the app's writes are followed and raise nothing.
     The filter works without the button.
   - `PickListItemsProviderRequest.SelectionFilter`, an init property with `All` as default, so the record's constructor and the
     providers that exist are unchanged. The provider filters with the app's own selected keys, which the app owns.
3. **Behaviour**, as in DnetAngular.
   - Local items: the filter applies before the search; while it filters, a change of selection changes the list at once (an
     item switched off leaves the selected ones). The counter keeps counting the whole list.
   - Another filter starts at the first page. A provider is then asked again with a new filtered count; while it filters,
     another selection asks again on the page shown.
   - With nothing left, the list shows the "no results" text when a search or a filter is the reason, the "no items" one
     otherwise.
4. **The button.** A `DnetButton` like the other two, with `aria-pressed`, its label as text and as `title`, and the classes
   `dnet-pick-list-filter`, plus `dnet-pick-list-action-active` and `dnet-pick-list-filter-selected` or
   `dnet-pick-list-filter-unselected` while it filters. They have no rule in the vendored stylesheet; the modern theme's
   stylesheet (ADR-0025) draws the three states as icons.
5. **Texts without new catalog entries.** The control texts are Dnet.Blazor's file and have none for the filter (ADR-0003,
   ADR-0020). `PickListStrings` gains `SelectionFilterAllLabel`, `SelectionFilterSelectedLabel` and
   `SelectionFilterUnselectedLabel`; their defaults are put together from entries that exist ("Filter", the counter's
   "Selected", "False"): `Filter`, `Filter: Selected`, `Filter: Selected = False`. An app gives its own wording through
   `Strings` or a registered `PickListStrings`, as the showcase does.

## Consequences

- The default label of the third state is built from catalog words and reads stiffly; proper entries belong in Dnet.Blazor's
  catalog first.
- With a filter on, a provider is asked again on each change of selection.
- If Dnet.Blazor gains this filter, its names, markup and texts replace these.
