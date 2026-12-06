using Dnet.NetWasm.UnitTests.Templates;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

/// <summary>Dnet components used as tags from an app's <c>.nwui</c> template (ADR-0010, compatibility.md).</summary>
public class ConsumerTemplateTests
{
    [Fact]
    public void Non_generic_components_work_as_tags_with_slots_bindings_and_typed_attributes()
    {
        var page = new ConsumerForm();
        using var r = TestRenderer.Render(page, new Services().AddDnet());

        Assert.Equal("Name", r.Find(".dnet-form-field-plain-label").Text);
        Assert.Single(r.FindAll(".dnet-floating-label--required"));
        Assert.Equal("Your name", r.Find(".dnet-hint .hint").Text);
        var input = r.Find("#consumer-name");
        Assert.Equal("Ada", input.Value);
        Assert.Equal("mat-input-element valid", input.GetAttribute("class"));
        Assert.Contains("dnet-form-field-label-raised", r.Find(".dnet-form-field-plain-wrapper").GetAttribute("class"));

        r.Input(input, "Grace");
        Scheduler.Flush();
        Assert.Equal("Grace", page.Name.Value);

        r.Dispatch(r.Find("#consumer-accept"), new DomEvent("change", isChecked: true));
        Scheduler.Flush();
        Assert.True(page.Accepted.Value);
        Assert.Contains("dnet-checkbox-checked", r.Find(".dnet-checkbox").GetAttribute("class"));

        Assert.Equal("dnet-chip dnet-standard-chip dnet-chip-with-trailing-icon dnet-chip-size-lg", r.Find("#chip-design").GetAttribute("class"));
        var save = r.Find("button.save");
        Assert.Equal("dnet-button dnet-button-size-small dnet-button-variant-outlined save", save.GetAttribute("class"));
        r.Click(save);
        Scheduler.Flush();
        Assert.Equal("1", r.Find(".saved").Text);
    }
}
