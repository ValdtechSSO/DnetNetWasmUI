# Dnet.NetWasm.Components.AdminLayout.Infrastructure.Interfaces

Assembly `Dnet.NetWasm`. [Index](../README.md)

## IThemeMessageService<T>

```csharp
public interface IThemeMessageService<T>
```

Carries layout messages between the AdminLayout components (header, navigation, minifier, menu) and `DesktopLayout`.

- `void SendMessage(ActionMessage<T> actionMessage)`: Sends a message to every subscriber.
- `event Action<ActionMessage<T>> OnMessage`: Raised for every message.
