# Dnet.NetWasm.Components.Overlay.Infrastructure.Enums

Assembly `Dnet.NetWasm`. [Index](../README.md)

## CloseReason

```csharp
public enum CloseReason
```

Why an overlay closed.

- `Apply = 3`: Applied.
- `Cancel = 2`: Dismissed (Escape, backdrop, outside pointer, close button).
- `Ok = 1`: Confirmed.

## DeviceType

```csharp
public enum DeviceType
```

The viewport class an overlay adapts to (by window width: ≤768 mobile, ≤1024 tablet).

- `Desktop = 2`: Wider.
- `Mobile = 0`: Up to 768px.
- `Tablet = 1`: Up to 1024px.

## HorizontalConnectionPos

```csharp
public enum HorizontalConnectionPos
```

A horizontal anchor of an origin or overlay.

- `Center = 2`: The centre.
- `End = 3`: The end edge (right in LTR).
- `Start = 1`: The start edge (left in LTR).

## OverlayScrollStrategy

```csharp
public enum OverlayScrollStrategy
```

What happens to an overlay when the document scrolls.

- `Block = 3`: The document cannot scroll while the overlay is open.
- `Close = 2`: The overlay closes (unless the scroll happens inside it).
- `Noop = 0`: Nothing.
- `Reposition = 1`: Connected overlays follow their origin.

## PositionStrategy

```csharp
public enum PositionStrategy
```

How an overlay is placed.

- `FlexibleConnectedTo = 2`: Next to an origin element, choosing the first preferred position that fits.
- `Global = 1`: Relative to the viewport (centred, top, left…).

## VerticalConnectionPos

```csharp
public enum VerticalConnectionPos
```

A vertical anchor of an origin or overlay.

- `Bottom = 3`: The bottom edge.
- `Center = 2`: The centre.
- `Top = 1`: The top edge.
