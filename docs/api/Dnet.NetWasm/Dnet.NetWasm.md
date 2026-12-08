# Dnet.NetWasm

Assembly `Dnet.NetWasm`. [Index](../README.md)

## ComponentType

```csharp
public enum ComponentType
```

The Dnet component that opened an overlay; it selects the mobile/tablet behaviour.

- `Autocomplete = 3`: An autocomplete panel.
- `ConnectedPanel = 4`: A connected floating panel.
- `DatePicker = 5`: A date picker.
- `DatePickerWeek = 6`: A week date picker.
- `Dialog = 1`: A dialog.
- `FloatingDoubleList = 7`: A floating double list.
- `FloatingPanel = 8`: A floating panel.
- `Select = 2`: A select panel.
- `TimePicker = 11`: A time picker.
- `Toast = 10`: A toast.
- `ToolTip = 9`: A tooltip.

## DnetServices

```csharp
public static class DnetServices
```

App registration for Dnet.NetWasm, the counterpart of Dnet.Blazor's `AddDnetBlazor`.

- `public static Services AddDnet(this Services services, string defaultCulture = "es-ES")`: Registers the Dnet services for one app: the localizer (Spanish by default), the spinner service, the overlay service, the overlay-based services (dialogs, toasts, tooltips, connected and floating panels) and the admin layout's message service (`IThemeMessageService<ThemeConfigData>`). Services other than the localizer are created lazily on first injection. Pass the services to `BrowserApp.Start(root, services)` and place one `DnetOverlay` in the root layout.
- `public static Services AddDnetAdminLayout(this Services services)`: Registers the admin layout's theme message service lazily on first injection.
- `public static Services AddDnetOverlays(this Services services)`: Registers `IOverlayService` and the overlay-based services (`IDialogService`, `IToastService`, `ITooltipService`, `IConnectedPanelService` and `IFloatingPanelService`) lazily on first injection.
- `public static Services AddDnetSpinner(this Services services)`: Registers the global `ISpinnerService` lazily on first injection.

## ScrollInfo

```csharp
public class ScrollInfo
```

A horizontal scroll reported by the grid's script.

- `public ScrollInfo()`
- `public double DeltaX { get; set; }`: The gesture's horizontal distance.
- `public double ElementScrollLeft { get; set; }`: The scroll offset.
- `public double MaxScrollLeft { get; set; }`: The largest scroll offset.
