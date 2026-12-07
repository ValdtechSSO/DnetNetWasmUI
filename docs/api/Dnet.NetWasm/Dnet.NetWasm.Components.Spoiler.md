# Dnet.NetWasm.Components.Spoiler

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetSpoiler

```csharp
public sealed class DnetSpoiler : Component
```

A height-limited preview with an automatic expand/collapse control. Port of Dnet.Blazor's `DnetSpoiler`: the same `<dnet-spoiler>` custom element measures the content, hides the toggle when nothing overflows and makes off-screen controls inert while collapsed. Load `_content/Dnet.NetWasm/assets/dnet.mjs` for that behaviour.

- `public DnetSpoiler()`
- `public Prop<string> AriaLabel { get; set; }`: The accessible name of the content region. Omit it to avoid adding a region landmark.
- `public Slot ChildContent { get; set; }`: The content. It stays mounted when collapsed.
- `public bool DefaultExpanded { get; set; }`: The initial state when `DnetSpoiler.Expanded` is omitted.
- `public Signal<bool> Expanded { get; set; }`: The controlled expanded state (`@bind-Expanded`). When null, `DnetSpoiler.DefaultExpanded` applies.
- `public Action<bool> ExpandedChanged { get; set; }`: Raised with the new state when the user toggles the content.
- `public Prop<string> HideAriaLabel { get; set; }`: An optional accessible label for the expanded state's button.
- `public Prop<string> HideLabel { get; set; }`: The label of the button that collapses the content. Defaults to the localized "Show less".
- `public Prop<int> MaxHeight { get; set; }`: The visible height, in pixels, when collapsed. Zero hides the entire preview.
- `public Prop<string> ShowAriaLabel { get; set; }`: An optional accessible label for the collapsed state's button.
- `public Prop<string> ShowLabel { get; set; }`: The label of the button that reveals the content. Defaults to the localized "Show more".
