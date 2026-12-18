# Compatibility: Dnet.Blazor → Dnet.NetWasm

How the Blazor API maps to the NetWasm.UI port, what changed on purpose and what is limited. One section
per ported component; families not yet ported are listed in component-matrix.md.

## General mapping

| Dnet.Blazor | Dnet.NetWasm | Notes |
|---|---|---|
| `Dnet.Blazor.Components.<Family>` | `Dnet.NetWasm.Components.<Family>` | Same type names (`DnetButton`, `DnetBadge`, …) and enums. |
| `[Parameter] T X` | `Prop<T> X` (a value, a signal/computed, or `new(() => …)`) | Reactive: the component follows the parent's signals without rebuilding. Plain properties only where Blazor never re-reads them. |
| `@bind-Value` / `Value` + `ValueChanged` | `Signal<T>? Value` (controlled, `@bind-Value` in `.nwui`), `DefaultValue` (uncontrolled), `Action<T>? ValueChanged` | `ValueChanged` fires once per user change, never for programmatic writes. |
| `EventCallback` / `EventCallback<T>` | `Action` / `Action<T>` | Names unchanged (`OnClick`). |
| `RenderFragment ChildContent` / named fragments | `Slot? ChildContent` / `Slot? IconContent` | In `.nwui`: content between the tags and `<template slot="IconContent">`. |
| `AdditionalAttributes` (`CaptureUnmatchedValues`) | `Attributes` (`Content[]`), applied with `Splat` | Lowercase attributes and `@on…` handlers on a component tag. `class`/`style` are joined; each component keeps Dnet.Blazor's class order and precedence: where the Razor markup is `class="…" @attributes` (accordion, tab group) a caller class replaces the component's, and where the component's class is written after the caller's (radio input) it wins (ADR-0010). |
| `.razor` component (markup + `@code`) | `.nwui` template + code-behind `partial` class | Every library component is authored this way (ADR-0010). |
| `AddDnetBlazor()` | `new Services().AddDnet()` passed to `BrowserApp.Start(root, services)` | Registers `DnetLocalizer`, `ISpinnerService`, `IOverlayService`, `IDialogService`, `IToastService`, `ITooltipService`, `IConnectedPanelService` and `IFloatingPanelService`. |
| `<DnetOverlay BaseZindex="1100">` in `MainLayout` | `new DnetOverlay { BaseZindex = 1100 }` placed once in the app's root component | The container all overlays render into (ADR-0004). |
| `Service.Open(typeof(MyContent), parameters, …)` | `Service.Open(r => new MyContent { … }.Render(), …)` | Content is a factory instead of a component `Type` plus a parameter dictionary (no reflection). Inside it, `Use(DnetOverlay.CurrentReference)` replaces the cascading `OverlayReferenceId`. |
| `_content/Dnet.Blazor/dnet-blazor.js` | `_content/Dnet.NetWasm/assets/dnet.mjs` (`<script type="module">`) | Needed by Spoiler, PillTabs, the overlay focus trap and scroll block, DesktopLayout's stored minified state, the grid's behaviour and every `DnetVirtualize` list, the Select, Autocomplete and List panels included (ADR-0006, ADR-0008, ADR-0012, ADR-0013, ADR-0016). |
| `IDnetLocalizer` (scoped) | `DnetLocalizer` (one per app) | `Culture` is a `DnetCulture` (not `CultureInfo`, see ADR-0003); `this[key]`, `Format`, `SetCulture`, `Changed` keep their meaning. |
| `DnetLocalizationObserver` + `StateHasChanged` | nothing | Text bound with `Text(() => localizer[...])` updates in place. |
| `Virtualize<TItem>` (`Microsoft.AspNetCore.Components.Web.Virtualization`) | `DnetVirtualize<TItem>` (`Dnet.NetWasm.Components.Virtualize`) | A port of ASP.NET Core 11's component with the same parameters and types; rows are `Func<TItem, Node>` (ADR-0016). |
| `_content/Dnet.Blazor/dnet-blazor-styles.css` | `_content/Dnet.NetWasm/assets/dnet-styles.css` (linked automatically) | Byte-identical content. |
| `_content/Dnet.Blazor/styles/theme/<name>.css` | `_content/Dnet.NetWasm.Themes/styles/theme/<name>.css` (package `Dnet.NetWasm.Themes`) | Activate with `data-dnet-theme` exactly as before. |

Every enum maps to its CSS class through an explicit switch (no reflection); an undefined value throws
`ArgumentOutOfRangeException` like Dnet.Blazor's `Enum.IsDefined` checks.

### Using Dnet components from an app's `.nwui` templates

- Non-generic components work as tags: `<DnetButton Variant="@DnetButtonVariant.Outlined" @onclick="Save">Save</DnetButton>`,
  `<DnetFormField Label="Name" UseClearButton="@true"><DnetInputText Field="@name" /></DnetFormField>`.
- A literal attribute value is a string. Enums, booleans and numbers need `@` (`Size="@DnetButtonSize.Small"`,
  `Disabled="@true"`, `MaxHeight="@(120)"`). A `Prop<T>` given `@expr` follows the expression's signals.
- Generic components (`DnetPillTabs<T>`, `DnetSelect<TItem, TValue>`, `DnetAutocomplete<TItem, TValue>`,
  `DnetInputNumber<T>`, `DnetInputDate<T>`, the radio group and button) cannot be used from a consuming
  app's templates with NetWasm.UI 0.22 (B-14). Create them in C#, or wrap them in a non-generic component.

## DnetButton

- Same markup: `<button class="dnet-button dnet-button-size-* dnet-button-variant-* [dnet-button-initial-focus] [caller]">`
  with `.dnet-button-wrapper`, optional decorative `.dnet-button-icon` and `.dnet-button-focus-overlay`.
- A caller `type` attribute is ignored in favour of `ButtonType`, as in Dnet.Blazor.
- **Upstream behaviour kept:** `InitialFocus` only adds `dnet-button-initial-focus`. Its doc comment in
  Dnet.Blazor says the button "receives focus after it is rendered", but 6.2.1 has no code that moves
  focus (`_focusElement` is captured and never used). The port keeps the observable behaviour; fixing it
  is a DnetBlazor decision (blockers.md, B-05).

## DnetBadge

- `Content` is `Prop<object?>`, formatted with the selected `DnetCulture` as Dnet.Blazor's
  `Convert.ToString(Content, culture)` does (numbers without grouping, culture decimal separator).
  C# cannot convert a literal to `Prop<object?>` implicitly, so write `Content = new(5)`,
  `Content = new("NEW")` or `Content = new(() => count.Value)`; in `.nwui`, `Content="@count.Value"`.
- `aria-disabled` set by the component wins over a caller's, as in Dnet.Blazor.

## DnetSkeleton

- Same markup and attributes (`data-visible`, `data-animate`, `aria-hidden` standalone, `aria-busy` with
  content, `inert` + `aria-hidden` on `.dnet-skeleton-content`). `Width`/`Height` become the
  `--_width`/`--_height` custom properties after the caller's `style`; the separator is `;` without the
  extra space Dnet.Blazor writes (no effect on computed styles).
- Content stays mounted while `Visible` toggles; its state (typed text, counters) is preserved.

## DnetSpinner

- Driven by `ISpinnerService` (`Show`, `Hide`, `UpdateCounter`) with the same debounce and counter rules.
  The obsolete `UdateCounter` misspelling is not carried over.
- Dnet.Blazor renders nothing, or a mask and the spinner as siblings. A NetWasm.UI component has one root,
  so both live in `<div style="display: contents" data-dnet-host="spinner">`, which creates no box:
  positioning against the parent is unchanged.
- `Service` lets a caller pass a service explicitly; by default the app's registered one is injected.

## DnetSlideToggle

- No `EditContext` yet (forms are Phase 5): the value is a `Signal<bool>` (controlled) or
  `DefaultValue`, with `ValueChanged`. When the forms adapter lands, the field CSS classes
  (`modified`/`valid`/`invalid`) will be added like the Dnet inputs do.
- Caller attributes go to the native `<input>` (id, name, aria-*, class, events). Dnet.Blazor also mirrors a
  caller `class`/`style` onto the visual host; NetWasm.UI cannot split a component's attributes, so use
  `HostClass`/`HostStyle` for that (ADR-0005).

## DnetChip, DnetChipList

- Same markup, keyboard (Enter/Space toggle), single/multi selection rules and inline colours (only when
  set). Chips register with the list through a context instead of a cascading parameter.
- `Selected` is reactive: a new value from the parent is applied, as a Blazor parameter update does. Blazor
  also re-applies an *unchanged* `Selected` on every parent re-render, overwriting the user's click; with
  signals that only happens when the value changes.
- `Value` stays a plain string (it is the chip's identity in callbacks).
- `DnetChip.OnSelectionChange` exists for compatibility; Dnet.Blazor 6.2.1 never raises it, nor does the port.
- `aria-disabled="true"` instead of Blazor's empty `aria-disabled=""` (ADR-0007).
- A chip outside a `DnetChipList` works on its own instead of throwing.
- Caller attributes are a port addition (Dnet.Blazor's chip has none). A caller `class` is joined after the
  chip's classes. A caller `style` and the inline colours both write `style`, and whichever wrote last wins,
  so set colours through the colour properties instead.

## DnetSpoiler

- Same `<dnet-spoiler>` custom element, unchanged; load `_content/Dnet.NetWasm/assets/dnet.mjs` (ADR-0006).
- `Expanded` is a `Signal<bool>` (`@bind-Expanded`), `DefaultExpanded` for uncontrolled use, `ExpandedChanged`
  as before. Ids come from `UseId` (`dnet-spoiler-<n>`) instead of a GUID.

## DnetTimeline, DnetTimelineItem

- Same markup; every parameter is reactive (status, labels, timestamps). Enum names map through switches.

## DnetExpansionPanel, DnetExpansionPanelItem

- Same markup and public methods (`ExpandAll`, `ExpandPanels`, `CloseLastOpenedPanel`, `IsExpanded`,
  `Expand`); item ids are registration numbers as before.
- **Fixed upstream bug:** in single-open mode Dnet.Blazor cannot reopen the panel that was last opened;
  the port can (blockers.md, B-07).

## DnetTabGroup, DnetTab

- Same `mat-tab-*` markup, keyboard (arrows, Home/End, Enter/Space; disabled and hidden tabs skipped),
  selection, `SelectedTabId`, `OnTabClicked` and pagination (scroll by a third, scroll the selected label
  into view). Measurements use the framework's `GetRect` instead of JS interop; the header measures once
  after mount, as Dnet.Blazor does after its first render.
- `HeaderTemplate` was a component `Type` activated by Blazor; NetWasm has no reflection, so it is a
  factory: `HeaderTemplate = () => new MyHeader()`.
- `DnetTab` renders an empty text node where it is placed (Blazor renders nothing).
- `aria-selected="true|false"` and `aria-disabled="true"` instead of Blazor's empty values (ADR-0007).

## DnetPillTabs\<TValue\>

- Same markup, `<dnet-pill-tabs-viewport>` custom element and document keyboard handler (ADR-0006).
- `Value` is a `Signal<TValue?>` (`@bind-Value`); without it the first enabled tab starts selected, as in
  Dnet.Blazor. `ItemTemplate` and `ChildContent` are `Slot<DnetPillTabItem<TValue>>`.
- The selected panel's content sits in a `display: contents` wrapper inside the panel (a NetWasm.UI
  conditional branch needs one root node). Counts are formatted with the Dnet culture.

## DnetInputCheckbox, DnetInputRadioGroup\<TValue\>, DnetInputRadioButton\<TValue\>

- Same markup. Checkbox: controlled/uncontrolled with `ValueChanged`. Radio group: `Value` signal,
  `DefaultValue`, `ValueChanged`, `Name`, nested groups found by name.
- Values are compared directly instead of parsed back from the input's string (no `BindConverter`).
- The radio group has no element in Dnet.Blazor; here its radios sit in a `display: contents` host.
- No `EditContext` field classes yet (forms phase).

## DnetSlider

- Same markup, snapping (`Min + n × Step`, away from zero), clamping, range constraints, tick marks
  (at most 201), labelling rules and events (`OnInput`, `OnChange`, `OnDragStart`, `OnDragEnd`).
- `Value`, `StartValue`, `EndValue` are signals; `DefaultValue`, `DefaultStartValue`, `DefaultEndValue`
  for uncontrolled use. `FocusAsync(thumb)` is `Focus(thumb)`.
- `InputAttributes`/`StartInputAttributes`/`EndInputAttributes` are `IReadOnlyDictionary<string, string>`
  (string values) and keep the protected-attribute filter and class appending.
- Value text uses the Dnet culture (`0.########`) unless `DisplayWith` is set.
- Tick marks sit in a `display: contents` span inside the track.
- No `EditContext` validation classes or `aria-invalid` yet (forms phase; `ValueExpression` and friends
  are not part of the port until then).

## Overlays: DnetOverlay, IOverlayService, OverlayReference

- Same container, backdrop, host and pane markup, inline styles, classes, ARIA and z-index scheme
  (backdrop = base + n, host + 1, pane + 2). Global and flexible connected placement are ported from
  `DnetOverlayPane`/`DnetOverlayHost`; below 1024 px panels open centred with a dark backdrop, as in
  Dnet.Blazor (ADR-0004).
- `OverlayReference` keeps `Close`, `Attached`, `Detached`, `IsAttached`, `Detach`, `RequestPositionUpdate`,
  `UpdateSize`, `UpdateContent` and `Dispose`; `GetOverlayReferenceId()` is unchanged.
  `IOverlayService.RequestConfigurationUpdate` re-applies the pane's styles and its ARIA names, as
  Dnet.Blazor re-renders the pane.
- Focus trap, initial focus, focus return and scroll blocking are done by `<dnet-focus-trap>` and
  `<dnet-scroll-block>` from `dnet.mjs` (ADR-0008). Without `dnet.mjs` overlays still open, close and
  position, but focus is not trapped or restored and the page scrolls behind modals.
- Outside presses are detected by hit-testing pane rectangles from the topmost overlay down, not by DOM
  ancestry (ADR-0008).
- **Fixed upstream bug:** in WebKit, Dnet.Blazor's focus trap lets Tab leave a dialog from its last text
  field; the port brings focus back inside (blockers.md, B-11).
- A connected host gets its bounding-box class after the pane's first measurement, as in Dnet.Blazor; the
  port additionally keeps the pane `visibility:hidden` until it is placed and ignores 0×0 measurements, so
  no frame shows it unplaced.
- **Differences:** Escape closes the topmost overlay with `CloseOnEscape` even if another handler called
  `preventDefault` on the event (Dnet.Blazor checks `defaultPrevented`; NetWasm.UI document listeners do
  not expose it). Dnet.Blazor moves the overlay container into an element that enters fullscreen; the port
  does not. The viewport is the overlay container's client rectangle. Dnet.Blazor reads the page scroll
  offset only to push an overlay back on screen (`WithPush`, which no Dnet service enables); the port takes
  it as 0 there.

## Dialog (IDialogService, DnetDialog)

- `Open(content, DialogConfig)` and `Close(OverlayResult)`; centred, `Block` scroll, `role="dialog"`,
  `aria-modal="true"`, same `dnet-dialog-*` markup and close icon, title through `TextLocalizer`.
  `DialogConfig` keeps every property and default (`Width`/`Height` `"100%"`, `CloseOnEscape`,
  `TrapFocus`, `RestoreFocus` true).

## Toast (IToastService, DnetToastStack, DnetToast)

- One overlay per position and theme holding a stack; `MaxVisible` with a queue; success/info in the polite
  live region, warning/danger in the assertive one; hover and focus pause the countdown; Escape and the
  close button close; actions are `DnetButton`s that run `OnClick` and then close.
- `Show(ToastConfig, Func<OverlayReference, Content>? content)` replaces the `Type`-based overload.
- **Upstream behaviour kept:** Dnet.Blazor writes `@onanimationend` on the progress bar, but Blazor has no
  `animationend` event, so it is rendered as a literal attribute and never runs: toasts close on their timer
  only. The port does the same and does not render the literal attribute (blockers.md, B-10).

## Tooltip (ITooltipService, DnetTooltipPanel)

- Eight positions in Dnet.Blazor's order with the same arrow classes; the class follows the position actually
  used. `ShowDelay` returns a placeholder reference (negative id) that `Close` cancels; `HideDelay` waits;
  a trigger reuses its open tooltip; the pane never takes focus; the trigger gets `aria-describedby`.
- `Show(config, Element trigger)` and `Show(config, Func<Content> content, Element trigger)` replace
  `ElementReference` and the `Type`-based overload. **Difference:** `aria-describedby` replaces any value
  the trigger already had while the tooltip is open (Dnet.Blazor appends through JS).

## ConnectedPanel (IConnectedPanelService, DnetConnectedFloatingPanel)

- `ToggleMenu`, `Open`, `Close`; four positions (below/above × start/end), locked position, 8 px viewport
  margin, transparent backdrop that closes on press; centred with a dark backdrop below 1024 px.
  The origin is an `Element` instead of an `ElementReference`.

## FloatingPanel (IFloatingPanelService, DnetFloatingPanel)

- `Show(content, FloatingPanelConfig)`, `Close`; the same edge positions (`FloatingPanelPostion`), offsets, margins, ARIA and
  focus options. `UpdateContent` replaces the content in place. The content sits in a
  `display: contents` wrapper inside `.dnet-floating-panel-container` (a NetWasm.UI component has one root).

## Forms: DnetFormField, DnetInputText, DnetInputTextArea, DnetInputNumber\<T\>, DnetInputDate\<T\>, PropertyDisplay

- Same markup, classes and ARIA: label, required mark, prefix and suffix, clear button or empty icon, hint,
  error, pending indicator and "Comprobando…", faulted status, character counter, `dnet-control-disable`;
  inputs with `mat-input-element` and the field classes. Computed-style parity in four themes (/InputText,
  and the profile editor in the dialog and floating panel).
- **Binding (ADR-0009).** `EditForm` + `@bind-Value` + DataAnnotations become a NetWasm.UI `Form` with
  `Field<T>`s and explicit rules:

  | Dnet.Blazor | Dnet.NetWasm |
  |---|---|
  | `<EditForm Model="person">` + `<DataAnnotationsValidator />` | `var form = new Form();` |
  | `[Required] public string Name` | `form.Field(person.Name, DnetValidators.Required<string>("Name"))` |
  | `[Range(0, 50, ErrorMessage = "…")]` | `DnetValidators.Range(0, 50, "Age", "…")` (`int`), `NullableRange(0, 50, "Age", "…")` (`int?`) |
  | `[RegularExpression(p, ErrorMessage = "…")]`, `[EmailAddress]`, `[StringLength]` | `DnetValidators.RegularExpression(p, "Email", "…")`, `EmailAddress`, `StringLength` |
  | `<DnetInputText @bind-Value="person.Name" />` | `new DnetInputText { Field = name }` (or `Value`/`DefaultValue`/`ValueChanged` without a form) |
  | `<ValidationMessage For="…" />` in `ErrorContent` | any content reading `field.Error` |
  | `OnValidSubmit` | `form.Submit(() => …)` |
  | `EditContext.RegisterAsyncFieldValidator` | `DnetFieldValidation.AddAsync(field, (value, token) => …)` |
  | `IsValidationPending` / `IsValidationFaulted` | `DnetFieldValidation.IsValidationPending/IsValidationFaulted(field)` |

- Behaviour kept: a user change marks the field modified (here `Touched`) and validates it; values set
  from code move the label and clear button without marking it or raising `ValueChanged`; errors show in
  the field only once the user changed it; after a submit, untouched invalid inputs get `invalid` and
  `aria-invalid` but no message in the field; parsing errors keep the rejected text, name the field and
  follow the language; `OnStopTyping` after `DebounceTime` in immediate mode; number inputs commit on
  `change` by default; the counter follows typing before the debounced announcement.
- `DisplayName` (or the field's label) names the field in parsing errors; Blazor reads the model's
  `[Display]`/property name through reflection.
- `DnetInputNumber.Id` is rendered only when set (Dnet.Blazor writes `id=""` when it is empty).
- `DnetInputDate`: `DateTime`/`DateTimeOffset`; `DateOnly`/`TimeOnly` need a .NET target (ADR-0009).
- A caller `aria-invalid`/`aria-busy` cannot override the component's (B-03).
- **Fixed upstream bug:** a text area without `MaxCharacters` was not editable (`maxlength="0"`, B-12).
- `IFormEventService`/`FormEventService` keep their members; each form field creates its own (no DI).
- **No public `DnetInputBase<TValue>` (B-15).** The inputs share the internal `DnetInputCore<TValue>` by
  composition, because a `.nwui` template cannot derive from a custom base (ADR-0010). Every input keeps
  its members (`Value`, `DefaultValue`, `ValueChanged`, `Field`, `DisplayName`, `Disabled`,
  `ImmediateResponse`, `DebounceTime`, `PlaceHolder`, `OnStopTyping`, `OnClearInput`, `InputElement`,
  `Focus()`); subclassing the base to write a new input is not available.

## Select: DnetSelect\<TItem, TValue\>, DnetSelectPanel\<TItem\>

- Same markup and ARIA: `div.dnet-plain-select[role=combobox]` with `aria-label`, `tabindex`,
  `aria-haspopup="listbox"`, `aria-expanded` and `aria-disabled`; placeholder, single value, value template
  or comma-separated multi-select text. The panel opens in a connected overlay anchored to the form field's
  control container (four positions, locked, 8 px margin, transparent backdrop, reposition on scroll;
  centred below 1024 px) with header, close button and the option templates. Enter, Space and ArrowDown
  open; Escape closes (the panel has no arrow-key navigation in Dnet.Blazor 6.2.1 either).
- Bound like the form inputs (ADR-0009). `ValueConverter` is a `Func<TItem, TValue>` instead of an
  `Expression`: the selected item is the first whose converted value equals the bound value (Dnet.Blazor
  finds it by reflection). The displayed value follows values written from code; Dnet.Blazor only refreshes
  it when the items or the language change.
- `AriaLabel` replaces reading `aria-label` from the caller's attributes (B-03); the fallback chain is
  `DisplayName`, `ResponsiveLabel`, then the localized "Select option" (Dnet.Blazor also tries the model's
  display name).
- `Items` is a `Prop<List<TItem>>`; a new list rebuilds the options, as a new reference does in Blazor.
  `RefreshData` keeps its meaning (dependent selects).
- Options are virtualized as in Dnet.Blazor: `DnetVirtualize` with `ItemSize` = `ItemHeight` and the selected row as
  `InitialItemIndex`, so the panel opens at the selection (ADR-0016). Each option is a `DnetSelectPanelItem<TItem>`, a public part of
  the panel with the same markup.
- Multi-select: the checkbox's click does not also reach the option (both toggle in Dnet.Blazor's code; no
  sample exercises it). The clear button Dnet.Blazor builds but never renders is not ported.

## Autocomplete: DnetAutocomplete\<TItem, TValue\>, DnetAutocompletePanel\<TItem\>

- Same input attributes and panel markup: the panel opens on focus with every item, has its own search field
  (`DnetFormField` + `DnetInputText`) whose text becomes the autocomplete's text, and closes on Tab, Escape,
  the close button or a choice. Typing filters after `DebounceTime` with `FilterBy` (any member) and lists
  items that start with the text first, each group sorted with `SortBy`. Server-side mode (`EnableServerSide`)
  raises `OnStopTyping` and takes `UpdateData`. Verified step by step against the running sample (same
  suggestions in the same order, same value and classes).
- `aria-expanded="true|false"` and `aria-disabled="true"` instead of Blazor's empty booleans (ADR-0007).
  `AriaLabel` as for the select.
- Suggestions are virtualized as in Dnet.Blazor (`DnetVirtualize` with `ItemHeight` and `OverscanCount`, ADR-0016). Compared with the
  running sample: the same rows at opening (14 of 217), after scrolling and at the bottom, with the same spacer heights and scroll
  range. Each suggestion is a `DnetAutocompletePanelItem<TItem>` with the same markup. `FooterContent` renders nothing (Dnet.Blazor
  6.2.1 renders the fragment object's type name).

## List: DnetList\<TItem\>, ListOptions\<TItem\>, RowNode\<TItem\>, DnetListDragAndDropService\<TItem\>

- Same markup, classes and ARIA:
  - search form with the field and the search icon;
  - header with its text, sort icon and select-all checkbox;
  - rows with prefix, content, suffix and check (`dnet-row-selected`, `dnet-item-fadeout`, `draggable`);
  - footer with the paginator or `List.Count`.

  A disabled item has greyed text, cannot be dragged and has no checkbox. Computed-style parity on /List and
  /DoubleList in four themes, except the paging footer (next point).
- **Not in Dnet.Blazor: a fixed height** ([ADR-0030](decisions/ADR-0030-list-fixed-height.md)), off unless set. `Height` takes
  a CSS length or a number of pixels, as the PickList's: the box keeps that height whatever it shows, and the rows scroll in
  it. It adds `style="height: …"` and the class `dnet-list-fixed-height` to the box. Without it the list is Dnet.Blazor's: it
  fills a container that has a height, and is as tall as its rows in one that has none.
- **The paging footer's look is the PickList's, not Dnet.Blazor's, in every theme**
  ([ADR-0028](decisions/ADR-0028-list-paging-footer.md)): one line with the range on the left, the page field as a pill and the
  buttons in a pill, from `dnet-styles-netwasm.css`. Markup and classes are unchanged, and so is the rest of the list. The
  lists of a `DnetDoubleList` follow. The parity comparison leaves that footer out; its look is tested in the seven themes.
- Behaviour kept, compared step by step with the running sample: on /List, selection, select-all, paging, the
  sort cycle, search, clear and option changes; on /DoubleList, assign, return, click-to-move and drag and
  drop between connected lists:
  - single and multiple selection; select-all covers the enabled rows of the page, and after paging its box
    shows whether every row of the new page is selected;
  - the sort cycle is none → ascending → descending → none, with ordinal comparison. Dnet.Blazor's comparer
    is descending only for `Descending`, so "none" sorts ascending again;
  - search after the field's pause, back to page 1;
  - local or server-side search, sort and paging (`OnSearch`, `OnSort`, `OnPaginationChanged` with the same
    `SearchModel`, then `SetRowData`);
  - drag and drop between connected lists (`ContainerName`/`ConnectedTo`, `OnDragStart`, `OnDrop`);
  - click-to-transfer with a half-second fade (`OnTransfer`);
  - a new `Items` collection resets the list.
- `ListItemContent`, `ItemPrefixContent` and `ItemSufixContent` are `Slot<TItem>`. `Items` is a reactive
  `Prop<ICollection<TItem>?>`. C# converts a `List<T>` implicitly, but an interface-typed value needs
  `new(...)`.
- Rows are virtualized as in Dnet.Blazor (`DnetVirtualize` with its defaults, ADR-0016). Each row is a `DnetListItem<TItem>` with the
  same markup.
- The search ignores case with invariant rules; Dnet.Blazor uses the current culture (B-01).
- `DnetListDragAndDropService<TItem>` is the app's registered instance when there is one
  (`services.Add(new DnetListDragAndDropService<T>())`); otherwise lists share one per item type. Dnet.Blazor
  registers an open generic per scope, which NetWasm.UI's AOT container does not offer.
- `IPaginator` is taken from the services when registered, otherwise `new Paginator(localizer)`.
- `RowNode<TItem>` is the List namespace's own type, as in Dnet.Blazor; the select has its own.

## DnetPaginator, IPaginator, Paginator

- Same markup:
  - `nav.dnet-paginator` with the grid container;
  - page input (numeric `inputmode`);
  - "Page"/"of N";
  - the four icon buttons with their SVGs (`fill` grey when unavailable);
  - the range label.
- A typed page is applied 250 ms after the last key and clamped to the range. A new `CurrentPage`,
  `PageSize` or `TotalItems` from the parent resets the page, as `OnParametersSet` does.
- Its own sample page (BlGridPages) comes with the Grid (Phase 7). Here it is verified through `DnetList`
  and `PaginatorTests`.
- The search models (`SearchModel`, `PaginationModel`, `SortModel`, `AdvancedFilterModel`, enums) keep
  Dnet.Blazor's namespaces under `Dnet.NetWasm.Infrastructure.Models.SearchModels`.

## PickList: PickList\<TItem, TKey\>, PickListItemsProvider\<TItem\>, PickListStrings

- Same markup, classes and ARIA:
  - search field, with `role="searchbox"` and the field's clear button;
  - counter `output` with "Select page" and "Clear";
  - one full-width switch per item, with `dnet-pick-list-item-selected` on selected items;
  - the loading, empty and no-results statuses;
  - `aria-busy` while a provider loads;
  - the paginator in the footer.

  Computed-style parity was held on /PickList and its controlled-input probe in four themes until the look changed (below).
- Behaviour kept, compared step by step with the running sample (61 observed states):
  - local search, case-insensitive;
  - selection by key across pages and searches;
  - "Select page" scoped to the page and idempotent;
  - "Clear" keeps disabled items and removes keys outside the results;
  - provider paging and search;
  - counts requested only until invalidated (`RefreshAsync`);
  - cancellation of stale requests;
  - duplicate keys in a page (the last item wins);
  - a new `PageSize` clamps the page;
  - instance, registered or localized strings.
- **Controlled selection, as in Dnet.Blazor.** `SelectedKeys` is a `Prop<ISet<TKey>>` (a value, a signal or a
  function). `SelectedKeysChanged` is required; Blazor requires `@bind-SelectedKeys` the same way. A change the
  parent does not store returns the switch to the parent's value. `SearchText` + `SearchTextChanged` work the
  same way, and without `SearchTextChanged` the search is internal.

  Binding:

  ```csharp
  var selected = new Signal<ISet<int>>(new HashSet<int> { 1, 4 });
  new PickList<Team, int> { …, SelectedKeys = selected, SelectedKeysChanged = keys => selected.Value = keys }
  ```
- **Keys are an `ISet<TKey>`.** `IReadOnlySet<T>` needs .NET 5 and the library targets netstandard2.1. The
  component never changes the set it is given; it reports a new `HashSet<TKey>`.
- **Not in Dnet.Blazor: the selection filter** ([ADR-0026](decisions/ADR-0026-pick-list-selection-filter.md)), off unless set.
  - `ShowSelectionFilter` adds a third action that cycles the list through every item, the selected ones and the others.
    `SelectionFilter` (a signal), `DefaultSelectionFilter` and `SelectionFilterChanged` make the filter two-way, with or without
    the button, and a provider gets it in `PickListItemsProviderRequest.SelectionFilter`.
  - Its labels are `PickListStrings.SelectionFilterAllLabel`, `SelectionFilterSelectedLabel` and
    `SelectionFilterUnselectedLabel`. The control texts have no entry for them: the defaults are built from existing ones
    (`Filter`, `Filter: Selected`, `Filter: Selected = False`), and an app gives its own.
- **Not in Dnet.Blazor: a fixed height** ([ADR-0029](decisions/ADR-0029-pick-list-fixed-height.md)), off unless set. `Height`
  takes a CSS length or a number of pixels, as DnetAngular's `height`: the box keeps that height whatever it shows (a search,
  the selection filter, a shorter last page), and the items fill it and scroll. It adds `style="height: …"` and the class
  `dnet-pick-list-fixed-height` to the box. Without it the list follows its content, as Dnet.Blazor's.
- **The PickList's look is DnetAngular's, not Dnet.Blazor's, in every theme**
  ([ADR-0025](decisions/ADR-0025-modern-theme-pick-list.md), [ADR-0027](decisions/ADR-0027-pick-list-look-in-every-theme.md)).
  - `_content/Dnet.NetWasm/assets/dnet-styles-netwasm.css`, a stylesheet of the port's own linked right after
    `dnet-styles.css`, draws an outlined search, the actions as round icon buttons beside the counter and a one-line footer with
    the page controls in a pill. Its colours are each theme's tokens. The actions carry their text as `title`.
  - Markup, classes, ARIA and the `--dnet-picklist-*` tokens are unchanged; `dnet-styles.css` and the themes are still
    Dnet.Blazor's files. Without that stylesheet the PickList is Dnet.Blazor's.
  - Computed styles are therefore not Dnet.Blazor's: the parity comparison leaves the PickList out, and its look is tested in
    the seven themes.
- `ItemTemplate` is a `Slot<TItem>` and `Strings` a reactive `Prop<PickListStrings?>`. `ItemsProvider` is read
  when the list is built.
- A provider error surfaces at once when the provider answers synchronously, as from Dnet.Blazor's render;
  later it is rethrown to the app.

## DnetStepper, DnetStep

- Same markup, classes and behaviour:
  - horizontal headers with numbered icons and labels, and a line after every step except the last one
    added (Dnet.Blazor compares ids, not order);
  - the selected step's content;
  - vertical steps with their content under the selected header and the vertical line;
  - custom `StepHeaderTemplate`;
  - linear navigation (forward one completed step at a time, back always allowed);
  - `GoToStep`;
  - `OnSelectionChange` with (selected, previous).

  Computed-style parity on /Stepper in four themes. Compared step by step with the running sample: the same
  21 observed states. Only Razor's whitespace between elements differs, which is invisible in the flex
  headers.
- `Orientation` stays Dnet.Blazor's integer (`(int)StepperOrientation.Vertical`) and is reactive.
  `SelectedStepId` is read once, as in Dnet.Blazor. `LabelPosition` and `Editable` are declared but unused,
  as in 6.2.1.
- Dnet.Blazor renders the stepper and then the steps, which render nothing. A component has one root, so both
  live in a `display: contents` host (`data-dnet-host="stepper"`), and caller attributes go on the stepper's
  own element.
- The horizontal stepper's selected content sits in a `display: contents` element
  (`data-dnet-host="step-content"`), which Dnet.Blazor does not have. It creates no box.
- `DnetStep.Label` and `Completed` are reactive props. Dnet.Blazor re-renders the stepper when they change.

## Date pickers: DnetCalendar, DnetDatePicker, DnetDatePickerPanel, DnetDateRangePicker

- **net10.0 build only.** These use `DateOnly`, which netstandard2.1 lacks. The library multi-targets
  `netstandard2.1;net10.0`, and NetWasm apps (`net10.0-netwasm`) get the net10.0 build (ADR-0011). The week
  pickers use `DateTime` and are in both builds.
- Same markup, classes, ARIA, keyboard and behaviour as Dnet.Blazor:
  - the calendar's month, year and multi-year views, single and range selection with preview, comparison
    range, minimum, maximum and filter, custom cells, header and footer;
  - the picker's input, connected panel, touch layout under `ResponsiveBreakpoint`, actions, Reset, suffix
    toggle and the field's clear button;
  - the range picker's start and end inputs, panel with Apply and Cancel, and the incomplete-range error.

  Compared step by step with the running sample on /DatePicker in English and Spanish: typing, a date after
  the maximum, a pick, the format buttons, clear, a range with Apply, and the inline calendar give the same
  DOM and the same texts. Computed-style parity on the page and in the three panels, in four themes.
- The calendar shows what its parent gives it (`Value`/`Range` as values, signals or functions) and reports
  choices through `ValueChanged`/`RangeChanged`, as Dnet.Blazor's `@bind-Value`. `StartAt` and `StartView` are
  read once, as in Dnet.Blazor.
- The pickers bind like the other Dnet inputs (ADR-0009): a `Field<T>` or `Value`/`ValueChanged`.
  `DnetDatePicker.Format` is a reactive prop: a new format applies to the next date written or typed. The text
  already in the value is the caller's to rewrite, as in the sample.
- **Differences:**
  - Typed dates are read with the invariant culture, so formats must be numeric (`dd/MM/yyyy`,
    `yyyy-MM-dd`…). Names and written dates come from `Culture`, a `DnetCulture` (B-01).
  - The picker's accessible name is `AriaLabel`; a caller `aria-label` attribute cannot be read (B-03).
  - Right-to-left arrow keys are not reversed: no supported culture is right-to-left.
  - "Today" is the app's `DateTime.Today`. In a NetWasm app that is UTC unless the app ships time zone data and
    passes `TZ` (B-18). The showcase does this for ten zones.

## DnetDatePickerWeek, DnetDatePickerWeekPanel, DnetDatePickerWeekRaw

- Same markup, classes and behaviour:
  - Monday-first 42-day grids, with Dnet.Blazor's algorithm kept as written. It numbers the leading days of
    the previous month backwards, so `DayIndex == 0` is the last day before the 1st; the sample's filter
    disables that day in both apps.
  - The week of the day chosen, and the hover band over the days with the same week of the year.
  - Year (21 years) and month views, with minimum and maximum, and the panel's Reset.
  - The picker's select-like trigger and placeholder. Its value is the week written as
    `2026 / mayo 11 - mayo 17`; a week the picker wrote is shown again in the current language without
    changing the value.

  Compared step by step with the sample, in English and Spanish:
  - opening on the selected week's month;
  - a filtered day;
  - hover;
  - next month;
  - a pick;
  - reopening;
  - year and month views;
  - Reset in another month;
  - backdrop close;
  - the inline calendar.

  All give the same DOM and texts. Computed-style parity in four themes.
- The panels report the chosen week through `DatePickerWeekService`. The public helpers are kept:
  - `GetMonthDaysWithFullWeeks`, `GetWeekDays`, `SelectWeekDays`, `GetWeekInterval` and `UpdateValue`;
  - `_days` is `Days`, read-only.
- **Programmatic writes:** an empty value receives the current week while the picker is built, and
  `UpdateValue` writes a week, as in Dnet.Blazor. Both come from code, so they do not raise `ValueChanged`
  and do not mark the field touched. Dnet.Blazor raises `ValueChanged` for them, and twice for a pick; the
  port raises it once per pick.
- Like Dnet.Blazor, `DnetDatePickerWeek`:
  - shows no validation errors and writes no validation classes;
  - ignores the field's clear button;
  - takes no caller attributes;
  - keeps `Format`, `PrefixContent`, `HintContent`, `ErrorContent` and `ComponentTheme` without using them.
- `IDatePickerWeekService` is declared with the date picker's `CalendarDay`, as in Dnet.Blazor, so it is in
  the net10.0 build only. Nothing implements it.
- `UpdateValue` reads the date with the invariant culture (`2026-05-13`) (B-01).

## DnetTimePicker, DnetTimePickerPanel, DnetTimePickerDial

- **net10.0 build only:** the time picker uses `TimeOnly` (ADR-0011).
- Same markup, classes, ARIA, keyboard and behaviour:
  - the combobox input with `aria-activedescendant`;
  - generated times (`Interval`, `Min`, `Max`) or `TimeOptions`, filtered, sorted and without duplicates;
  - the connected list, with the highlighted option scrolled into view, or the touch dialog under
    `ResponsiveBreakpoint`;
  - Arrow keys, Home, End, Enter and Escape;
  - the suffix toggle and the field's clear button;
  - `Mode = Dial`: a modal clock face with hours on one or two rings, an AM/PM switch when `Format` uses `h`,
    five-minute marks with dots that open an arc for the minutes in between, `Min`/`Max` limits and keyboard
    steps; the hand turns the short way round.

  Compared step by step with the running sample on /TimePicker in English and Spanish:
  - both dials, including the arc and the keyboard;
  - the list opened on focus, with the same scroll position, and chosen with the keyboard;
  - a time outside business hours kept as text;
  - curated departures;
  - the 12-hour list;
  - the backdrop close;
  - clear.

  All give the same DOM and texts. Computed-style parity on the page and in the dial, 12-hour dial and list
  panels, in four themes.
- `Format` is a reactive prop: the text shown follows it.
- `Min`, `Max`, `Interval`, `TimeOptions` and `Mode` are read once, as the sample uses them. The dial's
  marks are reused by position when its view changes, as Blazor's diff reuses them.
- **Differences:**
  - Typed times are read with the invariant culture, after the culture's AM/PM designators (B-01).
  - The input's accessible name is `AriaLabel` (B-03). Dnet.Blazor copies `--dnet-timepicker-*` tokens from a
    caller `style` attribute to the panel; the port takes them in `PanelStyle`.
  - Like Dnet.Blazor, a connected list's pane style is its placement only: `PanelStyle` reaches the dialogs.
  - Razor leaves whitespace between the dial's display buttons, which the flex layout ignores; the port does
    not write it.
  - Spanish AM/PM designators use a narrow no-break space where Blazor WebAssembly uses a no-break space
    (B-17).

## DnetDynamicStepper, DnetDynamicStep

- Same markup, classes and behaviour:
  - a horizontal header grid that shows as many steps as fit (container width over 150 px, or 110 px in windows
    up to 768 px);
  - headers outside the window are `hidden`, with `grid-column: unset`;
  - choosing the last or first visible step, or Next and Previous at an edge, slides the window;
  - the selected step's content;
  - Previous and Next buttons disabled at the ends;
  - `Linear` and `Editable` rules;
  - `NextStep`/`PreviousStep`;
  - `OnSelectionChange` with (selected, previous).

  Compared step by step with the running sample at 1280 and 700 px: the same window, headers, styles,
  content, buttons, locking and button toggle through 14 observed states. Only Razor's whitespace between
  grid and flex items differs. Computed-style parity on /DynamicStepper in four themes.
- `ShowButtons` and `Editable` are reactive props (the sample's options change them). `SelectedStepId` is read
  once. `LabelPosition` is declared but unused, and caller attributes are not rendered, as in 6.2.1.
- The window is measured once, as in Dnet.Blazor, when a resize observer first reports the container's size.
  It is applied on the next task: inside the observer it would resize the container in the same frame, and WebKit
  reports a ResizeObserver loop.
- Like the stepper, the component and its steps live in a `display: contents` host, and so does the selected
  content.

## DnetTree\<TNode\>, DnetTreeNode\<TNode\>, TreeNodeModel\<TNode\>

- Same markup, classes and behaviour:
  - nested `treeitem`s with a chevron or a spacer;
  - the expanded children in `dnet-tree-node-outlet open`;
  - the active node, toggled by click, Enter or Space;
  - ArrowRight and ArrowLeft expand and collapse;
  - checkboxes that select a branch, report the clicked item and then every selected item;
  - `Expand(bool)`, `UpdateNodes` and a rebuild when `Nodes` gives another collection;
  - `NodeContent`;
  - `TreeNodeModel<TNode>` keeps its public methods.

  Compared step by step with the running sample: the same items, active node, checked boxes and statuses
  through 9 observed states. Computed-style parity on /Tree in four themes.
- **Difference:** `aria-selected` is `true`/`false` on every item, and `aria-expanded` is `true`/`false` on
  parents. Dnet.Blazor renders empty boolean attributes, or omits them (ADR-0007).
- The node models are plain objects, as in Dnet.Blazor. The tree re-renders after its own handlers and
  `Expand`; a caller that changes a model directly calls `Expand` or rebuilds.
- `ComponentType` and `Parameters` are kept and unused, as in 6.2.1.

## DnetThemeScope

- Same markup: a `div` with `data-dnet-theme` and `Class`. Dnet.Blazor cascades the theme name
  (`DnetThemeScope`); the port provides it as a context, and `Theme` is reactive.
- The components that open overlays read the scope when they open, as in Dnet.Blazor, so their panes, outside the
  scope, carry its `data-dnet-theme`: `DnetSelect`, `DnetAutocomplete`, `DnetDatePicker`, `DnetDateRangePicker`,
  `DnetDatePickerWeek`, `DnetTimePicker` (list, touch dialog and dial), and the grid's advanced filter.
- The sample's /theming page (the theme studio) is ported. Compared step by step with the running sample, these give
  the same studio state, CSS, buttons, statuses and markup:
  - the theme select;
  - a colour preset;
  - density;
  - shape;
  - copy;
  - the preview's Save and Cancel;
  - reset.

  Computed-style parity on the page and in its select panel, in four themes. The studio's browser functions
  (reading the document's settings, overriding three custom properties, the clipboard) are in the showcase's
  `showcase.mjs`.

## AdminLayout: DesktopLayout, DesktopHeader, DesktopNavigation, DesktopNavigationMenu, MenuTree

- Same markup, classes and ARIA as the Razor components: the grid's class string is built in the same order and keeps
  its double space (`dnet-grid-container  hidden-right-column desktop-layout`).
  - The menu's links keep `NavLink`'s output: `class=""`, `class="has-image"` or `class=" active"`, with
    `aria-current="page"` when active.
  - The flyout's links have no class until active. Their `style` is `top: ; left: ` until the pointer has been over
    the entry.
- Namespaces:
  - The components are in `Dnet.NetWasm.Components.AdminLayout`, where Dnet.Blazor puts one namespace per folder
    (`…AdminLayout.DesktopLayout`).
  - `NavigationMenu`, `MenuTree`, `MenuTreeLink` and `MenuTreeLinkHelper` are in `…AdminLayout.Menu`.
  - The message types keep their `Infrastructure.*` namespaces.
- Content and links:
  - `RenderFragment` parameters are `Slot`s.
  - `NavigationMenu.CustomContent` is a `Slot`.
  - `OnLinkNodeClick` is an `Action<bool>`.
- State and messages:
  - `DesktopLayout`'s parameters are `Prop<bool>`. As in Dnet.Blazor, messages through
    `IThemeMessageService<ThemeConfigData>` change the state afterwards. They come from the header's menu button,
    the navigation's close button, a menu link, the minifier and the app.
  - Dnet.Blazor applies the parameters again whenever the layout's parent renders. Here only a changed parameter
    does.
  - `DesktopLayout.Current` is the cascading layout. `GetIsMinified()` is reactive. `GetDeviceType()` uses the
    window width when the layout mounted, as Dnet.Blazor reads it after its first render.
  - `AddDnet()` registers `IThemeMessageService<ThemeConfigData>`. Dnet.Blazor registers the open generic; NetWasm.UI
    services are closed types.
- Minified state:
  - Kept in `localStorage["DnetBlazor"]` in Dnet.Blazor's JSON format, through the `<dnet-local-storage>` element of
    `dnet.mjs` (ADR-0012). Without `dnet.mjs` it follows `IsMinified` and is not kept.
  - `DesktopMinifyMenu` toggles the layout's stored state.
- Kept as in Dnet.Blazor (observed in the running sample):
  - A layout message resets every group's toggle to closed. On a desktop-wide window the group's children stay open,
    so a group open before minifying stays open with a closed chevron.
  - The header and navigation buttons send the default `ThemeConfigData`, so they also reset fixed and hidden parts
    to the defaults.
  - `DesktopMinifyMenu` checks the `ShowMinifier` parameter, not a message's `ShowMinifier`.
  - `AllowMinified` is unused.
- Flyout position:
  - A top-level entry's flyout uses the entry's viewport rectangle.
  - A child entry's flyout uses its offset from the parent's flyout, where Dnet.Blazor reads `offsetTop`/`offsetLeft`
    (ADR-0012).
  - Positions are written with invariant digits. Dnet.Blazor formats them with the current culture, which would write
    `199,5px` in Spanish for a fractional position.
- Not ported: `DnetAdminDashboardInterop` (static `IJSRuntime` calls). `ClientRectValues`, `ElementOffsets` and
  `LocalStorageData` are kept as plain models.
- Evidence:
  - The sample's MainLayout runs as the showcase shell. Its DOM was compared with the running sample through the same
    steps: load, open a group, minify, the flyout on hover, reload with the stored state, unminify, navigate, and a
    500px window with the header's menu button, the close button and a link. Every step is identical except the
    product name and version.
  - Computed styles of the shell match in five states × four themes.

## BlgGrid\<TItem\>: BlgHeader, BlgBody, BlgAdvancedFilterToggle, BlgAdvancedFilterPanel

- Client-side groups can display numeric totals. Set `GridColumn<TItem>.GroupSum` to a decimal selector
  such as `person => person.Salary`. A group includes all its descendants, including filtered leaves.
  A null contribution counts as zero. Group rows display the sum in the column, including when collapsed.
- `UpdateRowsByKeyAsync(replacements)` accepts new row values with existing unique, non-null
  `RowKeySelector` keys. It applies the batch to a list source in place and rejects unknown or duplicate
  replacement keys before writing. When membership is stable the grid adjusts sums along the changed
  rows' group paths. Changing a grouping key rebuilds the grouping.
- **Not in Dnet.Blazor: aggregates, the totals row, row detail, the loading state and page sizes**
  ([ADR-0020](decisions/ADR-0020-grid-totals-and-row-detail.md)).
  They are off unless set, and the markup is then Dnet.Blazor's.
  - `GridColumn.Aggregate` (`Sum`, `Average`, `Min`, `Max`, `Count`) or `AggregateFn` summarizes a column over the rows that pass
    the filters, read with `CellDataFn`. `AggregateLabel`, `AggregateFormatFn` and `SummaryCellTemplateFn` shape the cell.
  - The totals row (`blg-totals`) is fixed under the rows and shown when a visible column has an aggregate
    (`GridOptions.ShowTotalsRow`, `TotalsScope`, `TotalsLabel`, `TotalsRowHeight`). `BlgGrid.Totals` gives totals by data field
    for server-side data. It takes the header's classes, so selectors on `blg-header` and its zones find it too.
  - Group rows show the aggregates of their rows (`GridOptions.ShowGroupAggregates`); a column's `GroupSum` wins in its cell.
  - `GridOptions.DetailTemplate` gives each data row a detail panel (`blg-row-detail`), expanded with the button in the row's
    first cell or with `ExpandRowDetailAsync`, `CollapseRowDetailAsync`, `ToggleRowDetailAsync` and `CollapseAllRowDetailsAsync`;
    `OnRowDetailToggled` reports it. The panel takes whole rows: `DetailRowHeight` is rounded up to a multiple of `RowHeight`.
    The rows that hold its space are in the rendered rows only (`RowNode.IsDetail`), after pagination.
  - `BlgGrid.Loading` shows a loading status over the rows (`blg-grid-status blg-grid-loading`, with `GridOptions.LoadingTemplate`
    or the `Common.Loading` text), sets `aria-busy` on the centre grid and disables the paginator.
  - `GridOptions.PaginationPageSizeOptions` adds page-size buttons to the paginator (`DnetPaginator.PageSizeOptions`,
    `OnPageSizeChanged`), in the page input's zone. `SetPageSizeAsync` and `GoToPageAsync` do the same from code. A chosen size
    stays until the grid gets other options.
  - No new text keys: the detail button is labelled with `Spoiler.ShowMore` / `Spoiler.ShowLess`, and the texts of the totals
    row and of the page-size group are the app's.
- **Beyond Dnet.Blazor: column resizing and keyboard navigation**
  ([ADR-0021](decisions/ADR-0021-grid-column-resize-and-keyboard-navigation.md)). The markup is Dnet.Blazor's, plus attributes on
  the resize handle (`aria-valuemin`, `aria-valuemax`, `data-blg-column`, `touch-action: none`).
  - The handle follows the mouse, a pen or a finger until it is released, outside the grid too, and Left/Right on it move it
    10 pixels (50 with Shift). Dnet.Blazor follows the mouse over the centre header only.
  - As in Dnet.Blazor the centre columns that grow have a handle. `GridColumn.Resizable` gives one to any column and
    `GridOptions.EnableColResize` to all of them, the pinned ones included; neither is used in Dnet.Blazor.
  - A resized column keeps the width it is given instead of growing. Its bounds are `GridColumn.MinWidth` / `MaxWidth`, else
    `GridOptions.ColumnMinWidth` / `ColumnMaxWidth`; a column declared narrower than the grid's minimum can go back to its
    declared width, where Dnet.Blazor does not resize it.
  - `BlgGrid.OnColumnResized` is raised once per drag and per key. `BlgHeader.OnMouseDown` is still raised when a handle is
    pressed; `BlgGrid.MouseLeave()` remains and ends nothing.
  - The arrow keys, Home/End and PageUp/PageDown also cross the pinned zones, stop at the selection checkboxes and at the group
    rows' buttons (Left collapses, Right expands), and scroll to rows and centre columns that are not mounted; Ctrl+Home and
    Ctrl+End go to the first and the last row. In Dnet.Blazor they move among the centre zone's mounted cells.
- **Options Dnet.Blazor declares and does not use, localized booleans and partly selected groups**
  ([ADR-0022](decisions/ADR-0022-grid-unused-options-booleans-and-partial-groups.md)). The defaults are Dnet.Blazor's behaviour.
  - `GridOptions.ColumnWidth` is the width of a column declared without one.
  - `GridOptions.NullValueSortedToEnd` puts the rows without a value last in ascending order too. Its default is `false` here:
    Dnet.Blazor declares `true` and sorts those rows first when ascending.
  - `GridOptions.FilterDebounceMilliseconds` is the pause of the header's filter fields (250; the input's 300 applied before).
  - `GridOptions.LocalizeBooleans` (not in Dnet.Blazor) shows `Grid.True` / `Grid.False` in the cells, and a boolean column's
    filter field takes those words.
  - A group's checkbox is indeterminate, with an inline style, while only some of its rows are selected. Its `checked` state
    and the cascade of a click are unchanged.
- **Not in Dnet.Blazor: a two-way maximized state and the grouped columns in the search model**
  ([ADR-0023](decisions/ADR-0023-grid-two-way-maximized-and-groups-in-the-search-model.md)).
  - `BlgGrid.Maximized` (a signal), `DefaultMaximized` and `MaximizedChanged`: the button and Escape write the signal and raise
    the action once; the app's writes, `SetMaximized` and `RestoreFromMaximized` raise nothing. It shows with `EnableMaximize`.
  - `SearchModel.GroupByColumns` lists the grouped columns' data fields in order, kept current by the grid, and
    `BlgGrid.GetSearchModel()` returns the current model.
- **Not in Dnet.Blazor: typed values for a column**
  ([ADR-0031](decisions/ADR-0031-grid-typed-column-values.md)). Off unless set.
  - `GridColumn.IntegerDataFn`, `DecimalDataFn`, `DateDataFn` and `BooleanDataFn` return the row's value as a `long?`, a
    `double?`, a `DateTime?` or a `bool?`. A column with one sorts, groups and aggregates by it, with no `object` per row;
    `CellDataFn` stays what the cells show and the filters read.
  - Such a column sorts by the value itself. Without one the order is Dnet.Blazor's, which reads the value's text: negative
    numbers in a culture with another minus sign, and dates in a culture whose dates the invariant parse does not read, sort
    first; dates within the same second are not ordered.
  - The groups are those of the same values read through `CellDataFn`.
- **The modern theme's grid is DnetAngular's, not Dnet.Blazor's**
  ([ADR-0024](decisions/ADR-0024-modern-theme-grid.md)). `modern.css` is still Dnet.Blazor's file; the package adds
  `styles/netwasm/modern-grid.css`, scoped to `[data-dnet-theme="modern"] .blg-arcadia-theme`: header, filter row, rows, totals
  and detail panels are separate rounded cards, and the grid's paginator has pill controls. Other themes are unchanged. A group
  row with summaries now marks its first and last cells as a data row does (`blg-cell-row-start`, `blg-cell-row-end`).
- **Three Dnet.Blazor defects are not ported.**
  - The pinned zones of the rows do not grow. The stylesheet gives them `flex: 1 0 auto`; when the centre's rows are narrower
    than the room they have (a wide grid with few rows or short texts), the pinned zones took part of that room and the rows
    were out of line with the header. A rule of the behaviour element's style sheet sets `flex-grow: 0` on them in the desktop
    layout.
  - The header's select-all checkbox leaves the grid's rows as they are. Dnet.Blazor replaces them with the selected (or the
    unselected) nodes of the tree, its root included: the pages after it are cut a row off, lose the rows `DisableRow` keeps
    unselected and show the rows the filters hide, until the next sort, filter or grouping.
  - Where the browser does not give the header, the totals and the horizontal scrollbar's row the room of the rows' vertical
    scrollbar (WebKit ignores `scrollbar-gutter` on a box that does not scroll), the behaviour element does, with a
    `--_blg-gutter` custom property on the grid and a padding rule of its own style sheet. Without it, columns that grow are
    drawn a few pixels out of line with their header and the horizontal scrollbar ends before the last column's edge.


- **Markup.** Same classes, ids (`Row{id}Cell{n}`), data attributes (`data-blg-row-*`), ARIA, inline styles and CSS grid templates as
  the Razor markup.
  - Compared with the running sample on its seven deterministic grid pages: the DOM is identical except two things. Boolean ARIA
    carries `true`/`false` (ADR-0007). The paginator's "of N" is one text node where Razor splits it.
  - As in Dnet.Blazor there is no row element: each zone's header grid and cell grid holds its cells directly, in Dnet.Blazor's order
    (ADR-0018). The zone's grid is the root of `BlgHeader` or `BlgBody`.
- **Namespaces.**
  - The components are in `Dnet.NetWasm.Components.Grid`. Dnet.Blazor puts one namespace per folder
    (`…Grid.BlgGrid`, `…Grid.BlgHeader`).
  - The model keeps its `Infrastructure.*` namespaces.
- **Targets.** The components are net10.0 only, because their date filters use `DnetDatePicker` (ADR-0011). The model and
  algorithms build for both targets.
- **API changes.**
  - `GridData`, `GridColumns`, `GroupGridColumn`, `GridOptions`, `PaginatorHeight` and the obsolete `OverscanCount` are `Prop<T>`.
  - Events are actions.
  - `GridColumn.CellTemplateFn` returns `Content` instead of a `RenderFragment`.
  - `GridColumn.CellTemplate` is a factory, `Func<CellParams<TItem>, Component>`, where Dnet.Blazor creates a component `Type` and sets
    its `CellParams`.
  - The options' templates are `Slot`s.
  - `RowNode.FocusAsync` focuses the row's last rendered data cell, the one Dnet.Blazor's `@ref` keeps, through the behaviour element.
  - `BlgRow<TItem>` does not exist: `BlgBody<TItem>` renders the zone's grid and its cells (ADR-0018).
  - `GridDiagnostics` adds `MountedCellCount` and `CellUpdateCount`.
- **Rendering.** Each mounted cell has its own signal. A change writes only the cells whose attributes or texts differ, and cells
  that are not mounted cost nothing. `SetRowDataAsync` keeps the rows whose `RowKeySelector` key remains, and their mounted cells.
  Horizontal scrolling and column resizing do not refresh cells (ADR-0018).
- **Services.** The sorting, filtering, grouping, advanced filtering and paginator services are the defaults unless the app
  registers closed implementations. Dnet.Blazor registers open generics.
- **Browser behaviour.** It comes from `dnet.mjs`'s `<dnet-blgrid-behaviors>` element instead of `blg-interop.js`:
  - row hover;
  - keyboard navigation, and the columns' resize handles (ADR-0021);
  - Escape on a maximized grid;
  - touch and wheel horizontal scrolling;
  - header width;
  - the default action of clicks in data cells, cancelled as Dnet.Blazor's `@onclick:preventDefault` does;
  - the virtualization observers. Above a logical height of 4,000,000 px the grid uses a bounded scroll surface.
    Relative scrolling within a page keeps the native pixel distance. Thumb seeks span the whole dataset and ARIA
    indices stay logical. See [ADR-0017](decisions/ADR-0017-grid-scroll-surface.md).

  Without `dnet.mjs` the grid shows its first window of rows and the paginator works.
- **Kept as in Dnet.Blazor** (observed in the running sample):
  - A column without `CellDataType` changes only its sort icon when sorted.
  - The rows' own hover handlers are not raised; the script's hover class is.
  - Clicking a grouped column's sort keeps the groups.
- **Algorithms.** Filtering, sorting and grouping give Dnet.Blazor's results, including the unstable order of equal sort values,
  with less work per row ([GridAlgorithmEquivalenceTests](../../tests/Dnet.NetWasm.UnitTests/GridAlgorithmEquivalenceTests.cs) compare
  them with Dnet.Blazor's algorithm in four cultures). These differences can be observed:
  - Grouping reads each row's value. Dnet.Blazor caches values by the row data's hash code, so a row whose hash code collides with
    another's joins that row's group (about a hundred rows among a million objects).
  - An advanced filter with two conditions calls the column's value function once per row, where Dnet.Blazor calls it once per
    condition.
  - An advanced number filter compares decimal numbers. Dnet.Blazor parses the cell's text and the filter's value as `int`, so a
    decimal cell (`115000.5`), a value beyond `int` or a decimal filter value never matches. Here a numeric cell's number is the
    decimal of its invariant text, which for a `double` or `float` is its shortest round-trip text. Any other cell's text is read as
    an invariant integer or decimal. NaN, infinities and values beyond decimal's range match no condition, like text that does not
    parse. The filter panel still enters integers, as in Dnet.Blazor.
  - The default simple filter narrows while typing. A stricter filter on the same rows tests only the rows that passed the last
    one, and with one text filter it searches their kept texts. A row whose data object changed in place since the last filter,
    without `SetRowDataAsync` or `RefreshDataAsync`, is not tested again until the filter is relaxed or the rows are rebuilt.
    Dnet.Blazor tests every row each time.
- **Row classes.** Alternate colours and `RowClassFn` follow the current options, data and position. Dnet.Blazor computes them
  when a row's component is created, so a row it keeps across a sort keeps its earlier classes.
- **Formatting.** Number cells use invariant formatting, which Dnet.Blazor gets from an English browser's culture. Date cells use
  the column's format in the selected language, through `DnetCulture`. A date filter is parsed invariantly (B-01).
- **Sample pages.**
  - Ported: `/BlGrid`, `/FilteringExample`, `/RowSelectionExample`, `/MultipleRowSelectionExample`, `/AdvancedFilteringExample`,
    `/GroupingExample`, `/CellTemplatesExample` and `/SortingExample`. The sample's home page sends the browser to `/BlGrid`, as in the
    sample.
  - Not ported: `/ServerSideOperationsExample`. It posts to `api/person/searchpersons`, which the client sample does not host, and
    it is not in the sample's menu.
- **Evidence.**
  - DOM comparison of every deterministic page.
  - Step-by-step comparison of these behaviours: selection, select-all, the advanced filter and its reset, sorting, simple filters,
    grouping, collapse-all, click selection, virtual scrolling and paging, maximize with Escape, horizontal scrolling and hover.
  - Computed-style parity of the seven pages, and of the advanced filter panel, in four themes.

## DnetImageEditor, ImageEditorContent, ImageEditorTooltipText

- Same dialog, markup, classes, ARIA, styles and behaviour as Dnet.Blazor's: the editor's dialog DOM is identical to the running
  sample's except two differences inherited from the ported Chip and InputNumber (Blazor's empty `style=""` on each ratio chip
  and empty `id=""` on each field). Every operation was compared step by step with the sample in both languages: canvas
  sizes and pixel checksums, crop geometry, fields, badge, preview, zoom, ratios, rotate, flip, crop, reset, tooltips and the
  applied result. The sample logo opens this original toolbar. Uploaded photos and re-edits additionally expose three optional presets.
- The browser side is a separate package, `Dnet.NetWasm.ImageEditor`, registered with `services.AddDnetImageEditor()`
  (ADR-0014, ADR-0019). Without it the dialog shows its initialization error. Both this registration and the parameterless
  `ImageEditorBrowser` use Dnet.Image for Lanczos3 and encoding reduced exports. The optional `Presets` toolbar and reduced exports load a separate C# processor on demand. Reference Dnet.Image explicitly when calling its APIs directly.
  Serve `_content/Dnet.NetWasm.ImageEditor/worker/` and allow `dnet-image-worker` under Trusted Types.
  If a worker cannot run, the editor uses the same C# engine on the page.
- **Upgrade** to a clean publish directory. The editor no longer supplies the original Photon files. Apps explicitly using
  `services.AddDnetImageEditor(ImageEditorEngine.Photon)` must serve Photon 0.3.3's `photon_rs.js`, `photon_rs_bg.wasm`
  and licence under `_content/Dnet.NetWasm.ImageEditor/photon/` relative to the app base. Only that option preloads a
  separate module when a picture opens. A missing module prevents reduced exports in that mode.
- `IImageEditorBrowser` is new: the typed counterpart of `window.dnetimageeditor`. `DnetImageEditorInterop` keeps its
  operations and names over it:
  - `InitializeSource` takes the `MemoryStream`; its buffer crosses as a memory view, not a `DotNetStreamReference`.
  - `GetResultStream` returns the result as a `MemoryStream`.
  - `GetBoundingClientRect` uses `Element.GetRect()`.
  - `Dispose` is synchronous.
  - The gesture callbacks (`OnDrag`, `OnDragEnd`, …) are plain methods fed by a subscription instead of `[JSInvokable]`.
- `ImageFile` is an `ImageEditorFile` (name, content type, size) instead of Blazor's `IBrowserFile`, which NetWasm does not have.
  It is used, as in Dnet.Blazor, for the name under the title and the `AllowedFormats` check.
- Events are `Action`s. The sizing, format and control parameters are `Prop<T>`s, read when `ShowDialog` runs.
- `ShowDialog` still returns a `Task`. It completes before returning, and a refused image (larger than `MaxFileSizes`, or
  a format outside `AllowedFormats`) faults it with the same messages.
- `ImageEditorContent.OverlayReferenceId` is a public property. It is Dnet.Blazor's cascading parameter: when left at zero,
  it takes the reference of the overlay the editor is built in (`DnetOverlay.CurrentReference`).
- `AddDnet()` does not register `IStyleService` or `IImageEditorService`, so an app that does not use the editor does not
  compile them. The editor uses the defaults, or registered implementations if present. Dnet.Blazor registers both.
- Ratio chips: Dnet.Blazor re-renders the dialog after every chip click, and each chip takes its `Selected` parameter
  again. So the chips always show the ratio in use: clicking the selected Free chip leaves it selected. The port sets the
  chips after each ratio change to keep that (see DnetChip, where an unchanged `Selected` is not re-applied).
- Kept as in Dnet.Blazor:
  - The crop box badge shows `W × H` without `px`: the browser module rewrites its text.
  - A width or height typed beyond the picture leaves the box's `--_crop-width`/`--_crop-height` larger than the picture,
    while the selection in source pixels is clamped.
  - `ImageEditorControlType.Resize` has no control.
- Not ported: `ExampleJsInterop`, a project-template leftover that Dnet.Blazor never uses.
- Console messages start with `Dnet.NetWasm:` instead of `Dnet.Blazor:`.

## DnetVirtualize\<TItem\>

ASP.NET Core's `Virtualize<TItem>`, which Dnet.Blazor's panels use, ported with its algorithms and public API (ADR-0016). Dnet.Blazor's
own `[Obsolete]` copy of the component is not ported.

- Same parameters and defaults:
  - `Items` or `ItemsProvider`, `ItemSize` (50), `OverscanCount` (15), `MaxItemCount` (100), `SpacerElement`;
  - `AnchorMode`, `ItemComparer`, `InitialItemIndex`;
  - `RefreshDataAsync` and `ScrollToItemAsync`.
- Same types, in `Dnet.NetWasm.Components.Virtualize`: `ItemsProviderDelegate<TItem>`, `ItemsProviderRequest`,
  `ItemsProviderResult<TItem>`, `PlaceholderContext` and `VirtualizeAnchorMode`.
- Templates are functions:
  - `ItemContent`/`ChildContent` are `Func<TItem, Node>`. Each returns one node: an element, or a component's `Render()`.
  - `Placeholder` is `Func<PlaceholderContext, Node>`, and `EmptyContent` is `Func<Node>`.
- Markup: two spacers around the rows, inside `<dnet-virtualize style="display: contents">`. The script gives the spacers the same
  inline styles as Blazor's script. The rows therefore stay children of the scroll container. The layout attributes
  are `data-dnet-virtualize-*` instead of `data-blazor-virtualize-*`.
- `Items` is a `Prop`: a new collection refreshes the list. After changing a collection in place, call `RefreshDataAsync`, as in
  Blazor.
- The page must load `dnet.mjs`. Without it no row is shown, as Blazor's component shows none without its script.
  `ScrollToItemAsync` throws `InvalidOperationException` until the element has started, as Blazor's throws until it is
  initialized for interactive rendering.

## CustomFilter\<T\>, CustomSort\<T\>

- Same builders with functions instead of expression trees: `CustomFilter<Person>.FilterBy(p => p.Name)
  .ThenFilterBy(p => p.Company)`, `CustomSort<Person>.ByAscending<string>(p => p.Name).ThenDescending<string>(p => p.LastName)`.
  `Apply` takes and returns lists instead of `IQueryable`.
- Text is ordered case-insensitively, lowercase first on ties (`DnetTextComparer`): NetWasm has no culture
  data (B-01), while Dnet.Blazor sorts with the current culture. Unaccented text orders the same.

## Localization

- Same catalog keys and texts (generated from the vendored `.resx`), same fallback (English → Spanish →
  key), same supported languages. 15 cultures carry their own formats; other `es-*`/`en-*` names use
  their language's formats and report `IsApproximation` (ADR-0003).
- `Culture` is `DnetCulture`. Code that passed `IDnetLocalizer.Culture` to `string.Format` uses
  `DnetLocalizer.Format` or `DnetCulture.FormatNumber`/`FormatDate` instead.

## Showcase differences (demo application, not the library)

- The Blazor theme studio watches `data-dnet-theme` with a MutationObserver to follow the header. The showcase's
  header and studio share one theme signal (`ShowcaseTheme`) instead, with the same effect.

- The showcase ships time zone data for ten zones and passes the browser's zone at start (B-18): Madrid, London,
  New York, Los Angeles, Mexico City, Bogotá, Lima, Santiago, Buenos Aires and Kiritimati. In other zones its dates
  are UTC, while the Blazor sample, which ships the browser ICU and time zone data, is local everywhere.

- The shell is the sample's MainLayout on the ported AdminLayout, with the same menu and header panels.
  - The header names this library and its version.
  - The menu keeps the sample's entry for /FloatingDoubleList, a family out of scope; it opens the not-found page.
  - The Blazor sample's spinner and overlay container are in the same places.
- Dynamic status messages that the Blazor sample translates through regular-expression patterns
  (`SampleLocalizer.Message`) are shown in their source language in Spanish mode; static copy uses the
  same catalog and keys.
- The overlay demos use the ported `DnetFormField`, `DnetInputText` and `DnetSelect`; no stand-ins remain.
- /FormValidation: the issue links move the focus without updating the URL's `#fragment` (Blazor's router
  intercepts the link and updates it).
- /ImageEditor reads the chosen file and fetches the sample's logo with two small functions of `showcase.mjs` (the Blazor
  sample uses `InputFile` and `HttpClient`). The logo is served at `/img/blazor-logo.png`, copied unchanged by
  `tools/sync-upstream-css.mjs`.
