# Dnet.NetWasm.Components.AdminLayout.Infrastructure.HelperClasses

Assembly `Dnet.NetWasm`. [Index](../README.md)

## CurrentUser

```csharp
public class CurrentUser
```

A signed-in user, as Dnet.Blazor declares it.

- `public CurrentUser()`
- `public bool IsInGodRole { get; set; }`: Whether the user has every right.
- `public string LastName { get; set; }`: The last name.
- `public string Name { get; set; }`: The first name.
- `public string Token { get; set; }`: The user's token.
- `public string UserName { get; set; }`: The user name.

## LocalStorageData

```csharp
public class LocalStorageData
```

What Dnet.Blazor's layout keeps in `localStorage["DnetBlazor"]`. The port reads and writes only `LocalStorageData.IsMinified`.

- `public LocalStorageData()`
- `public CurrentUser CurrentUser { get; set; }`: The signed-in user (not used by the layout).
- `public bool IsMinified { get; set; }`: The navigation column is minified.
- `public Rights Rights { get; set; }`: The user's rights (not used by the layout).

## Rights

```csharp
public class Rights
```

A user's rights, as Dnet.Blazor declares them.

- `public Rights()`
- `public List<string> Values { get; set; }`: The right names.
