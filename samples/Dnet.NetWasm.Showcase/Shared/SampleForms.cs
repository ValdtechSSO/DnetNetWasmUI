using System;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Showcase.Localization;
using NetWasm.UI;
using NetWasm.UI.Forms;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Shared;

/// <summary>The sample's Person entity (samples/Dnet.Shared/Infrastructure/Entities/Person.cs), the fields the demos use.</summary>
public sealed class SamplePerson
{
    public string Name { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public int? Age { get; set; }
    public string Company { get; set; } = string.Empty;
    public string Balance { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public DateTime Birthday { get; set; }

    // The other fields of person_500.json, which the grid demos show.
    public string PersonId { get; set; } = string.Empty;
    public int? Index { get; set; }
    public bool IsActive { get; set; }
    public string Picture { get; set; } = string.Empty;
    public string EyeColor { get; set; } = string.Empty;
    public string Gender { get; set; } = string.Empty;
    public string Registered { get; set; } = string.Empty;
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }
    public string Greeting { get; set; } = string.Empty;
    public string FavoriteFruit { get; set; } = string.Empty;
    public double? Sales { get; set; }

    // Extra typed fields used by the 1M-row and 120 FPS showcase demos so they share BlgGrid<SamplePerson>
    // without monomorphizing additional generic BlgGrid<T> instances in the AOT Wasm module.
    internal double MetricA;
    internal double MetricB;
    internal double MetricC;
    internal double MetricD;
    internal double MetricE;
    internal double MetricF;
    internal long LongMetric;
    internal int IntMetricA;
    internal int IntMetricB;
    internal int IntMetricC;
    internal int IntMetricD;

    // The model's DataAnnotations, as explicit rules ([Required], [Range], [RegularExpression]).
    internal const string EmailPattern = @"^[a-zA-Z0-9+_.-]+@[a-zA-Z0-9.-]+\.[a-zA-Z0-9.-]+$";

    // The fields showcase.mjs writes: name, company, address, eye colour, email, active, then the grid's.
    internal SamplePerson Copy() => (SamplePerson)MemberwiseClone();

    internal static SamplePerson Parse(string[] f) => new()
    {
        Name = f[0], Company = f[1], Address = f[2], EyeColor = f[3], Email = f[4], IsActive = f[5] == "1",
        PersonId = Field(f, 6), Index = Int(Field(f, 7)), Balance = Field(f, 8), Picture = Field(f, 9), Age = Int(Field(f, 10)),
        Gender = Field(f, 11), Phone = Field(f, 12), Registered = Field(f, 13), Latitude = Dec(Field(f, 14)), Longitude = Dec(Field(f, 15)),
        Greeting = Field(f, 16), FavoriteFruit = Field(f, 17),
    };

    private static string Field(string[] f, int index) => index < f.Length ? f[index] : string.Empty;

    private static int? Int(string text) => int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : null;

    private static decimal? Dec(string text) => decimal.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : null;
}

/// <summary>Port of the sample's SampleValidationMessage: the field's message, translated by the sample catalog.</summary>
internal static class SampleValidation
{
    internal static Content Message(SampleLocalizer s, FormField field) =>
        When(() => field.Error is not null, () => Div(Class("validation-message"), Text(() => s.Text(field.Error ?? string.Empty))));
}

/// <summary>
/// Port of samples/Dnet.Shared/Shared/CustomComponents/FormFieldTest.razor: one EditForm over the shared Person
/// (here a NetWasm.UI form whose fields start from the person and write back to it).
/// </summary>
public sealed class FormFieldTest : Component
{
    public SamplePerson Person { get; set; } = new();

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var person = Person;
        var form = new global::NetWasm.UI.Forms.Form();
        var name = form.Field(person.Name, DnetValidators.Required<string>("Name"));
        var lastName = form.Field(person.LastName, DnetValidators.Required<string>("LastName"));
        var email = form.Field(person.Email, DnetValidators.Required<string>("Email"),
            DnetValidators.RegularExpression(SamplePerson.EmailPattern, "Email", "Introduzca un email valido."));
        var phone = form.Field(person.Phone);
        var age = form.Field(person.Age, DnetValidators.NullableRange(0, 50, "Age", "La edad debe estar entre 0 y 50."));
        var company = form.Field(person.Company);
        var balance = form.Field(person.Balance);
        var birthday = form.Field(person.Birthday);
        var address = form.Field(person.Address, DnetValidators.Required<string>("Address"));
        var aheadTypeResult = new Signal<string?>(null);

        DnetFormField Field(string labelKey, Component input, Slot? hint = null, Slot? suffix = null, Slot? error = null) => new()
        {
            Label = new(() => s[labelKey]), UseClearButton = true, IsRequired = true,
            ChildContent = new Slot(() => input.Render()), HintContent = hint, SufixContent = suffix, ErrorContent = error,
        };

        // The sample passes type="text" to every input; the components write their own type after it.
        static Content[] TypeText() => [Attr("type", "text")];

        return Div(Class("d-flex flex-column justify-content-between"), Style("height: 100%"),
            Div(
                Html.Form(Style("display: flex;flex-direction:column"), OnSubmit(_ => { }),
                    Field("Forms.Email", new DnetInputText
                    {
                        Field = name, PlaceHolder = new(() => s["FormFieldTest.ExJohn"]), ValueChanged = v => person.Name = v,
                        Attributes = [Attr("type", "text"), Attr("isrequired", "true")],
                    }, hint: s.TS("FormFieldTest.RequiredField"), error: new Slot(() => SampleValidation.Message(s, name))),
                    Field("Forms.Email", new DnetInputText
                    {
                        Field = lastName, PlaceHolder = new(() => s["FormFieldTest.DnetTypeAhead"]), ValueChanged = v => person.LastName = v,
                        OnStopTyping = value => aheadTypeResult.Value = value, Attributes = TypeText(),
                    }, hint: new Slot(() => Text(() => s.Format("Common.OnStopTyping0", aheadTypeResult.Value)))),
                    Field("Forms.Email", new DnetInputText
                    {
                        Field = email, PlaceHolder = "Ex. john.doe@mycompany.com", ValueChanged = v => person.Email = v, Attributes = TypeText(),
                    }),
                    Div(Class("dnet-m-b-10"), Style("width:100%"),
                        Field("Forms.Email", new DnetInputText
                        {
                            Field = phone, PlaceHolder = new(() => s["FormFieldTest.Ex34678897765"]), ValueChanged = v => person.Phone = v, Attributes = TypeText(),
                        }, hint: s.TS("FormFieldTest.YouCanAddTheCountryPrefix"),
                        suffix: new Slot(() => Div(Class("dnet-app-icon-wrapper"), Span(Class("dnet-app-icon dnet-app-formfield-headphones")))))),
                    Field("Forms.Email", new DnetInputNumber<int?>
                    {
                        Field = age, PlaceHolder = new(() => s["FormFieldTest.ExPizza"]), ValueChanged = v => person.Age = v, Attributes = TypeText(),
                    }),
                    Field("Forms.Email", new DnetInputText
                    {
                        Field = company, PlaceHolder = new(() => s["FormFieldTest.ExMyCompany"]), Disabled = true, Attributes = TypeText(),
                    }),
                    Field("Forms.Email", new DnetInputText
                    {
                        Field = balance, PlaceHolder = new(() => s["FormFieldTest.ExCurrentBalance"]), ValueChanged = v => person.Balance = v, Attributes = TypeText(),
                    }, suffix: new Slot(() => Text("€"))),
                    Field("Forms.Birthday", new DnetInputDate<DateTime>
                    {
                        Field = birthday, PlaceHolder = new(() => s["FormFieldTest.Ex2021106"]), ValueChanged = v => person.Birthday = v,
                    }),
                    Field("Forms.Email", new DnetInputTextArea
                    {
                        Field = address, PlaceHolder = new(() => s["FormFieldTest.Ex4thStreetCP11901"]), Label = "Address", ValueChanged = v => person.Address = v,
                        Attributes = [Attr("type", "text"), Attr("rows", "5")],
                    }))));
    }
}
