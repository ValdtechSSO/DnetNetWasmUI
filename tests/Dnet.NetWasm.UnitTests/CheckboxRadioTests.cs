using Dnet.NetWasm.Components.Checkbox;
using Dnet.NetWasm.Components.RadioButton;

namespace Dnet.NetWasm.UnitTests;

public class CheckboxRadioTests
{
    [Fact]
    public void Checkbox_renders_the_Dnet_structure_and_binds()
    {
        var value = new Signal<bool>(false);
        var changes = new List<bool>();
        using var r = TestRenderer.Render(new DnetInputCheckbox
        {
            Value = value,
            ValueChanged = changes.Add,
            ChildContent = new Slot(() => Text("Acepto")),
            Attributes = [Id("cb"), Class("mine"), Attr("name", "terms")],
        });

        var root = r.Find("div.dnet-checkbox");
        Assert.Equal("dnet-checkbox dnet-accent", root.GetAttribute("class"));
        Assert.Equal("dnet-checkbox-layout text-after", r.Find("label").GetAttribute("class"));
        var input = r.Find("#cb");
        Assert.Equal("checkbox", input.GetAttribute("type"));
        Assert.Equal("mine dnet-checkbox-input cdk-visually-hidden", input.GetAttribute("class"));
        Assert.Equal("terms", input.GetAttribute("name"));
        Assert.Single(r.FindAll(".dnet-checkbox-background svg.dnet-checkbox-checkmark path.dnet-checkbox-checkmark-path"));
        Assert.Equal("Acepto", r.Find(".dnet-checkbox-label").Text);

        r.Dispatch(input, new DomEvent("change", isChecked: true));
        Assert.True(value.Value);
        Assert.Equal([true], changes);
        Assert.Equal("dnet-checkbox dnet-accent dnet-checkbox-checked", root.GetAttribute("class"));

        value.Value = false;   // programmatic
        Assert.Equal(false, input.GetProperty("checked"));
        Assert.Equal([true], changes);
    }

    [Fact]
    public void Checkbox_without_label_disabled_and_text_before()
    {
        using var r = TestRenderer.Render(new DnetInputCheckbox { DefaultValue = true, Disabled = true, TextPlacedBefore = true });
        Assert.Equal("dnet-checkbox dnet-accent dnet-checkbox-no-label dnet-checkbox-checked dnet-checkbox-disabled", r.Find("div").GetAttribute("class"));
        Assert.True(r.Find("input").HasAttribute("disabled"));
        Assert.Equal("dnet-checkbox-layout text-before", r.Find("label").GetAttribute("class"));
    }

    private static DnetInputRadioGroup<string> Group(Signal<string?> value, Action<string?>? changed = null, string? name = null) => new()
    {
        Value = value,
        ValueChanged = changed,
        Name = name,
        ChildContent = new Slot(() => Spread(
            new DnetInputRadioButton<string> { Value = "a", Attributes = [Id("ra"), Class("ignored")], ChildContent = new Slot(() => Text("A")) },
            new DnetInputRadioButton<string> { Value = "b", Attributes = [Id("rb")], ChildContent = new Slot(() => Text("B")) },
            new DnetInputRadioButton<string> { Value = "c", Disabled = true, TextPlacedBefore = true, Attributes = [Id("rc")] })),
    };

    [Fact]
    public void Radios_share_a_name_and_follow_the_group_value()
    {
        var value = new Signal<string?>("b");
        var changes = new List<string?>();
        using var r = TestRenderer.Render(Group(value, changes.Add));

        var a = r.Find("#ra");
        Assert.Equal("radio", a.GetAttribute("type"));
        Assert.Equal("dnet-radio-input cdk-visually-hidden", a.GetAttribute("class"));
        Assert.Equal("a", a.Value);
        Assert.Equal(a.GetAttribute("name"), r.Find("#rb").GetAttribute("name"));
        Assert.Equal(true, r.Find("#rb").GetProperty("checked"));
        Assert.Equal("dnet-radio-button dnet-accent dnet-radio-checked", r.FindAll("div.dnet-radio-button")[1].GetAttribute("class"));
        Assert.Equal("dnet-radio-button dnet-accent dnet-radio-no-label dnet-radio-disabled", r.FindAll("div.dnet-radio-button")[2].GetAttribute("class"));
        Assert.Equal("dnet-radio-label text-before", r.FindAll("label")[2].GetAttribute("class"));
        Assert.Single(r.FindAll("div.dnet-radio-button")[0].FindAll(".dnet-ripple.dnet-radio-ripple .dnet-radio-persistent-ripple"));

        r.Change(a, "a");
        Assert.Equal("a", value.Value);
        Assert.Equal(["a"], changes);
        Assert.Contains("dnet-radio-checked", r.FindAll("div.dnet-radio-button")[0].GetAttribute("class"));
        Assert.DoesNotContain("dnet-radio-checked", r.FindAll("div.dnet-radio-button")[1].GetAttribute("class"));

        value.Value = "b";
        Assert.Equal(["a"], changes);
    }

    [Fact]
    public void Named_groups_and_a_missing_group()
    {
        using (var r = TestRenderer.Render(Group(new Signal<string?>(null), name: "plan")))
        {
            Assert.All(r.FindAll("input"), i => Assert.Equal("plan", i.GetAttribute("name")));
            Assert.All(r.FindAll("div.dnet-radio-button"), d => Assert.DoesNotContain("dnet-radio-checked", d.GetAttribute("class")));
        }

        Assert.ThrowsAny<InvalidOperationException>(() => TestRenderer.Render(new DnetInputRadioButton<int> { Value = 1 }).Dispose());
    }
}
