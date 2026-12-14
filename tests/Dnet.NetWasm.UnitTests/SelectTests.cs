using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Components.Select;
using NetWasm.UI.Dom;
using NetWasm.UI.Forms;

namespace Dnet.NetWasm.UnitTests;

public class SelectTests
{
    public sealed record Resource(int Id, string Name);

    private static readonly List<Resource> Resources = [new(1, "APi_1"), new(2, "APi_2"), new(3, "APi_3")];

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

    private static Node InField(Component select, string label = "API resource") =>
        new DnetFormField { Label = label, IsRequired = true, ChildContent = new Slot(() => select.Render()) }.Render();

    [Fact]
    public void A_closed_select_is_a_combobox_with_its_placeholder()
    {
        using var r = Render(() => InField(new DnetSelect<Resource, string>
        {
            Items = Resources, DisplayValueConverter = x => x.Name, ValueConverter = x => x.Name, PlaceHolder = "Select a resource",
        }));
        var combo = r.Find(".dnet-plain-select");
        Assert.Equal("combobox", combo.GetAttribute("role"));
        Assert.Equal("Seleccionar opción", combo.GetAttribute("aria-label"));
        Assert.Equal("0", combo.GetAttribute("tabindex"));
        Assert.Equal("listbox", combo.GetAttribute("aria-haspopup"));
        Assert.Equal("false", combo.GetAttribute("aria-expanded"));
        Assert.Equal("false", combo.GetAttribute("aria-disabled"));
        Assert.Equal("<div class=\"dnet-plain-select-trigger\"><div class=\"dnet-plain-select-value\"><span class=\"dnet-plain-select-value-text\"><span>Select a resource</span></span></div><div class=\"dnet-plain-select-arrow-wrapper\"><div class=\"dnet-plain-select-arrow\"></div></div></div>",
            r.Find(".dnet-plain-select-trigger").Html.Replace("<!---->", ""));
        Assert.DoesNotContain("dnet-form-field-label-raised", r.Find(".dnet-form-field-plain-wrapper").GetAttribute("class"));
    }

    [Fact]
    public void Choosing_an_option_sets_the_value_shows_it_and_closes_the_panel()
    {
        var field = new Field<string>(null!, DnetValidators.Required<string>("ApiResourceName"));
        var changes = new List<string>();
        var chosen = new List<Resource>();
        using var r = Render(() => InField(new DnetSelect<Resource, string>
        {
            Field = field, Items = Resources, DisplayValueConverter = x => x.Name, ValueConverter = x => x.Name,
            ValueChanged = changes.Add, OnItemSelected = chosen.Add, SupportTextValueConverter = x => "#" + x.Id,
        }));

        r.Click(r.Find(".dnet-plain-select"));

        VirtualizeHost.ShowAll(r);
        Scheduler.Flush();
        Assert.Equal("true", r.Find(".dnet-plain-select").GetAttribute("aria-expanded"));
        var pane = r.Find(".cdk-overlay-pane");
        Assert.Equal("listbox", pane.GetAttribute("role"));
        Assert.Equal("cdk-overlay-backdrop cdk-overlay-backdrop-showing cdk-overlay-transparent-backdrop", r.Find(".cdk-overlay-backdrop").GetAttribute("class"));
        Assert.Equal("Opciones", r.Find(".dnet-select-list-header-text").Text);
        Assert.Equal("Cerrar", r.Find(".dnet-select-list-header .dnet-dialog-icon-wrapper").GetAttribute("aria-label"));
        Assert.Equal("-1", r.Find(".dnet-select-list-items").GetAttribute("tabindex"));
        var options = r.FindAll(".dnet-select-list-item");
        Assert.Equal(3, options.Count);
        Assert.Equal("margin-bottom: 2px; height:40px", options[0].GetAttribute("style"));
        Assert.Equal("APi_2", options[1].Find(".dnet-select-list-item-headline").Text);
        Assert.Equal("#2", options[1].Find(".dnet-list-item-supporting-text").Text);

        r.Click(options[1]);
        Scheduler.Flush();
        Assert.Equal("APi_2", field.Value);
        Assert.Equal(["APi_2"], changes);
        Assert.Equal([Resources[1]], chosen);
        Assert.True(field.Touched);
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));
        Assert.Equal("false", r.Find(".dnet-plain-select").GetAttribute("aria-expanded"));
        Assert.Equal("APi_2", r.Find(".dnet-plain-select-value-text").Text);
        Assert.Contains("dnet-form-field-label-raised", r.Find(".dnet-form-field-plain-wrapper").GetAttribute("class"));
    }

    [Fact]
    public void Keyboard_opens_and_closes_and_disabled_selects_ignore_both()
    {
        var disabled = new Signal<bool>(false);
        using var r = Render(() => InField(new DnetSelect<Resource, string>
        {
            Items = Resources, DisplayValueConverter = x => x.Name, ValueConverter = x => x.Name, Disabled = new(() => disabled.Value),
        }));
        var combo = r.Find(".dnet-plain-select");
        foreach (var key in new[] { "Enter", " ", "ArrowDown" })
        {
            r.KeyDown(combo, key);
            Scheduler.Flush();
            Assert.Single(r.FindAll(".cdk-overlay-pane"));
            r.KeyDown(combo, "Escape");
            Scheduler.Flush();
            Assert.Empty(r.FindAll(".cdk-overlay-pane"));
        }

        disabled.Value = true;
        Scheduler.Flush();
        Assert.Equal("-1", combo.GetAttribute("tabindex"));
        Assert.Equal("true", combo.GetAttribute("aria-disabled"));
        Assert.Contains("dnet-control-disable", r.Find(".dnet-form-field-plain-control-container").GetAttribute("class"));
        r.Click(combo);
        VirtualizeHost.ShowAll(r);
        r.KeyDown(combo, "Enter");
        Scheduler.Flush();
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));
    }

    [Fact]
    public void Keyboard_tracks_a_separate_active_option_and_commits_only_on_confirmation()
    {
        var value = new Signal<int>(2);
        var changes = new List<int>();
        var chosen = new List<Resource>();
        using var r = Render(() => new DnetSelect<Resource, int>
        {
            Value = value, Items = Resources, AriaLabel = "Resource", ValueConverter = x => x.Id,
            DisplayValueConverter = x => x.Name, ValueChanged = changes.Add, OnItemSelected = chosen.Add,
        }.Render());
        var combo = r.Find(".dnet-plain-select");
        void Key(string key) { r.KeyDown(combo, key); Scheduler.Flush(); }
        Key(" ");
        VirtualizeHost.ShowAll(r);
        var pane = r.Find(".cdk-overlay-pane");
        Assert.Equal("Resource", pane.GetAttribute("aria-label"));
        Assert.Equal(pane.GetAttribute("id"), combo.GetAttribute("aria-controls"));
        var options = r.FindAll(".dnet-select-list-item");
        void Active(int index)
        {
            Assert.NotNull(options[index].GetAttribute("id"));
            Assert.Equal(options[index].GetAttribute("id"), combo.GetAttribute("aria-activedescendant"));
            Assert.Equal("true", options[index].GetAttribute("data-active"));
        }
        Active(1);
        Assert.Equal("option", options[1].GetAttribute("role"));
        Assert.Equal("2", options[1].GetAttribute("aria-posinset"));
        Assert.Equal("3", options[1].GetAttribute("aria-setsize"));
        Key("End");
        Key("ArrowDown");
        Active(2);
        Assert.Equal("true", options[1].GetAttribute("aria-selected"));
        Assert.Equal("false", options[2].GetAttribute("aria-selected"));
        Key("Home");
        Key("ArrowUp");
        Active(0);
        Key("ArrowDown");
        Key("ArrowDown");
        Active(2);
        Assert.Empty(changes);
        Assert.Equal(2, value.Value);
        Key("Enter");
        Assert.Equal([3], changes);
        Assert.Equal([Resources[2]], chosen);
        Assert.Null(combo.GetAttribute("aria-activedescendant"));
        Assert.Null(combo.GetAttribute("aria-controls"));
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));
    }

    [Fact]
    public void An_open_select_reacts_to_values_items_and_disabling_without_committing_the_cursor()
    {
        var items = new Signal<List<Resource>>(Resources);
        var value = new Signal<int>(1);
        var disabled = new Signal<bool>(false);
        var changes = new List<int>();
        using var r = Render(() => new DnetSelect<Resource, int>
        {
            Value = value, Items = new(() => items.Value), Disabled = new(() => disabled.Value),
            ValueConverter = x => x.Id, DisplayValueConverter = x => x.Name, ValueChanged = changes.Add,
        }.Render());
        var combo = r.Find(".dnet-plain-select");
        void Key(string key) { r.KeyDown(combo, key); Scheduler.Flush(); }
        Key("ArrowDown");
        VirtualizeHost.ShowAll(r);
        value.Value = 3;
        Scheduler.Flush();
        Assert.Equal(r.FindAll(".dnet-select-list-item")[2].GetAttribute("id"), combo.GetAttribute("aria-activedescendant"));
        items.Value = [];
        Scheduler.Flush();
        Assert.Null(combo.GetAttribute("aria-activedescendant"));
        Key("End");
        Key("Enter");
        items.Value = [Resources[1]];
        Scheduler.Flush();
        Assert.Equal("1", r.Find(".dnet-select-list-item").GetAttribute("aria-posinset"));
        Key("Tab");
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));
        Key("Enter");
        VirtualizeHost.ShowAll(r);
        disabled.Value = true;
        Scheduler.Flush();
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));
        Assert.Null(combo.GetAttribute("aria-controls"));
        Assert.Equal(3, value.Value);
        Assert.Empty(changes);
    }

    [Fact]
    public void Multi_select_space_and_enter_share_the_checkbox_path_without_closing()
    {
        var changes = new List<List<Resource>>();
        using var r = Render(() => new DnetSelect<Resource, int>
        {
            MultiSelect = true, Items = Resources, SelectedItems = [Resources[1]], IsSelectedFn = (a, b) => a.Id == b.Id,
            DisplayValueConverter = x => x.Name, OnSelectionChanged = changes.Add,
        }.Render());
        var combo = r.Find(".dnet-plain-select");
        void Key(string key) { r.KeyDown(combo, key); Scheduler.Flush(); }
        Key("Enter");
        VirtualizeHost.ShowAll(r);
        Assert.Equal("true", r.Find(".cdk-overlay-pane").GetAttribute("aria-multiselectable"));
        Key("ArrowUp");
        Key(" ");
        var first = r.FindAll(".dnet-select-list-item")[0];
        Assert.Equal("true", first.GetAttribute("aria-selected"));
        Assert.Single(first.FindAll(".dnet-checkbox-checked"));
        Assert.Equal([Resources[1], Resources[0]], Assert.Single(changes));
        Key("Enter");
        Assert.Equal("false", first.GetAttribute("aria-selected"));
        Assert.Equal(2, changes.Count);
        Assert.Equal([Resources[1]], changes[1]);
        Key("Escape");
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));
    }

    [Fact]
    public void Unmounting_the_open_select_releases_the_panel_and_its_active_row()
    {
        var shown = new Signal<bool>(true);
        using var r = Render(() => Div(When(() => shown.Value, () => new DnetSelect<Resource, int>
        {
            Items = Resources, ValueConverter = x => x.Id, DisplayValueConverter = x => x.Name,
        }.Render())));
        r.KeyDown(r.Find(".dnet-plain-select"), "Enter");
        VirtualizeHost.ShowAll(r);
        r.KeyDown(r.Find(".dnet-plain-select"), "End");
        Scheduler.Flush();
        var lastId = r.Find(".dnet-plain-select").GetAttribute("aria-activedescendant");
        Assert.NotNull(lastId);
        shown.Value = false;
        Scheduler.Flush();
        Assert.Empty(r.FindAll(".cdk-overlay-pane"));
        shown.Value = true;
        Scheduler.Flush();
        r.KeyDown(r.Find(".dnet-plain-select"), "Enter");
        VirtualizeHost.ShowAll(r);
        var firstId = r.FindAll(".dnet-select-list-item")[0].GetAttribute("id");
        Assert.NotEqual(lastId, firstId);
        Assert.Equal(firstId, r.Find(".dnet-plain-select").GetAttribute("aria-activedescendant"));
    }

    [Fact]
    public void Arrow_before_the_first_viewport_measurement_renders_the_target()
    {
        using var r = Render(() => new DnetSelect<Resource, int>
        {
            Items = Resources, ValueConverter = x => x.Id, DisplayValueConverter = x => x.Name,
        }.Render());
        var combo = r.Find(".dnet-plain-select");
        r.KeyDown(combo, "Enter");
        Scheduler.Flush();
        r.Dispatch(r.Find("dnet-virtualize"), new DomEvent("change", value: "ready"));
        r.KeyDown(combo, "ArrowDown");
        Scheduler.Flush();
        var rows = r.FindAll(".dnet-select-list-item");
        Assert.Equal(3, rows.Count);
        Assert.Equal(rows[1].GetAttribute("id"), combo.GetAttribute("aria-activedescendant"));
    }

    [Fact]
    public void Values_from_code_numeric_values_and_refreshed_data_update_the_display()
    {
        var id = new Signal<int>(0);
        var name = new Field<string>("APi_1");
        DnetSelect<Resource, string> dependent = null!;
        using var r = Render(() => Div(
            InField(new DnetSelect<Resource, int>
            {
                Value = id, Items = Resources, DisplayValueConverter = x => x.Name, ValueConverter = x => x.Id, PlaceHolder = "Select", Attributes = [Id("numeric")],
            }),
            InField(dependent = new DnetSelect<Resource, string> { Field = name, Items = Resources, DisplayValueConverter = x => x.Name, ValueConverter = x => x.Name })));
        var displays = r.FindAll(".dnet-plain-select-value-text");
        Assert.Equal("Select", displays[0].Text);   // 0 matches no option
        Assert.Equal("APi_1", displays[1].Text);

        id.Value = 3;
        Scheduler.Flush();
        Assert.Equal("APi_3", r.FindAll(".dnet-plain-select-value-text")[0].Text);
        Assert.Contains("dnet-form-field-label-raised", r.FindAll(".dnet-form-field-plain-wrapper")[0].GetAttribute("class"));

        dependent.RefreshData([new(4, "ApiResourceObject2_1")]);
        Scheduler.Flush();
        Assert.Null(name.Value);
        Assert.True(name.Touched);
        Assert.Equal("", r.FindAll(".dnet-plain-select-value-text")[1].Text);
        r.Click(r.FindAll(".dnet-plain-select")[1]);
        VirtualizeHost.ShowAll(r);
        Scheduler.Flush();
        Assert.Equal("ApiResourceObject2_1", Assert.Single(r.FindAll(".dnet-select-list-item")).Text);
    }

    [Fact]
    public void A_new_items_list_rebuilds_the_options()
    {
        var items = new Signal<List<Resource>>(Resources);
        using var r = Render(() => new DnetSelect<Resource, string> { Items = new(() => items.Value), DisplayValueConverter = x => x.Name, ValueConverter = x => x.Name }.Render());
        r.Click(r.Find(".dnet-plain-select"));
        VirtualizeHost.ShowAll(r);
        Scheduler.Flush();
        Assert.Equal(3, r.FindAll(".dnet-select-list-item").Count);
        r.KeyDown(r.Find(".dnet-plain-select"), "Escape");
        items.Value = [Resources[0]];
        Scheduler.Flush();
        r.Click(r.Find(".dnet-plain-select"));
        VirtualizeHost.ShowAll(r);
        Scheduler.Flush();
        Assert.Single(r.FindAll(".dnet-select-list-item"));
    }

    [Fact]
    public void An_open_select_tracks_replaced_options_and_label()
    {
        var items = new Signal<List<Resource>>([Resources[0]]);
        var label = new Signal<string>("Initial");
        var value = new Signal<int>(1);
        var changes = new List<int>();
        using var r = Render(() => new DnetSelect<Resource, int>
        {
            Items = new(() => items.Value), ResponsiveLabel = new(() => label.Value), Value = value,
            DisplayValueConverter = x => x.Name, ValueConverter = x => x.Id, ValueChanged = changes.Add,
        }.Render());

        r.Click(r.Find(".dnet-plain-select"));

        VirtualizeHost.ShowAll(r);
        Scheduler.Flush();
        items.Value = [];
        Scheduler.Flush();
        Assert.Empty(r.FindAll(".dnet-select-list-item"));
        label.Value = "Updated";
        Scheduler.Flush();
        Assert.Equal("Updated", r.Find(".dnet-select-list-header-text").Text);
        Assert.Equal("Updated", r.Find(".cdk-overlay-pane").GetAttribute("aria-label"));
        items.Value = [Resources[2]];
        Scheduler.Flush();
        var option = Assert.Single(r.FindAll(".dnet-select-list-item"));
        Assert.Equal("APi_3", option.Text);
        Assert.Empty(changes);
        r.Click(option);
        Scheduler.Flush();
        Assert.Equal(3, value.Value);
        Assert.Equal([3], changes);
    }

    [Fact]
    public void Refreshing_an_open_multi_select_replaces_its_selection()
    {
        var changes = new List<List<Resource>>();
        var select = new DnetSelect<Resource, int>
        {
            MultiSelect = true, Items = Resources, SelectedItems = [Resources[0]],
            IsSelectedFn = (a, b) => a.Id == b.Id, DisplayValueConverter = x => x.Name,
            OnSelectionChanged = changes.Add,
        };
        using var r = Render(select.Render);
        r.Click(r.Find(".dnet-plain-select"));
        VirtualizeHost.ShowAll(r);
        Scheduler.Flush();
        select.RefreshData([Resources[1]]);
        Scheduler.Flush();
        var option = Assert.Single(r.FindAll(".dnet-select-list-item"));
        Assert.Equal("APi_2", option.Text);
        r.Click(option);
        Scheduler.Flush();
        Assert.Equal([Resources[1]], Assert.Single(changes));
        Assert.Single(option.FindAll(".dnet-checkbox-checked"));
    }

    [Fact]
    public void An_empty_or_unmatched_value_shows_the_placeholder_and_zero_can_be_selected()
    {
        var value = new Signal<int?>(null);
        using var r = Render(() => new DnetSelect<int, int?>
        {
            Value = value, Items = new List<int> { 2, 0 }, ValueConverter = x => x,
            DisplayValueConverter = x => x.ToString(), PlaceHolder = "Choose",
            ValueDisplayContent = new Slot<int>(x => Strong("Selected " + x)),
        }.Render());

        Assert.Equal("Choose", r.Find(".dnet-plain-select-value").Text);
        value.Value = 7;
        Scheduler.Flush();
        Assert.Equal("Choose", r.Find(".dnet-plain-select-value").Text);
        value.Value = 0;
        Scheduler.Flush();
        Assert.Equal("Selected 0", r.Find(".dnet-plain-select-value strong").Text);
    }

    [Fact]
    public void Multi_select_shows_the_selection_and_reports_changes()
    {
        var reported = new List<List<Resource>>();
        using var r = Render(() => InField(new DnetSelect<Resource, string>
        {
            MultiSelect = true, Items = Resources, SelectedItems = [Resources[0], Resources[2]], IsSelectedFn = (a, b) => a.Id == b.Id,
            DisplayValueConverter = x => x.Name, OnSelectionChanged = reported.Add,
        }));
        Assert.Equal("APi_1, APi_3", r.Find(".dnet-select-multi-value-wrapper .dnet-select-multi-value").Text);
        Assert.Contains("dnet-form-field-label-raised", r.Find(".dnet-form-field-plain-wrapper").GetAttribute("class"));

        r.Click(r.Find(".dnet-plain-select"));

        VirtualizeHost.ShowAll(r);
        Scheduler.Flush();
        var options = r.FindAll(".dnet-select-list-item");
        Assert.All(options, o => Assert.Single(o.FindAll(".dnet-select-list-item-prefix .dnet-checkbox")));
        r.Click(options[1]);
        Scheduler.Flush();
        Assert.Single(r.FindAll(".cdk-overlay-pane"));   // stays open
        Assert.Equal(["APi_1", "APi_3", "APi_2"], reported[^1].Select(x => x.Name));
        Assert.Equal("APi_1, APi_3, APi_2", r.Find(".dnet-select-multi-value").Text);

        r.Click(options[0]);
        Scheduler.Flush();
        Assert.Equal("APi_3, APi_2", r.Find(".dnet-select-multi-value").Text);
        Assert.Throws<InvalidOperationException>(() => new DnetSelect<Resource, string> { MultiSelect = true }.Render());
    }

    [Fact]
    public void Value_template_and_option_templates_render_where_Dnet_Blazor_puts_them()
    {
        var value = new Signal<string>("APi_2");
        using var r = Render(() => new DnetSelect<Resource, string>
        {
            Value = value, Items = Resources, DisplayValueConverter = x => x.Name, ValueConverter = x => x.Name,
            ValueDisplayContent = new Slot<Resource>(x => Strong(Class("chosen"), x.Name)),
            ItemPrefixContent = new Slot<Resource>(x => Span(Class("icon"), x.Id.ToString())),
            ItemChildContent = new Slot<Resource>(x => Em(x.Name)),
        }.Render());
        Assert.Equal("<div class=\"dnet-select-list-item-prefix\"><strong class=\"chosen\">APi_2</strong></div>", r.Find(".dnet-plain-select-value .dnet-select-list-item-prefix").Html.Replace("<!---->", ""));
        value.Value = "APi_3";
        Scheduler.Flush();
        Assert.Equal("APi_3", r.Find(".chosen").Text);

        r.Click(r.Find(".dnet-plain-select"));

        VirtualizeHost.ShowAll(r);
        Scheduler.Flush();
        var option = r.FindAll(".dnet-select-list-item")[0];
        Assert.Equal("1", option.Find(".dnet-select-list-item-prefix .icon").Text);
        Assert.Equal("APi_1", option.Find(".dnet-select-list-item-content em").Text);
        Assert.Empty(option.FindAll(".dnet-select-list-item-headline"));
    }
}
