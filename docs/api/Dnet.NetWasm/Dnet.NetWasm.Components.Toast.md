# Dnet.NetWasm.Components.Toast

Assembly `Dnet.NetWasm`. [Index](../README.md)

## DnetToast

```csharp
public sealed class DnetToast : Component
```

One toast: severity icon, title, message or custom content, up to two actions, a close button and a progress bar; the countdown pauses on hover and focus and Escape closes it. Port of `DnetToast`.

- `public DnetToast()`
- `public IReadOnlyList<ToastAction> Actions { get; set; }`: Up to two actions.
- `public string CloseIconClass { get; set; }`: The close icon class.
- `public Slot ContentChild { get; set; }`: Custom message content.
- `public Action Dismissed { get; set; }`: Called after the closing animation; without it the toast closes its overlay.
- `public int? DurationMilliseconds { get; set; }`: Milliseconds before closing.
- `public int ExcutionTime { get; set; }`: Seconds before closing.
- `public bool ShowExcutionTime { get; set; }`: Marks the toast with `data-show-execution-time`.
- `public ToastStrings Strings { get; set; }`: Text overrides.
- `public string Text { get; set; }`: The message.
- `public Func<string, string> TextLocalizer { get; set; }`: Translates title, text and action labels.
- `public string Title { get; set; }`: The title.
- `public string ToastClass { get; set; }`: Extra classes.
- `public ToastType ToastType { get; set; }`: The severity.
- `public string ToastTypeColor { get; set; }`: An accent colour.
- `public string ToastTypeIconClass { get; set; }`: The icon class (legacy name).
- `public string TypeIconClass { get; set; }`: The icon class.

## DnetToastStack

```csharp
public sealed class DnetToastStack : Component
```

A stack of toasts in one overlay, split into a polite and an assertive live region. Port of `DnetToastStack`.

- `public DnetToastStack()`
- `public int Width { get; set; }`: The stack width in px.

## ToastStrings

```csharp
public sealed record ToastStrings
```

Toast text overrides, per instance or registered app-wide. Port of Dnet.Blazor's `ToastStrings`.

- `public ToastStrings()`
- `public string CloseLabel { get; init; }`: The close button's accessible name.
- `public static ToastStrings Default { get; }`: The defaults.
