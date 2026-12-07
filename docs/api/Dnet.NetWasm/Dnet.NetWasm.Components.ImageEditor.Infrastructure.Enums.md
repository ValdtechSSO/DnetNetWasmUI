# Dnet.NetWasm.Components.ImageEditor.Infrastructure.Enums

Assembly `Dnet.NetWasm`. [Index](../README.md)

## ImageEditorControlType

```csharp
public enum ImageEditorControlType
```

The editing controls the toolbar can show. Port of Dnet.Blazor's `ImageEditorControlType`.

- `Crop = 1`: Crop to the selection.
- `FlipHorizontal = 5`: Mirror horizontally.
- `FlipVertical = 6`: Mirror vertically.
- `Resize = 2`: Kept for compatibility: Dnet.Blazor 6.2.1 renders no control for it.
- `RotateClockWise = 3`: Quarter turn to the right.
- `RotateCounterClockWise = 4`: Quarter turn to the left.
