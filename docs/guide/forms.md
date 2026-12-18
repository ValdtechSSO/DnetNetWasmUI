# Forms

Dnet's inputs bind to NetWasm.UI form fields (`Field<T>` from `NetWasm.UI.Forms`). Dnet.Blazor's DataAnnotations attributes
become explicit validators with the same messages (`DnetValidators.Required`, `EmailAddress`, `StringLength`, `Range`,
`NullableRange` and `RegularExpression`), because reading attributes needs reflection (ADR-0009). The inputs carry Dnet.Blazor's
`modified`/`valid`/`invalid` classes and `aria-invalid` once a field is touched or the form submitted. As in Dnet.Blazor,
`DnetFormField` shows its error area only after the user changes the value; render `field.ShownError` next to it to also show
what a submit finds.

<!-- snippet: form -->
```csharp
// Fields are NetWasm.UI form fields; the rules are explicit validators with Dnet.Blazor's DataAnnotations messages.
var form = new Form();
var name = form.Field("", DnetValidators.Required<string>("Name"));
var email = form.Field("", DnetValidators.Required<string>("Email"), DnetValidators.EmailAddress("Email"));
var team = form.Field(0);
var saved = new Signal<string>("");

// As in Dnet.Blazor, the form field's own error area appears once the user changes the value; the message below it also
// shows the errors a submit finds (ShownError: touched or submitted).
Node TextInput(string label, Field<string> field, string id) => Div(
    new DnetFormField
    {
        Label = label, IsRequired = true, UseClearButton = true,
        ChildContent = new Slot(() => new DnetInputText { Field = field, Attributes = [Id(id)] }.Render()),
    },
    Span(Class("example-error"), Attr("aria-live", "polite"), Text(() => field.ShownError ?? "")));

return Html.Form(Attr("novalidate", "true"),
    OnSubmit(_ => form.Submit(() => saved.Value = $"Saved {name.Value} <{email.Value}> in team {team.Value}")),
    TextInput("Name", name, "example-name"),
    TextInput("Email", email, "example-email"),
    new DnetFormField
    {
        Label = "Team",
        ChildContent = new Slot(() => new DnetSelect<Team, int>
        {
            Field = team, Items = Teams, ValueConverter = t => t.Id, DisplayValueConverter = t => t.Name,
        }.Render()),
    },
    new DnetButton { ButtonType = "submit", Attributes = [Id("example-save")], ChildContent = new Slot(() => Text("Save")) },
    P(Id("example-saved"), Attr("role", "status"), Text(() => saved.Value)));
```
<!-- /snippet -->

## The inputs

| Component | Value |
|---|---|
| `DnetInputText`, `DnetInputTextArea` | `Field<string>` or `Signal<string>` |
| `DnetInputNumber<TValue>` | `int`, `long`, `short`, `float`, `double`, `decimal` and the unsigned types, and their nullables |
| `DnetInputDate<TValue>` | `DateTime` or `DateTimeOffset`, and their nullables |
| `DnetSelect<TItem, TValue>`, `DnetAutocomplete<TItem, TValue>` | the item's value (`ValueConverter`), shown with `DisplayValueConverter` |
| `DnetDatePicker`, `DnetDateRangePicker`, `DnetDatePickerWeek`, `DnetTimePicker` | formatted text in a field (`net10.0` only) |
| `DnetInputCheckbox`, `DnetSlideToggle` / `DnetInputRadioGroup<TValue>` / `DnetSlider` | `Signal<bool>` / `Signal<TValue>` / `Signal<double>` |

Wrap an input in `DnetFormField` for the label, clear button, hint and error. Each input also takes a controlled
`Signal<T>? Value` with `ValueChanged`, or an uncontrolled `DefaultValue`. Generic inputs are created in C# (B-14).

## Lists

`DnetList`, `PickList` and `DnetDoubleList` select from collections with search, sorting, paging and drag and drop. A `PickList`
with `ShowSelectionFilter` also has a button that shows only the selected items, or only the others
(`SelectionFilter` binds it to a signal, and a provider reads it from its request; give the button's three labels in `Strings`).
Give a `PickList` a `Height` (`"460px"`, `"100%"`) to keep its box the same size when a search, the filter or a last page shows
fewer items: without it the list is as tall as its content. A `DnetList` has the same `Height`; without it the list fills a
container that has a height, and is as tall as its rows in one that has none. The Select,
Autocomplete and List panels render only the rows in view, as in Dnet.Blazor, so they need `dnet.mjs` on the page.

### Long lists: DnetVirtualize

`DnetVirtualize<TItem>` is the component those panels use, a port of ASP.NET Core's `Virtualize<TItem>` with the same parameters
(ADR-0016). Put it inside the element that scrolls. Each row is one node: an element, or a component's `Render()`. For data loaded
on demand, give `ItemsProvider` instead of `Items`; it receives the window's `StartIndex`, `Count` and a cancellation token.

<!-- snippet: virtualize -->
```csharp
protected override Node Build()
{
    var orders = Enumerable.Range(1, 10_000).Select(i => $"Order {i:D5}").ToList();

    // Only the rows in view, plus OverscanCount (15) on each side, are in the DOM; two spacers keep the scroll range.
    var list = new DnetVirtualize<string>
    {
        Items = orders,
        ItemSize = 40f,                                 // the first estimate; rendered rows are measured
        ItemContent = order => Div(Class("example-order"), order),   // one node per row
    };

    return Div(
        new DnetButton
        {
            Variant = DnetButtonVariant.Outlined,
            Attributes = [Id("example-jump")],
            OnClick = () => _ = list.ScrollToItemAsync(5_000),
            ChildContent = new Slot(() => Text("Go to order 05001")),
        },
        // The scroll container: the element that holds the list, with a height and overflow.
        Div(Id("example-orders"), Style("height: 320px; overflow-y: auto"), list.Render()));
}
```
<!-- /snippet -->

- A new `Items` collection refreshes the list. After changing a collection in place, call `RefreshDataAsync()`.
- `InitialItemIndex` opens the list at an item. `ScrollToItemAsync` scrolls there later, once the list is in the page.
- Inside a `<tbody>`, set `SpacerElement = "tr"` and return `<tr>` rows.
