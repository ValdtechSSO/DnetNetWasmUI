using Dnet.NetWasm.Components.Autocomplete;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Infrastructure.Services;
using NetWasm.UI.Dom;
using NetWasm.UI.Forms;

namespace Dnet.NetWasm.UnitTests;

public class AutocompleteTests
{
    public sealed record Person(string Name, string Company, string? LastName = null);

    private static readonly List<Person> People =
    [
        new("Sonja Carrillo", "SCENTRIC"), new("Rosella Hawkins", "ANIXANG"), new("Ana Cruz", "EWAVES"),
        new("Adrian Mcdowell", "PLANET"), new("Anna Forbes", "QUILK"), new("Baker Bryan", "OBLIQ"), new("anderson Morse", "ZILLAN"),
    ];

    private static readonly CustomFilter<Person> Filter = CustomFilter<Person>.FilterBy(p => p.Name).ThenFilterBy(p => p.Company);

    private static readonly CustomSort<Person> Sort = CustomSort<Person>.ByAscending<string>(p => p.Name).ThenDescending<string>(p => p.LastName ?? "");

    private sealed class Host(Func<Node> build) : Component
    {
        protected override Node Build() => Div(build(), new DnetOverlay { BaseZindex = 1100 });
    }

    private static TestRenderer Render(Func<Node> build)
    {
        var r = TestRenderer.Render(new Host(build), new Services().AddDnet());
        r.Viewport = new Rect(0, 0, 1280, 800);
        r.DispatchWindow(new DomEvent("resize"));
        return r;
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
            Scheduler.Flush();
        }
    }

    private static string[] Shown(TestRenderer r) => r.FindAll(".dnet-autocomplete-list-item").Select(e => e.Text.Trim()).ToArray();

    [Fact]
    public void Filters_match_any_member_and_sorts_keep_Blazor_order_without_culture_data()
    {
        // Name or company (PLANET, Bryan and ANIXANG contain "an" too), in the items' order.
        Assert.Equal(["Rosella Hawkins", "Ana Cruz", "Adrian Mcdowell", "Anna Forbes", "Baker Bryan", "anderson Morse"], Filter.Apply(People, "an").Select(p => p.Name));
        Assert.Equal(["Sonja Carrillo"], Filter.Apply(People, "scent").Select(p => p.Name));
        Assert.Equal(["Adrian Mcdowell", "Ana Cruz", "anderson Morse", "Anna Forbes", "Baker Bryan", "Rosella Hawkins", "Sonja Carrillo"],
            Sort.Apply(People, "", false).Select(p => p.Name));
        // OrderStartingBySearchedString: names starting with the text first, then the rest, each sorted.
        Assert.Equal(["Ana Cruz", "anderson Morse", "Anna Forbes", "Adrian Mcdowell", "Baker Bryan", "Rosella Hawkins", "Sonja Carrillo"],
            Sort.Apply(People, "an", true).Select(p => p.Name));
        Assert.True(DnetTextComparer.Instance.Compare("ana", "Ana") < 0);
        Assert.Throws<NullReferenceException>(() => CustomFilter<Person>.FilterBy(p => p.LastName!).Apply(People, "x"));
    }

    [Fact]
    public void Focus_opens_every_suggestion_and_a_choice_sets_the_value() => SingleThread.Run(async () =>
    {
        var field = new Field<string>("", DnetValidators.Required<string>("Name", "Enter a contact name."));
        var changes = new List<string>();
        var chosen = new List<Person?>();
        using var r = Render(() => new DnetFormField
        {
            Label = "Contact name", UseClearButton = true,
            ChildContent = new Slot(() => new DnetAutocomplete<Person, string>
            {
                Field = field, Items = People, DisplayValueConverter = p => p.Name, ValueConverter = p => p.Name, SortBy = Sort, FilterBy = Filter,
                DebounceTime = 20, ItemHeight = 50, Height = "320px", MinWidth = "0", PanelLabel = "Find a contact",
                ValueChanged = changes.Add, OnItemSelected = chosen.Add, Attributes = [Id("contact")],
            }.Render()),
        }.Render());
        var input = r.Find("#contact");
        Assert.Equal("combobox", input.GetAttribute("role"));
        Assert.Equal("list", input.GetAttribute("aria-autocomplete"));
        Assert.Equal("off", input.GetAttribute("autocomplete"));
        Assert.Equal("false", input.GetAttribute("aria-expanded"));
        Assert.Equal("mat-input-element valid", input.GetAttribute("class"));

        r.Dispatch(input, new DomEvent("focusin"));

        VirtualizeHost.ShowAll(r);
        Scheduler.Flush();
        Assert.Equal("true", input.GetAttribute("aria-expanded"));
        Assert.Equal("Find a contact", r.Find(".dnet-autocomplete-list-header-text").Text);
        Assert.Equal("Buscar", r.Find(".dnet-autocomplete-list-form .dnet-form-field-plain-label").Text);
        Assert.Single(r.FindAll(".dnet-autocomplete-list-form .dnet-list-search-icon"));
        Assert.Equal(People.Select(p => p.Name), Shown(r));   // unsorted until the user types
        Assert.Equal("margin-bottom: 2px; height:50px", r.Find(".dnet-autocomplete-list-item").GetAttribute("style"));

        r.Input(input, "an");
        r.Dispatch(input, new DomEvent("keyup", key: "n"));
        Assert.Equal(["an"], changes);
        await Until(() => Shown(r).Length == 6);
        // Starting with the text first, then containing it (name or company), each group sorted by name.
        Assert.Equal(["Ana Cruz", "anderson Morse", "Anna Forbes", "Adrian Mcdowell", "Baker Bryan", "Rosella Hawkins"], Shown(r));

        r.Click(r.FindAll(".dnet-autocomplete-list-item")[2]);
        Scheduler.Flush();
        Assert.Equal("Anna Forbes", field.Value);
        Assert.Equal(["an", "Anna Forbes"], changes);
        Assert.Equal("Anna Forbes", chosen[^1]!.Name);
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));
        Assert.Equal("false", input.GetAttribute("aria-expanded"));
        Assert.Equal("mat-input-element modified valid", input.GetAttribute("class"));
        Assert.Contains("dnet-form-field-label-raised", r.Find(".dnet-form-field-plain-wrapper").GetAttribute("class"));

        // The field's clear button empties it and shows the required error.
        r.Click(r.Find(".dnet-form-field-plain-control-container .dnet-component-icon-wrapper"));
        Scheduler.Flush();
        Assert.Null(field.Value);
        Assert.Equal("mat-input-element modified invalid", input.GetAttribute("class"));
    });

    [Fact]
    public void Text_typed_in_the_panel_search_edits_the_autocomplete() => SingleThread.Run(async () =>
    {
        var value = new Signal<string>("");
        using var r = Render(() => new DnetAutocomplete<Person, string>
        {
            Value = value, Items = People, DisplayValueConverter = p => p.Name, ValueConverter = p => p.Name, SortBy = Sort, FilterBy = Filter,
        }.Render());
        r.Dispatch(r.Find(".mat-input-element"), new DomEvent("focusin"));
        VirtualizeHost.ShowAll(r);
        Scheduler.Flush();
        var search = r.Find(".dnet-autocomplete-list-form input");
        r.Input(search, "bak");
        await Until(() => value.Value == "bak");
        Assert.Equal("bak", r.FindAll("input.mat-input-element")[0].Value);
        await Until(() => Shown(r).Length == 1);
        Assert.Equal(["Baker Bryan"], Shown(r));
    });

    [Fact]
    public void Server_side_search_reports_the_text_and_takes_new_data() => SingleThread.Run(async () =>
    {
        var stopped = new List<string?>();
        DnetAutocomplete<Person, string> auto = null!;
        using var r = Render(() => (auto = new DnetAutocomplete<Person, string>
        {
            EnableServerSide = true, DebounceTime = 20, DisplayValueConverter = p => p.Name, ValueConverter = p => p.Name, OnStopTyping = stopped.Add,
        }).Render());
        var input = r.Find(".mat-input-element");
        r.Dispatch(input, new DomEvent("focusin"));
        VirtualizeHost.ShowAll(r);
        Scheduler.Flush();
        Assert.Empty(Shown(r));
        r.Input(input, "ro");
        r.Dispatch(input, new DomEvent("keyup", key: "o"));
        await Until(() => stopped.Count == 1);
        Assert.Equal(["ro"], stopped);
        auto.UpdateData([People[1]]);
        Scheduler.Flush();
        Assert.Equal(["Rosella Hawkins"], Shown(r));

        // Tab closes the panel.
        r.KeyDown(input, "Tab");
        r.Dispatch(input, new DomEvent("keyup", key: "Tab"));
        Scheduler.Flush();
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));
        Assert.Throws<ArgumentNullException>(() => new DnetAutocomplete<Person, string>().Render());
    });
}
