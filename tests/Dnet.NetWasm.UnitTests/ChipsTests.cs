using Dnet.NetWasm.Components.Chips;

namespace Dnet.NetWasm.UnitTests;

public class ChipsTests
{
    private static DnetChipList List(bool multi, Action<List<DnetChip>>? changed, params DnetChip[] chips) => new()
    {
        Multi = multi,
        OnSelectionChange = changed,
        ChildContent = new Slot(() => Spread(Array.ConvertAll(chips, c => (Content)c))),
    };

    [Fact]
    public void Renders_the_Dnet_markup_with_value_and_remove_button()
    {
        using var r = TestRenderer.Render(List(false, null, new DnetChip { Value = "Design", Attributes = [Id("c1")] }));

        Assert.Single(r.FindAll("div.dnet-chip-list div.dnet-chip-list-wrapper div.dnet-chip"));
        var chip = r.Find("#c1");
        Assert.Equal("dnet-chip dnet-standard-chip dnet-chip-with-trailing-icon dnet-chip-size-sm", chip.GetAttribute("class"));
        Assert.Equal("button", chip.GetAttribute("role"));
        Assert.Equal("0", chip.GetAttribute("tabindex"));
        Assert.Equal("false", chip.GetAttribute("aria-pressed"));
        Assert.False(chip.HasAttribute("aria-disabled"));
        Assert.False(chip.HasAttribute("style"));
        Assert.Equal("Design", chip.Find("span").Text);
        var remove = chip.Find("button.dnet-chip-remove.dnet-chip-trailing-icon");
        Assert.Equal("Quitar etiqueta", remove.GetAttribute("aria-label"));
        Assert.Equal("dnet-chips-icon dnet-chips-icon-remove", remove.Find(".dnet-chips-icon").GetAttribute("class"));
        Assert.Equal("--_icon-scale:0.875em;background-size:0.875em", remove.Find(".dnet-chips-icon").GetAttribute("style"));
    }

    [Fact]
    public void Single_selection_deselects_the_previous_chip_and_reports_the_selection()
    {
        var reports = new List<List<string?>>();
        var a = new DnetChip { Value = "A", Removable = false, Attributes = [Id("a")] };
        var b = new DnetChip { Value = "B", Removable = false, Attributes = [Id("b")] };
        using var r = TestRenderer.Render(List(false, chips => reports.Add(chips.ConvertAll(c => c.Value)), a, b));

        r.Click(r.Find("#a"));
        r.KeyDown(r.Find("#b"), "Enter");

        Assert.Equal("false", r.Find("#a").GetAttribute("aria-pressed"));
        Assert.Equal("true", r.Find("#b").GetAttribute("aria-pressed"));
        Assert.Equal([["A"], ["B"]], reports);
        Assert.False(a.IsSelected());
        Assert.True(b.IsSelected());
    }

    [Fact]
    public void Multi_selection_keeps_several_and_space_toggles_off()
    {
        List<DnetChip>? last = null;
        using var r = TestRenderer.Render(List(true, c => last = c,
            new DnetChip { Value = "A", Attributes = [Id("a")] }, new DnetChip { Value = "B", Attributes = [Id("b")] }));

        r.Click(r.Find("#a"));
        r.Click(r.Find("#b"));
        Assert.Equal(2, last!.Count);
        r.KeyDown(r.Find("#a"), " ");
        Assert.Equal(["B"], last!.ConvertAll(c => c.Value));
    }

    [Fact]
    public void Disabled_and_not_selectable_chips_ignore_the_user()
    {
        var calls = 0;
        using var r = TestRenderer.Render(List(true, _ => calls++,
            new DnetChip { Value = "D", Disabled = true, Attributes = [Id("d")] },
            new DnetChip { Value = "N", Selectable = false, Attributes = [Id("n")] }));

        r.Click(r.Find("#d"));
        r.Click(r.Find("#n"));

        Assert.Equal(0, calls);
        Assert.Equal("-1", r.Find("#d").GetAttribute("tabindex"));
        Assert.Equal("true", r.Find("#d").GetAttribute("aria-disabled"));
        Assert.True(r.Find("#d button").HasAttribute("disabled"));
        Assert.Equal("false", r.Find("#n").GetAttribute("aria-pressed"));
    }

    [Fact]
    public void Remove_raises_OnRemoved_without_toggling_the_chip()
    {
        DnetChip? removed = null;
        var changes = 0;
        using var r = TestRenderer.Render(List(false, _ => changes++,
            new DnetChip { Value = "X", OnRemoved = c => removed = c, Attributes = [Id("x")] }));

        r.Click(r.Find("#x button"));

        Assert.Equal("X", removed!.Value);
        Assert.Equal(0, changes);
        Assert.Equal("false", r.Find("#x").GetAttribute("aria-pressed"));
    }

    [Fact]
    public void Parent_Selected_value_is_applied_and_colours_follow_the_state()
    {
        var selected = new Signal<bool>(false);
        using var r = TestRenderer.Render(List(false, null, new DnetChip
        {
            Value = "C", Selected = selected, ChipSize = ChipSize.Large, AvatarIcon = "my-avatar",
            BackgroungColor = "red", Color = "white", BackgroungColorSelected = "blue", Attributes = [Id("c")],
        }));

        var chip = r.Find("#c");
        Assert.Contains("dnet-chip-size-lg", chip.GetAttribute("class"));
        Assert.Equal("background-color:red; color:white;", chip.GetAttribute("style"));
        Assert.Equal("dnet-chips-icon my-avatar", r.Find("#c .dnet-chips-icon-wrapper.dnet-m-r-5 span").GetAttribute("class"));
        Assert.Equal("--_icon-scale:1em;background-size:1em", r.Find("#c .dnet-m-r-5 span").GetAttribute("style"));

        selected.Value = true;
        Assert.Equal("true", chip.GetAttribute("aria-pressed"));
        Assert.Equal("background-color:blue;", chip.GetAttribute("style"));
    }

    [Theory]
    [InlineData(ChipSize.Large, "lg")]
    [InlineData(ChipSize.Medium, "md")]
    [InlineData(ChipSize.Small, "sm")]
    [InlineData(ChipSize.ExtraSmall, "xs")]
    public void Sizes_map_to_Dnet_classes(ChipSize size, string expected) => Assert.Equal(expected, DnetChip.SizeClass(size));
}
