using System.Collections.Generic;
using Dnet.NetWasm.Components.List;
using Dnet.NetWasm.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>
/// /List/fixed-height — not in the Blazor sample (ADR-0030): a DnetList with a height of its own, which keeps its box when a
/// search or a last page shows fewer rows, beside one that follows its rows. Neither sits in a container with a height.
/// </summary>
public sealed class ListHeightPage : Component
{
    private sealed record Person(string Name, string Role);

    private static readonly List<Person> People =
    [
        new("Alba Obrien", "Design"), new("Adrian Mcdowell", "Engineering"), new("Alexander Cummings", "Engineering"),
        new("Bianca Hale", "Support"), new("Carla Whitfield", "Design"), new("Dario Lund", "Sales"),
        new("Elena Kimball", "Engineering"), new("Fabio Osage", "Support"), new("Greta Ryerson", "Sales"),
        new("Hugo Bangor", "Design"), new("Irene Applegate", "Engineering"), new("Julian Veterans", "Sales"),
    ];

    protected override Node Build()
    {
        var localizer = Inject<DnetLocalizer>();
        string T(string es, string en) => localizer.Culture.Language == "en" ? en : es;

        ListOptions<Person> Options() => new()
        {
            DisplayValueConverter = person => person.Name,
            SupportTextValueConverter = person => person.Role,
            SortedData = person => person.Name,
            SearchValueConverter = person => person.Name,
            HeaderText = T("Personas", "People"),
            ItemSize = 56,
            EnableSearching = true,
            EnableSorting = true,
            PageSize = 5,
            EnablePagingination = true,
            CheckboxSelectionColumn = true,
            ShowHeader = true,
            ShowFooter = true,
        };

        // Each list sits in a plain block, whose height is its content's: nothing but Height sizes the list.
        DnetList<Person> Directory(string? height) => new()
        {
            Items = new List<Person>(People), ListOptions = Options(), Height = height,
            Label = T("Buscar personas", "Search people"), PlaceHolder = T("Escribe un nombre", "Type a name"),
        };

        return new DemoPage
        {
            Id = "demo-list-height",
            Title = () => T("List: altura fija", "List: fixed height"),
            Category = () => T("Presentación de datos", "Data display"),
            Description = () => T(
                "Con Height la lista conserva su caja cuando una búsqueda o la última página muestran menos filas; sin ella, y sin un contenedor con altura, la lista mide lo que sus filas.",
                "With Height the list keeps its box when a search or the last page shows fewer rows; without it, and without a container that has a height, the list is as tall as its rows."),
            ChildContent = new Slot(() => Div(Class("demo-grid"),
                new DemoCard
                {
                    Id = "list-height-fixed",
                    Title = () => T("Con altura", "With a height"),
                    Eyebrow = () => "Height = \"520px\"",
                    Description = () => T("Busca «al» o ve a la última página: la caja no cambia.", "Search \"al\" or go to the last page: the box does not change."),
                    ChildContent = new Slot(() => Div(Directory("520px"))),
                },
                new DemoCard
                {
                    Id = "list-height-content",
                    Title = () => T("Sin altura", "Without a height"),
                    Eyebrow = () => T("Como en Dnet.Blazor", "As in Dnet.Blazor"),
                    Description = () => T("La misma lista sigue a sus filas.", "The same list follows its rows."),
                    ChildContent = new Slot(() => Div(Directory(null))),
                })),
        }.Render();
    }
}
