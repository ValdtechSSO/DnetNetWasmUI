# Dnet.NetWasm.Components.AdminLayout.Infrastructure.Enums

Assembly `Dnet.NetWasm`. [Index](../README.md)

## ThemeMessageEmitter

```csharp
public enum ThemeMessageEmitter
```

Who sent a layout message.

- `DefaultComponent = 1`: Any component other than the minifier: the message carries the whole layout state.
- `DesktopMinifyMenu = 2`: The `DesktopMinifyMenu`: the message carries only the minified state.
