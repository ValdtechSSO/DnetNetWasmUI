# Dnet.NetWasm.Components.AdminLayout.Infrastructure.Models

Assembly `Dnet.NetWasm`. [Index](../README.md)

## ActionMessage<T>

```csharp
public class ActionMessage<T>
```

A layout message: who sent it and the state it carries.

- `public ActionMessage()`
- `public T Data { get; set; }`: The state the message carries.
- `public ThemeMessageEmitter Emitter { get; set; }`: Who sent the message.

## ClientRectValues

```csharp
public class ClientRectValues
```

An element's `getBoundingClientRect()`. Kept for compatibility with Dnet.Blazor's interop models.

- `public ClientRectValues()`
- `public double Bottom { get; set; }`: The bottom edge.
- `public double Height { get; set; }`: The height.
- `public double Left { get; set; }`: The left edge.
- `public double Right { get; set; }`: The right edge.
- `public double Top { get; set; }`: The top edge.
- `public double Width { get; set; }`: The width.
- `public double X { get; set; }`: The left edge.
- `public double Y { get; set; }`: The top edge.

## ElementOffsets

```csharp
public class ElementOffsets
```

An element's offset box. Kept for compatibility with Dnet.Blazor's interop models.

- `public ElementOffsets()`
- `public int OffsetHeight { get; set; }`: The height.
- `public int OffsetLeft { get; set; }`: The left, relative to the offset parent.
- `public int OffsetTop { get; set; }`: The top, relative to the offset parent.
- `public int OffsetWidth { get; set; }`: The width.

## ThemeConfigData

```csharp
public class ThemeConfigData
```

The layout state a message sets on `DesktopLayout`.

- `public ThemeConfigData()`
- `public bool IsDesktopMode { get; set; }`: Desktop mode (`desktop-layout`).
- `public bool IsFooterHidden { get; set; }`: Hides the footer.
- `public bool IsHeaderFixed { get; set; }`: Fixes the header.
- `public bool IsHeaderHidden { get; set; }`: Hides the header.
- `public bool IsLeftColumnFixed { get; set; }`: Fixes the navigation column.
- `public bool IsLeftColumnHidden { get; set; }`: Hides the navigation column.
- `public bool IsMinified { get; set; }`: The navigation column shows only short texts and icons.
- `public bool IsResponsiveMenu { get; set; }`: Opens the navigation on narrow screens (`responsive-menu`).
- `public bool ShowMinifier { get; set; }`: Shows the minifier.
