# Dnet.NetWasm.Components.Skeleton

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetSkeleton

```csharp
public sealed class DnetSkeleton : Component
```

An animated loading placeholder, standalone or covering content that stays mounted. Port of Dnet.Blazor's `DnetSkeleton`.

- `public DnetSkeleton()`
- `public Prop<bool> Animate { get; set; }`: Whether the placeholder pulses. Reduced-motion preferences always disable the animation.
- `public Slot ChildContent { get; set; }`: Optional content. It stays mounted and preserves its layout and state while hidden and inert during loading.
- `public Prop<bool> Circle { get; set; }`: Whether the placeholder is circular. Height determines its size; percentages use the container width. Width is ignored.
- `public Prop<string> Height { get; set; }`: An optional CSS height, or the reference size of a circle.
- `public Prop<bool> Visible { get; set; }`: Whether the loading placeholder covers the content.
- `public Prop<string> Width { get; set; }`: An optional CSS width. When omitted, the width token controls the size.
