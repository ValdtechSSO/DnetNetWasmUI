# ADR-0002: Reuse the Dnet stylesheets byte for byte

- **Status:** accepted (2026-12-06)

## Context

Dnet.Blazor's styling is plain CSS over three token layers (`--dnet-ref-*` → `--dnet-sys-*` →
`--dnet-<component>-*` → `--_*`), bundled by webpack + autoprefixer into `dnet-blazor-styles.css`, with
themes as separate scoped files. It has no Razor CSS isolation in the library (no `*.razor.css`): every
rule targets plain classes and attributes, so it does not depend on the renderer.

## Decision

- `tools/sync-upstream-css.mjs --from <DnetBlazor checkout>` copies, unchanged, every component
  stylesheet, the token layers and the theme files into the same relative layout
  (`src/Dnet.NetWasm/Components/<X>/dnet-x.css`, `.../Assets/styles/**`,
  `src/Dnet.NetWasm.Themes/styles/theme/*.css`), and records the source commit and SHA-256 of every file
  in `styles.upstream.json`. `npm run check:upstream-css` fails if a vendored file is edited.
- The bundle is built with the same webpack/css-loader/postcss/autoprefixer versions and lock file:
  `npm run build:css` → `src/Dnet.NetWasm/assets/dnet-styles.css`, **byte-identical** to
  `dnet-blazor-styles.css` at the pinned commit (verified with `cmp`, see progress.md).
- The token linter and contrast gate are vendored too, with only their repository paths rewritten:
  `npm run lint:css` (R1–R10, 0 violations) and `npm run check:contrast` (pass).
- The bundle is an `NwUiAsset`, so NwUi.Browser serves it at `_content/Dnet.NetWasm/assets/dnet-styles.css`
  and links it from `index.html`. Themes are a separate package so that an app that does not use them
  does not download them; every theme is scoped to `[data-dnet-theme="…"]`, so linking all of them is
  harmless and switching is the attribute, as in Dnet.Blazor.
- The demo's own styles (Bootstrap 4.3.1 page base, `site.css`, `DemoPage`/`DemoCard` and page
  stylesheets) are vendored the same way into the showcase; Razor-isolated sample styles lose only the
  `::deep` combinator, and the Badge page's inline `<style>` block is extracted as is.

## Consequences

- A visual change belongs in DnetBlazor first, then a re-sync. A NetWasm-only divergence would need an
  explicit override layer and an ADR; none exists.
- The markup of each component must carry the same classes and attributes as the Razor markup, which the
  unit tests assert and the browser parity test checks through computed styles.
- NwUi.Browser always inserts library stylesheets before the page's first stylesheet. The showcase
  writes the links by hand (`NetWasmUIInjectAssets=false`) to keep the Blazor sample's order
  (Bootstrap → Dnet bundle → themes → site styles); package consumers get the automatic links.
