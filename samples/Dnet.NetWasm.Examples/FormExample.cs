using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.Select;
using NetWasm.UI;
using NetWasm.UI.Forms;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Examples;

public sealed class FormExample : Component
{
    private sealed record Team(int Id, string Name);

    private static readonly List<Team> Teams = [new(1, "Design"), new(2, "Engineering"), new(3, "Support")];

    protected override Node Build()
    {
        // <snippet name="form">
        // Fields are NetWasm.UI form fields; the rules are explicit validators with Dnet.Blazor's DataAnnotations messages.
        var form = new Form();
        var name = form.Field("", DnetValidators.Required<string>("Name"));
        var email = form.Field("", DnetValidators.Required<string>("Email"), DnetValidators.EmailAddress("Email"));
        var team = form.Field(0);
        var saved = new Signal<string>("");

        // As in Dnet.Blazor, the form field's own error area appears once the user changes the value; the message below it also
        // shows the errors a submit finds (ShownError: touched or submitted).
        Node TextInput(string label, Field<string> field, string id) => Div(
            new DnetFormField
            {
                Label = label, IsRequired = true, UseClearButton = true,
                ChildContent = new Slot(() => new DnetInputText { Field = field, Attributes = [Id(id)] }.Render()),
            },
            Span(Class("example-error"), Attr("aria-live", "polite"), Text(() => field.ShownError ?? "")));

        return Html.Form(Attr("novalidate", "true"),
            OnSubmit(_ => form.Submit(() => saved.Value = $"Saved {name.Value} <{email.Value}> in team {team.Value}")),
            TextInput("Name", name, "example-name"),
            TextInput("Email", email, "example-email"),
            new DnetFormField
            {
                Label = "Team",
                ChildContent = new Slot(() => new DnetSelect<Team, int>
                {
                    Field = team, Items = Teams, ValueConverter = t => t.Id, DisplayValueConverter = t => t.Name,
                }.Render()),
            },
            new DnetButton { ButtonType = "submit", Attributes = [Id("example-save")], ChildContent = new Slot(() => Text("Save")) },
            P(Id("example-saved"), Attr("role", "status"), Text(() => saved.Value)));
        // </snippet>
    }
}
