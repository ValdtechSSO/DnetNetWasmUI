using System;
using System.Collections.Generic;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Models;
using Dnet.NetWasm.Components.ImageEditor.Infrastructure.Services;
using NetWasm.UI.Reactive;

namespace Dnet.NetWasm.Components.ImageEditor;

public sealed partial class ImageEditorContent
{
    private sealed record LayerState(ImageEditorLayer[] Items, int Selected);
    private sealed record LayerRow(int Index, string Label);

    private readonly Signal<bool> layersAvailable = new(false);
    private readonly Signal<bool> layerEditing = new(false);
    private readonly Signal<IReadOnlyList<LayerRow>> layerRows = new(Array.Empty<LayerRow>());
    private readonly Signal<int> layerSelection = new(-1);
    private readonly Signal<int> layerX = new(0), layerY = new(0), layerWidth = new(1);
    private readonly Signal<bool> layerVisible = new(false), canUndo = new(false), canRedo = new(false);
    private readonly Signal<bool> canRevertPhoto = new(false);
    private readonly Signal<int> layerOpacity = new(100);
    private readonly Signal<ImageEditorBlend> layerBlend = new(ImageEditorBlend.Normal);
    private readonly Signal<bool> layerMasked = new(false), isTextLayer = new(false);
    private ImageEditorProjectTools ProjectTools => Tools.Project!;
    private bool ProjectEnabled => Tools.Project != null && browser is IImageEditorProjects;
    private readonly Signal<string> layerText = new(string.Empty);
    private LayerState currentLayers = new([], -1);
    private readonly List<LayerState> past = new(), future = new();
    private ImageEditorLayerTools Tools => DialogData.LayerTools!;
    private IImageEditorLayers LayerBrowser => (IImageEditorLayers)browser!;
    private int MaxLayerWidth => Math.Min(8192, sourceWidth);
    private bool VisibleLayers => Array.Exists(currentLayers.Items, l => l.Visible && l.Opacity > 0);

    private string? CropOverlayStyle() => layerEditing.Value
        ? cropStyles.Value + "visibility:hidden;" : cropStyles.Value;

    private void ToggleLayers()
    {
        if (!layersAvailable.Peek() || processing.Peek()) return;
        layerEditing.Value = !layerEditing.Peek();
        SyncLayerMode();
    }

    private void SyncLayerMode()
    {
        LayerBrowser.SetLayerMode(editorId, layerEditing.Peek(), cropDirty, currentLayers.Selected);
        previewCaption.Value = layerEditing.Peek() && !cropDirty ? $"{sourceWidth} × {sourceHeight} px" : FormatSelection();
    }

    private void SelectLayer(int index)
    {
        if (processing.Peek() || (uint)index >= currentLayers.Items.Length) return;
        currentLayers = currentLayers with { Selected = index };
        UpdateLayerFields();
        SyncLayerMode();
    }

    private void UpdateLayerFields()
    {
        int index = currentLayers.Selected;
        layerSelection.Value = index;
        if (index >= 0)
        {
            var item = currentLayers.Items[index];
            layerX.Value = item.X;
            layerY.Value = item.Y;
            layerWidth.Value = item.Width;
            layerVisible.Value = item.Visible;
            layerOpacity.Value = item.Opacity;
            layerBlend.Value = item.Blend;
            layerMasked.Value = item.EllipseMask;
            isTextLayer.Value = item.Svg == null;
            if (ProjectEnabled && item.Svg == null) layerText.Value = item.Label;
        }
    }

    private void PublishLayers()
    {
        var items = currentLayers.Items;
        var rows = new LayerRow[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i];
            string label = item.Label.Length > 20 ? item.Label[..19] + "…" : item.Label;
            rows[items.Length - i - 1] = new(i, $"{i + 1} · {label}" + (item.Visible ? "" : " ◌"));
        }
        layerRows.Value = rows;
        canUndo.Value = past.Count > 0;
        canRedo.Value = future.Count > 0;
        UpdateLayerFields();
    }

    // Pixel operations consume the current composite. Never replay a stale overlay on the new base.
    private void ClearLayers()
    {
        if (DialogData.LayerTools == null) return;
        Scheduler.Batch(() =>
        {
            currentLayers = new([], -1);
            past.Clear();
            future.Clear();
            canRevertPhoto.Value = false;
            layerEditing.Value = false;
            layersAvailable.Value = browser is IImageEditorLayers && (long)sourceWidth * sourceHeight <= 16777216;
            layerText.Value = "";
            PublishLayers();
            previewCaption.Value = FormatSelection();
        });
    }

    private void AddText()
    {
        string label = layerText.Peek().Trim();
        if (label.Length is > 0 and <= 120) AddLayer(label, null);
    }

    private void AddLayer(string label, string? svg)
    {
        if (currentLayers.Items.Length == 16) return;
        int x = cropDirty ? cropX.Peek() + cropWidth.Peek() / 2 : sourceWidth / 2;
        int y = cropDirty ? cropY.Peek() + cropHeight.Peek() / 2 : sourceHeight / 2;
        int size = Math.Clamp((cropDirty ? cropWidth.Peek() : sourceWidth) / (svg == null ? 3 : 5), 1, MaxLayerWidth);
        var item = new ImageEditorLayer(label, svg, x, y, size);
        ChangeLayers(new([.. currentLayers.Items, item], currentLayers.Items.Length));
    }

    private void LayerMoved(int index, int x, int y)
    {
        if (disposed || processing.Peek() || (uint)index >= currentLayers.Items.Length) return;
        var item = currentLayers.Items[index];
        if (item.X == x && item.Y == y) Scheduler.Batch(() => SelectLayer(index));
        else ReplaceLayer(index, item with { X = x, Y = y });
    }

    private void SetLayerPosition()
    {
        int i = currentLayers.Selected;
        if (i < 0) return;
        var item = currentLayers.Items[i] with
        {
            X = Math.Clamp(layerX.Peek(), 0, sourceWidth - 1),
            Y = Math.Clamp(layerY.Peek(), 0, sourceHeight - 1),
            Width = Math.Clamp(layerWidth.Peek(), 1, MaxLayerWidth)
        };
        if (item != currentLayers.Items[i]) ReplaceLayer(i, item);
        else UpdateLayerFields();
    }

    private void ReplaceLayer(int index, ImageEditorLayer item)
    {
        var items = (ImageEditorLayer[])currentLayers.Items.Clone();
        items[index] = item;
        ChangeLayers(new(items, index));
    }

    private void SetAppearance(ImageEditorBlend? blend = null, bool toggleMask = false, bool text = false)
    {
        int i = currentLayers.Selected;
        if (i < 0) return;
        var item = currentLayers.Items[i];
        var next = item with
        {
            Opacity = Math.Clamp(layerOpacity.Peek(), 0, 100),
            Blend = blend ?? item.Blend,
            EllipseMask = toggleMask ? !item.EllipseMask : item.EllipseMask,
            Label = text && item.Svg == null ? layerText.Peek().Trim() : item.Label
        };
        if (next != item && next.Label.Length is > 0 and <= 120) ReplaceLayer(i, next);
        else UpdateLayerFields();
    }

    private void RevertPhoto()
    {
        if (processing.Peek() || !canRevertPhoto.Peek() || browser is not IImageEditorProjects projects) return;
        projects.RevertPhoto(editorId);
        canRevertPhoto.Value = false;
        pixelsDirty = true;
        ClearResultStream();
    }

    private void ProjectFile(bool open) => Run(async () =>
    {
        if (disposed || processing.Peek() || browser is not IImageEditorProjects projects) return;
        Scheduler.Batch(() =>
        {
            processing.Value = true;
            processingFailed.Value = false;
        });
        try
        {
            if (!open) { await projects.SaveProject(editorId); return; }
            var restored = await projects.OpenProject(editorId, Tools.Presets);
            if (disposed || restored == null) return;
            ClearResultStream();
            pixelsDirty = true;
            cropDirty = false;
            past.Clear();
            future.Clear();
            currentLayers = new(restored.Layers, restored.Layers.Length - 1);
            Scheduler.Batch(() =>
            {
                layerText.Value = "";
                ratio.Value = 0;
                ratioRevision.Value = [ratioRevision.Peek()[0] + 1];
                canRevertPhoto.Value = restored.HasAdjustments;
                ApplyView(restored.View);
                PublishLayers();
                SyncLayerMode();
            });
        }
        catch (Exception error)
        {
            if (disposed) return;
            Console.WriteLine($"Dnet.NetWasm: project file failed. {error.Message}");
            Scheduler.Batch(() => processingFailed.Value = true);
        }
        finally
        {
            if (!disposed) Scheduler.Batch(() => processing.Value = false);
        }
    });

    private void ToggleVisibility()
    {
        int i = currentLayers.Selected;
        if (i >= 0) ReplaceLayer(i, currentLayers.Items[i] with { Visible = !currentLayers.Items[i].Visible });
    }

    private void ChangeOrder(int delta)
    {
        int i = currentLayers.Selected;
        var items = new List<ImageEditorLayer>(currentLayers.Items);
        if (i < 0 || (delta != 0 && (uint)(i + delta) >= items.Count)) return;
        var item = items[i];
        items.RemoveAt(i);
        if (delta != 0) items.Insert(i + delta, item);
        ChangeLayers(new(items.ToArray(), Math.Min(i + delta, items.Count - 1)));
    }

    private void History(bool undo)
    {
        var list = undo ? past : future;
        if (list.Count > 0) ChangeLayers(list[^1], undo ? -1 : 1);
    }

    // Store geometry and immutable source strings only. Commit after the browser has drawn successfully.
    private void ChangeLayers(LayerState next, int history = 0) => Run(async () =>
    {
        if (disposed || processing.Peek() || !layerEditing.Peek()) return;
        Scheduler.Batch(() =>
        {
            processing.Value = true;
            processingFailed.Value = false;
        });
        try
        {
            await LayerBrowser.SetLayers(editorId, next.Items);
            if (disposed) return;
            if (history < 0) past.RemoveAt(past.Count - 1);
            if (history > 0) future.RemoveAt(future.Count - 1);
            if (history == 0) future.Clear();
            var stack = history < 0 ? future : past;
            if (stack.Count == 50) stack.RemoveAt(0);
            stack.Add(currentLayers);
            currentLayers = next;
            ClearResultStream();
            Scheduler.Batch(() =>
            {
                PublishLayers();
                SyncLayerMode();
            });
        }
        catch (Exception error)
        {
            if (disposed) return;
            Console.WriteLine($"Dnet.NetWasm: layer edit failed. {error.Message}");
            Scheduler.Batch(() =>
            {
                UpdateLayerFields();
                processingFailed.Value = true;
            });
        }
        finally
        {
            if (!disposed) Scheduler.Batch(() => processing.Value = false);
        }
    });
}
