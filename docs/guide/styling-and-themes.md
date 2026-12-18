# Styling and themes

The stylesheet is Dnet.Blazor's bundle, unchanged (`_content/Dnet.NetWasm/assets/dnet-styles.css`, about 43 KiB Brotli), and so
are the themes. Components render the same classes and attributes as Dnet.Blazor, so selectors and design tokens carry over.
A second, small stylesheet, `_content/Dnet.NetWasm/assets/dnet-styles-netwasm.css`, holds the few rules this library adds on top
(see "The PickList" below; today, the PickList's look and the List's paging footer).

## Design tokens

Every component reads its appearance from custom properties: system tokens (`--dnet-sys-*`) that themes set, and component tokens
(`--dnet-btn-*`, `--dnet-chip-*`, …) for one component. The list, with defaults: [docs/styling/tokens.md](../styling/tokens.md).
Override a token for one instance with the `style` attribute, or for every instance in your stylesheet. Components never write
appearance inline, so your CSS wins without `!important`.

<!-- snippet: theme-tokens -->
```csharp
// One instance with its own shape and spacing, through the component's public tokens.
new DnetButton
{
    Attributes = [Id("example-square"), Style("--dnet-btn-radius: 4px; --dnet-btn-padding: 0 32px")],
    ChildContent = new Slot(() => Text("Square")),
});
```
<!-- /snippet -->

## Themes

Reference `Dnet.NetWasm.Themes`. Each theme is scoped to `[data-dnet-theme="…"]`, so all of them can be linked at once. Switch the
whole page by setting the attribute on the document element, from a small module imported with `[JSImport]`:

<!-- snippet: theme-switch -->
```csharp
// examples.mjs: export function setTheme(name) { document.documentElement.dataset.dnetTheme = name; }
[JSImport("setTheme", "examples.browser")]
private static partial void SetTheme(string name);
```
<!-- /snippet -->

<!-- snippet: examples-js -->
```js
export function setTheme(name) {
  document.documentElement.dataset.dnetTheme = name;
}

export async function fetchBytes(url) {
  const response = await fetch(new URL(url, document.baseURI));
  if (!response.ok) throw new Error(`HTTP ${response.status}`);
  return new Uint8Array(await response.arrayBuffer());
}
```
<!-- /snippet -->

Themes: `dark`, `compact`, `high-contrast`, `modern`, `liquid-glass`, `liquid-glass-dark`; an empty value is the light default.

## A themed region

`DnetThemeScope` applies a theme to part of the page. The overlays that its pickers, selects and autocompletes open are placed
outside it, and they keep its theme.

<!-- snippet: theme-scope -->
```csharp
// A themed region: its content, and the overlays its pickers and selects open, use Liquid Glass whatever the page theme.
new DnetThemeScope
{
    Theme = "liquid-glass",
    ChildContent = new Slot(() => new DnetButton { Attributes = [Id("example-scoped")], ChildContent = new Slot(() => Text("Glass")) }.Render()),
},
```
<!-- /snippet -->

## Order of stylesheets

`NwUi.Browser` inserts the links before the page's first stylesheet: `dnet-styles.css`, `dnet-styles-netwasm.css`, then the
themes, then your own CSS. To write the links yourself (for example after a CSS framework, as the showcase does after
Bootstrap), set `<NetWasmUIInjectAssets>false</NetWasmUIInjectAssets>` and link `_content/Dnet.NetWasm/assets/dnet-styles.css`,
`_content/Dnet.NetWasm/assets/dnet-styles-netwasm.css` and `_content/Dnet.NetWasm.Themes/styles/theme/<theme>.css`, in that
order.

## The modern theme's grid

In the `modern` theme the grid (`BlgGrid`) is drawn as separate cards: the header, the filter row, each row, the totals and a
row's detail panel are rounded, with soft borders and shadows, and the paginator's controls are pills. It is DnetAngular's look,
in the modern theme's own colours, light and dark. The rules are in one more stylesheet of the themes package,
`_content/Dnet.NetWasm.Themes/styles/netwasm/modern-grid.css`, which `NwUi.Browser` links with the themes; with hand-written
links, add it after `dnet-styles.css` (without it the modern theme's grid is the default table). A row card is the row height
less an 8 px gap, so `RowHeight = 56` gives 48 px cards. No other theme and no other component changes (ADR-0024).

## The PickList

The PickList has DnetAngular's look in every theme, in each theme's own colours: an outlined search field, the counter and round
icon actions on one line (select the page, clear, and the selection filter when it is shown), and a one-line footer with the
range on the left and the page controls in a pill. The rules are in `_content/Dnet.NetWasm/assets/dnet-styles-netwasm.css`, in
the base package, so the default theme has them too. With hand-written links, add it after `dnet-styles.css`; without it the
PickList is Dnet.Blazor's, with text buttons and a two-line footer (ADR-0025, ADR-0027).

The paging footer of a `DnetList` (and of the two lists of a `DnetDoubleList`) is the PickList's, from the same stylesheet: the
range on the left and the page controls in a pill, on one line (ADR-0028). The rest of the list is Dnet.Blazor's.
