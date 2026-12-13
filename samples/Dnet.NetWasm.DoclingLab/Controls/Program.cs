using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using Dnet.NetWasm;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Components.Select;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Browser;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace DoclingLab.Controls;

public static partial class Program
{
    private static readonly DnetLocalizer Localizer = new();
    private static readonly Signal<IReadOnlyList<SelectField>> Fields = new([]);
    private static readonly Dictionary<string, SelectField> ById = [];

    public static void Main() { }

    [JSExport("start")]
    public static void Start() => BrowserApp.Start(new Root(),
        new Services().AddDnetOverlays().Add(Localizer), "#lab-controls");

    [JSExport("language")]
    public static void Language(string language) => Localizer.SetCulture(language == "en" ? "en-US" : "es-ES");

    [JSImport("selected", "labControls")]
    internal static extern void Selected(string id, int index);

    [JSExport("options")]
    public static void Options(string id, string label, string placeholder, string json, int selected)
    {
        using var data = JsonDocument.Parse(json);
        var items = new List<Choice>();
        foreach (var row in data.RootElement.EnumerateArray())
            items.Add(new Choice(items.Count, row[0].GetString()!, row[1].GetString()!,
                row.GetArrayLength() > 2 ? row[2].GetString() : null));

        Scheduler.Batch(() =>
        {
            if (!ById.TryGetValue(id, out var field))
            {
                field = new SelectField(id);
                ById.Add(id, field);
                Fields.Value = new List<SelectField>(ById.Values);
            }
            field.Label.Value = label;
            field.Placeholder.Value = placeholder;
            field.Items.Value = items;
            field.Value.Value = selected;
        });
    }

    [JSExport("disable")]
    public static void Disable(string id, bool disabled) =>
        Scheduler.Batch(() => ById[id].Disabled.Value = disabled);

    [JSExport("remove")]
    public static void Remove(string id)
    {
        if (ById.Remove(id)) Scheduler.Batch(() => Fields.Value = new List<SelectField>(ById.Values));
    }

    private sealed class Root : Component
    {
        protected override Node Build() => Div(
            Each(() => Fields.Value, field => field.Id, field => Portal("#" + field.Id, field.Select()).Render()),
            new DnetOverlay { BaseZindex = 1100 });
    }

    private sealed record Choice(int Index, string Key, string Text, string? Group);

    private sealed class SelectField(string id)
    {
        internal readonly string Id = id;
        internal readonly Signal<List<Choice>> Items = new([]);
        internal readonly Signal<int> Value = new(-1);
        internal readonly Signal<bool> Disabled = new(false);
        internal readonly Signal<string> Label = new("");
        internal readonly Signal<string> Placeholder = new("");

        internal DnetSelect<Choice,int> Select() => new()
        {
            Items = new(() => Items.Value),
            Value = Value,
            ValueConverter = item => item.Index,
            DisplayValueConverter = item => item.Text,
            ValueChanged = index => Selected(Id, index),
            Disabled = new(() => Disabled.Value || Items.Value.Count == 0),
            ResponsiveLabel = new(() => Label.Value),
            PlaceHolder = new(() => Placeholder.Value),
            Width = Id is "lang" or "runs" ? "180px" : "300px",
            MaxWidth = "calc(100vw - 16px)",
            Height = Id == "lang" ? "146px" : "264px",
            ItemHeight = Id == "outline" ? 50 : 40,
            OverlayPanelClass = "lab-select-panel",
            ItemChildContent = new Slot<Choice>(item =>
                Span(Class("lab-option"), Attr("role", "option"), Attr("data-value", item.Key),
                    Attr("id", Id + "-option-" + item.Index.ToString(CultureInfo.InvariantCulture)),
                    Attr("aria-posinset", (item.Index + 1).ToString(CultureInfo.InvariantCulture)),
                    Attr("aria-setsize", () => Items.Value.Count.ToString(CultureInfo.InvariantCulture)),
                    Attr("aria-selected", () => item.Index == Value.Value ? "true" : "false"),
                    Attr("title", item.Text), Span(item.Text), Small(item.Group ?? "")))
        };
    }
}
