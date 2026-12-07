using System;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/InputText — port of samples/Dnet.Shared/Pages/InputText.razor: three FormFieldTest forms over one person.</summary>
public sealed class InputTextPage : Component
{
    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var person = new SamplePerson
        {
            Name = "John", LastName = "Doe", Email = "john.doe@datalnet.com", Phone = "678 89 90 09", Age = 34,
            Company = "Datalnet", Balance = "90000", Address = "597 Frost Street, Brogan, Indiana, 8687", Birthday = DateTime.Now,
        };

        return Div(Class("container-fluid"), Style("padding-top: 10px;"),
            Div(Class("d-flex dnet-m-l-30 dnet-m-t-20"), Span(Class("dnet-m-r-10 dnet-app-comp-name"), s.T("InputText.FormsField"))),
            Div(Class("d-flex dnet-m-l-30 dnet-m-t-30"),
                Div(Style("margin-right:100px; width: 350px;"), new FormFieldTest { Person = person }),
                Div(Style("margin-right:100px; width: 350px;"), new FormFieldTest { Person = person }),
                Div(Style("width: 350px;"), new FormFieldTest { Person = person })));
    }
}
