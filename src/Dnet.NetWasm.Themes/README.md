# Dnet.NetWasm.Themes

The Dnet themes for [Dnet.NetWasm](https://github.com/ValdtechSSO/DnetNetWasmUI): dark, compact, high contrast, modern,
Liquid Glass and Liquid Glass dark. They are the same stylesheets as Dnet.Blazor's, each scoped to `[data-dnet-theme="…"]`.

Reference the package next to `Dnet.NetWasm`. `NwUi.Browser` links every theme after `dnet-styles.css` from `index.html` at
build time. Switch with the attribute, on the document or on any element (`DnetThemeScope`):

```js
document.documentElement.dataset.dnetTheme = "dark";   // or liquid-glass, liquid-glass-dark, modern, compact, high-contrast
```

Two stylesheets are not Dnet.Blazor's: `styles/netwasm/modern-grid.css` and `styles/netwasm/modern-pick-list.css` give the grid
and the PickList of the modern theme DnetAngular's look (rows as separate cards; icon actions and a one-line footer). They are
linked with the themes and apply inside `[data-dnet-theme="modern"]` only.

An app that does not reference this package downloads no theme. Guide: `docs/guide/styling-and-themes.md` in the repository.
