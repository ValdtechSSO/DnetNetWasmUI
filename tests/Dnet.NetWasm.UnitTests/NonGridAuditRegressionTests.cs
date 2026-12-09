using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Chips;
using Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.ConnectedPanel.Infrastructure.Models;
using Dnet.NetWasm.Components.DatePicker;
using Dnet.NetWasm.Components.DatePicker.Infrastructure.Models;
using Dnet.NetWasm.Components.DatePickerWeek;
using Dnet.NetWasm.Components.Overlay;
using Dnet.NetWasm.Components.PickList;
using Dnet.NetWasm.Components.PillTabs;
using Dnet.NetWasm.Components.Slider;
using Dnet.NetWasm.Components.Stepper;
using Dnet.NetWasm.Components.Tabs;
using Dnet.NetWasm.Components.TimePicker;
using Dnet.NetWasm.Components.Toast.Infrastructure.Enums;
using Dnet.NetWasm.Components.Toast.Infrastructure.Models;
using Dnet.NetWasm.Components.Tree;
using NetWasm.UI.Dom;
using NetWasm.UI.Forms;

namespace Dnet.NetWasm.UnitTests;

public class NonGridAuditRegressionTests
{
    private sealed record Item(int Id, string Name, bool Locked = false);

    [Fact]
    public void PickList_ClearSelection_does_not_add_unselected_disabled_items()
    {
        var items = new[] { new Item(1, "A", Locked: true), new Item(2, "B", Locked: true), new Item(3, "C") };
        var selected = new Signal<ISet<int>>(new HashSet<int> { 1, 3 });
        ISet<int>? emitted = null;

        var list = new PickList<Item, int>
        {
            Items = new((IReadOnlyList<Item>?)items),
            ItemKey = x => x.Id,
            ItemTemplate = new(x => Span(x.Name)),
            SearchTextSelector = x => x.Name,
            IsItemDisabled = x => x.Locked,
            SelectedKeys = selected,
            SelectedKeysChanged = keys => { emitted = keys; selected.Value = keys; },
        };

        var services = new Services().AddDnet("en-US");
        using var r = TestRenderer.Render(list, services);

        var clear = r.FindAll(".dnet-pick-list-actions button").Single(b => b.Text.Trim() == "Clear");
        r.Click(clear);
        Scheduler.Flush();

        Assert.NotNull(emitted);
        Assert.Equal([1], emitted!.OrderBy(x => x));
    }

    [Fact]
    public void ToastConfig_defaults_to_Information()
    {
        var config = new ToastConfig { Title = "Saved" };
        Assert.Equal(ToastType.Information, config.ToastType);
    }

    [Fact]
    public void ChipList_tracks_initially_selected_chips_and_enforces_single_select()
    {
        var first = new Signal<bool>(true);
        var second = new Signal<bool>(false);
        var list = new DnetChipList
        {
            Multi = false,
            ChildContent = new Slot(() => Spread(
                new DnetChip { Value = "One", Selected = first, Attributes = [Id("c1")] },
                new DnetChip { Value = "Two", Selected = second, Attributes = [Id("c2")] })),
        };

        using var r = TestRenderer.Render(list, new Services().AddDnet("en-US"));

        Assert.Equal("true", r.Find("#c1").GetAttribute("aria-pressed"));
        Assert.Equal("false", r.Find("#c2").GetAttribute("aria-pressed"));

        r.Click(r.Find("#c2"));
        Scheduler.Flush();

        Assert.Equal("false", r.Find("#c1").GetAttribute("aria-pressed"));
        Assert.Equal("true", r.Find("#c2").GetAttribute("aria-pressed"));
    }

    [Fact]
    public void ConnectedPanel_forwards_size_and_backdrop_config_and_toggles_after_open()
    {
        var services = new Services().AddDnet("en-US");
        IConnectedPanelService? panelService = null;
        Element? anchor = null;

        var host = new HostComponent(() =>
        {
            panelService = Inject<IConnectedPanelService>();
            anchor = Button(Id("anchor"), OnClick(() => { }));
            return Div(anchor, new DnetOverlay());
        });

        using var r = TestRenderer.Render(host, services);

        var reference = panelService!.Open(
            _ => Span(Id("panel-body"), "Hello"),
            anchor!,
            new ConnectedPanelConfig
            {
                BackdropClass = "custom-backdrop",
                MinWidth = "120px",
                MaxWidth = "400px",
                MinHeight = "80px",
                MaxHeight = "300px",
            });
        Scheduler.Flush();

        Assert.NotNull(r.Find("#panel-body"));
        Assert.Equal("custom-backdrop", reference.Config!.BackdropClass);
        Assert.Equal("120px", reference.Config.MinWidth);
        Assert.Equal("400px", reference.Config.MaxWidth);
        Assert.Equal("80px", reference.Config.MinHeight);
        Assert.Equal("300px", reference.Config.MaxHeight);

        // ToggleMenu must recognize the panel opened via Open() and close it instead of opening a second one.
        var toggled = panelService.ToggleMenu(_ => Span(Id("panel-body-2"), "Second"), anchor!);
        Scheduler.Flush();
        Assert.Null(toggled);
        Assert.Empty(r.FindAll("#panel-body"));
        Assert.Empty(r.FindAll("#panel-body-2"));
    }

    [Fact]
    public void Slider_does_not_raise_ValueChanged_when_clamped_value_is_unchanged()
    {
        var value = new Signal<double>(100);
        var calls = 0;
        var slider = new DnetSlider
        {
            Min = 0,
            Max = 100,
            Value = value,
            ValueChanged = _ => calls++,
            Attributes = [Id("slider")],
        };

        using var r = TestRenderer.Render(slider, new Services().AddDnet("en-US"));

        var input = r.Find("#slider input[type=range]");
        r.Input(input, "120");
        Scheduler.Flush();
        Assert.Equal(0, calls);

        r.Input(input, "50");
        Scheduler.Flush();
        Assert.Equal(1, calls);
        Assert.Equal(50, value.Value);
    }

    [Fact]
    public void Stepper_places_connector_lines_by_sorted_order_and_removes_unmounted_steps()
    {
        var showExtra = new Signal<bool>(true);
        var stepper = new DnetStepper
        {
            Orientation = (int)StepperOrientation.Horizontal,
            Attributes = [Id("stepper")],
            ChildContent = new Slot(() => Spread(
                new DnetStep { Label = "Second", Order = 2, ChildContent = new Slot(() => P("2")) },
                new DnetStep { Label = "First", Order = 1, ChildContent = new Slot(() => P("1")) },
                When(() => showExtra.Value, () => new DnetStep { Label = "Third", Order = 3, ChildContent = new Slot(() => P("3")) }.Render()))),
        };

        using var r = TestRenderer.Render(stepper, new Services().AddDnet("en-US"));

        var children = r.Find(".dnet-horizontal-stepper-header-container").Children;
        Assert.Equal(5, children.Count);
        Assert.Contains("dnet-step-header", children[0].GetAttribute("class"));
        Assert.Equal("dnet-stepper-horizontal-line", children[1].GetAttribute("class"));
        Assert.Contains("dnet-step-header", children[2].GetAttribute("class"));
        Assert.Equal("dnet-stepper-horizontal-line", children[3].GetAttribute("class"));
        Assert.Contains("dnet-step-header", children[4].GetAttribute("class"));

        showExtra.Value = false;
        Scheduler.Flush();

        var afterRemove = r.Find(".dnet-horizontal-stepper-header-container").Children;
        Assert.Equal(3, afterRemove.Count);
        Assert.Contains("dnet-step-header", afterRemove[0].GetAttribute("class"));
        Assert.Equal("dnet-stepper-horizontal-line", afterRemove[1].GetAttribute("class"));
        Assert.Contains("dnet-step-header", afterRemove[2].GetAttribute("class"));
    }

    [Fact]
    public void TreeNode_does_not_check_non_selectable_node()
    {
        var node = new TreeNodeModel<string> { TreeNodeData = "Locked", Selectable = false };
        var treeNode = new DnetTreeNode<string>
        {
            Node = node,
            CheckboxSelection = true,
            DisplayValueConverter = x => x,
        };

        using var r = TestRenderer.Render(treeNode, new Services().AddDnet("en-US"));
        var checkbox = r.Find("input[type=checkbox]");
        r.Dispatch(checkbox, new DomEvent("change", isChecked: true));
        Scheduler.Flush();

        Assert.False(node.IsSelected());
        Assert.Equal(false, checkbox.GetProperty("checked"));
    }

    [Fact]
    public void DateRangePicker_ignores_keydown_when_disabled_and_sets_aria_invalid_on_inputs()
    {
        var field = new Field<DnetDateRange?>(null);
        field.SetError("Required");
        field.MarkTouched();

        var picker = new DnetDateRangePicker
        {
            Field = field,
            Disabled = true,
        };

        var services = new Services().AddDnet("en-US");
        using var r = TestRenderer.Render(new HostComponent(() => Div(picker, new DnetOverlay())), services);

        var start = r.Find(".dnet-date-range-start");
        var end = r.Find(".dnet-date-range-end");
        Assert.Equal("true", start.GetAttribute("aria-invalid"));
        Assert.Equal("true", end.GetAttribute("aria-invalid"));

        r.Dispatch(start, new DomEvent("keydown", key: "ArrowDown"));
        Scheduler.Flush();
        Assert.False(picker.IsOpen);
    }

    [Fact]
    public void DatePickerWeek_supports_combobox_aria_and_keyboard_open_close()
    {
        var picker = new DnetDatePickerWeek();
        var services = new Services().AddDnet("en-US");
        using var r = TestRenderer.Render(new HostComponent(() => Div(picker, new DnetOverlay())), services);

        var root = r.Find(".dnet-plain-select");
        Assert.Equal("combobox", root.GetAttribute("role"));
        Assert.Equal("0", root.GetAttribute("tabindex"));
        Assert.Equal("false", root.GetAttribute("aria-expanded"));

        r.Dispatch(root, new DomEvent("keydown", key: "Enter"));
        Scheduler.Flush();
        Assert.True(picker.IsOpen);
        Assert.Equal("true", root.GetAttribute("aria-expanded"));

        r.Dispatch(root, new DomEvent("keydown", key: "Escape"));
        Scheduler.Flush();
        Assert.False(picker.IsOpen);
        Assert.Equal("false", root.GetAttribute("aria-expanded"));
    }

    [Fact]
    public void TimePicker_closes_open_panel_when_disabled()
    {
        var disabled = new Signal<bool>(false);
        var picker = new DnetTimePicker { Disabled = disabled };
        var services = new Services().AddDnet("en-US");
        using var r = TestRenderer.Render(new HostComponent(() => Div(picker, new DnetOverlay())), services);

        var input = r.Find("input.dnet-timepicker-input");
        r.Dispatch(input, new DomEvent("keydown", key: "ArrowDown"));
        Scheduler.Flush();
        Assert.True(picker.IsOpen);

        disabled.Value = true;
        Scheduler.Flush();
        Assert.False(picker.IsOpen);
    }

    [Fact]
    public void TabGroup_pagination_buttons_have_type_button_and_aria_labels()
    {
        var tabs = new DnetTabGroup
        {
            ChildContent = new Slot(() => Spread(
                new DnetTab { Label = "A", ChildContent = new Slot(() => P("A")) },
                new DnetTab { Label = "B", ChildContent = new Slot(() => P("B")) })),
        };

        using var r = TestRenderer.Render(tabs, new Services().AddDnet("en-US"));

        var before = r.Find("button.mat-tab-header-pagination-before");
        var after = r.Find("button.mat-tab-header-pagination-after");
        Assert.Equal("button", before.GetAttribute("type"));
        Assert.Equal("button", after.GetAttribute("type"));
        Assert.Equal("Previous", before.GetAttribute("aria-label"));
        Assert.Equal("Next", after.GetAttribute("aria-label"));
    }

    [Fact]
    public void PillTabs_computed_statuses_and_counts_update_on_approve()
    {
        var host = new HostComponent(() =>
        {
            var status = new Signal<string?>("pending");
            var requests = new Signal<IReadOnlyList<(string Id, string Status)>>([("RQ-1042", "pending"), ("RQ-1043", "approved")]);
            var pending = new Computed<int>(() => requests.Value.Count(r => r.Status == "pending"));
            var approved = new Computed<int>(() => requests.Value.Count(r => r.Status == "approved"));
            var statuses = new Computed<IReadOnlyList<DnetPillTabItem<string>>>(() =>
            [
                new("pending", "Pending", pending.Value),
                new("approved", "Approved", approved.Value),
                new("all", "All", requests.Value.Count),
            ]);

            void Approve(string id)
            {
                var list = requests.Peek().ToList();
                var idx = list.FindIndex(r => r.Id == id && r.Status == "pending");
                if (idx < 0) return;
                list[idx] = (id, "approved");
                requests.Value = list;
            }

            return Div(
                new DnetPillTabs<string>
                {
                    Items = new(() => statuses.Value),
                    Value = status,
                    Attributes = [Id("tabs")],
                    ChildContent = new Slot<DnetPillTabItem<string>>(tab =>
                    {
                        var items = new Computed<IReadOnlyList<(string Id, string Status)>>(() => requests.Value.Where(r => tab.Value == "all" || r.Status == tab.Value).ToList());
                        return Div(Each(items, r => r.Id, req => req.Status == "pending"
                            ? new DnetButton { Attributes = [Id("approve-" + req.Id)], OnClick = () => Approve(req.Id), ChildContent = new Slot(() => Text("Approve")) }.Render()
                            : Span(req.Id)));
                    }),
                },
                new DnetButton { Attributes = [Id("select-all")], OnClick = () => status.Value = "all", ChildContent = new Slot(() => Text("All")) },
                Span(Id("pending-total"), Text(() => pending.Value.ToString())));
        });

        using var r = TestRenderer.Render(host, new Services().AddDnet("en-US"));
        Assert.Equal("1", r.Find("#pending-total").Text);
        r.Click(r.Find("#select-all"));
        Scheduler.Flush();
        r.Click(r.Find("#approve-RQ-1042"));
        Scheduler.Flush();
        Assert.Equal("0", r.Find("#pending-total").Text);
    }

    private sealed class HostComponent : Component
    {
        private readonly Func<Node> content;

        public HostComponent(Func<Node> content) => this.content = content;

        protected override Node Build() => content();
    }
}
