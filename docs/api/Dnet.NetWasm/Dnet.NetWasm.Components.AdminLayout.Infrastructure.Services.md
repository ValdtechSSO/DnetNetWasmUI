# Dnet.NetWasm.Components.AdminLayout.Infrastructure.Services

Assembly `Dnet.NetWasm`. [Index](../README.md)

## ThemeMessageService<T>

```csharp
public class ThemeMessageService<T> : IThemeMessageService<T>
```

The default `IThemeMessageService`: a plain event.

- `public ThemeMessageService()`
- `public void SendMessage(ActionMessage<T> actionMessage)`: Sends a message to every subscriber.
- `public event Action<ActionMessage<T>> OnMessage`: Raised for every message.
