using System.Collections.Generic;
using System.Globalization;
using Dnet.NetWasm.Components.Form;
using Dnet.NetWasm.Components.Select;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Forms;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/Select — port of samples/Dnet.Shared/Pages/Select.razor: dependent selects, and a name shown for a numeric id.</summary>
public sealed class SelectPage : Component
{
    private sealed record ApiResourceDto(int ApiResourceId, string Name);

    private sealed record ApiResourceObjectDto(int ApiResourceObjectId, string Name, int ApiResourceId);

    private static readonly List<ApiResourceDto> ApiResources = [new(1, "APi_1"), new(2, "APi_2")];

    private static readonly List<ApiResourceObjectDto> AllResourceObjects =
    [
        new(1, "ApiResourceObject1_1", 1), new(2, "ApiResourceObject1_2", 1),
        new(3, "ApiResourceObject2_1", 2), new(4, "ApiResourceObject2_2", 2),
    ];

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        // ResourceSelection: [Required] ApiResourceName, [Required] ResourceType. NumericResourceSelection:
        // [Range(1, int.MaxValue, ErrorMessage = "Choose an API resource.")] ApiResourceId.
        var right = new global::NetWasm.UI.Forms.Form();
        var apiResourceName = right.Field(string.Empty, DnetValidators.Required<string>("ApiResourceName"));
        var resourceType = right.Field(string.Empty, DnetValidators.Required<string>("ResourceType"));
        var numeric = new global::NetWasm.UI.Forms.Form();
        var apiResourceId = numeric.Field(0, DnetValidators.Range(1, int.MaxValue, "ApiResourceId", "Choose an API resource."));
        int? apiResourceObjectId = null;
        DnetSelect<ApiResourceObjectDto, string> objectSelect = null!;

        static string SelectionLabel(string? value) => string.IsNullOrWhiteSpace(value) ? "Not selected" : value!;

        string NumericResourceName()
        {
            foreach (var resource in ApiResources)
            {
                if (resource.ApiResourceId == apiResourceId.Value) return resource.Name;
            }

            return "No resource selected";
        }

        void ApiResourceItemSelected(ApiResourceDto item)
        {
            apiResourceObjectId = null;
            var objects = new List<ApiResourceObjectDto>();
            foreach (var resource in AllResourceObjects)
            {
                if (resource.ApiResourceId == item.ApiResourceId) objects.Add(resource);
            }

            Scheduler.Batch(() =>
            {
                apiResourceName.Value = item.Name;
                resourceType.Value = string.Empty;
                objectSelect.RefreshData(objects);
            });
        }

        DnetFormField Field(string labelKey, Component select, FormField field) => new()
        {
            Label = new(() => s[labelKey]), IsRequired = true,
            ChildContent = new Slot(() => select.Render()),
            ErrorContent = new Slot(() => SampleValidation.Message(s, field)),
        };

        return new DemoPage
        {
            Id = "demo-select",
            Title = () => s["Select.Select"],
            Category = () => s["SlideToggle.SelectionControls"],
            Description = () => s["Select.ChooseFromAFocusedListOfOptionsConnect"],
            Badge = () => s["Select.TypedSelections"],
            ChildContent = new Slot(() => Div(Class("demo-grid"),
                new DemoCard
                {
                    Id = "select-dependent", Title = () => s["Select.ConnectedSelections"], Description = () => s["Select.ChooseAnAPIResourceFirstThenSelectOne"],
                    ChildContent = new Slot(() => Html.Form(OnSubmit(_ => { }),
                        Div(Class("demo-stack"),
                            Field("Select.APIResource", new DnetSelect<ApiResourceDto, string>
                            {
                                Field = apiResourceName, Items = ApiResources, DisplayValueConverter = value => value.Name, ValueConverter = value => value.Name,
                                OnItemSelected = ApiResourceItemSelected, PlaceHolder = new(() => s["Select.SelectAResource"]),
                            }, apiResourceName),
                            Field("Select.ResourceType", objectSelect = new DnetSelect<ApiResourceObjectDto, string>
                            {
                                Field = resourceType, Items = new List<ApiResourceObjectDto>(), DisplayValueConverter = value => value.Name, ValueConverter = value => value.Name,
                                OnItemSelected = item => apiResourceObjectId = item.ApiResourceObjectId, PlaceHolder = new(() => s["Select.SelectAResourceType"]),
                            }, resourceType),
                            P(Class("demo-muted"), s.T("Select.ChangingTheResourceClearsThePreviousResourceType"))))),
                    Footer = new Slot(() => Span(Class("demo-value"), Attr("role", "status"),
                        Text(() => s.Format("Common.Resource0Type1", s.Text(SelectionLabel(apiResourceName.Value)), s.Text(SelectionLabel(resourceType.Value)))))),
                },
                new DemoCard
                {
                    Id = "select-numeric", Title = () => s["Select.DisplayANameStoreAnID"], Description = () => s["Select.ShowTheSameReadableOptionsWhileBindingAn"],
                    ChildContent = new Slot(() => Html.Form(OnSubmit(_ => { }),
                        Div(Class("demo-stack"),
                            Field("Select.APIResource", new DnetSelect<ApiResourceDto, int>
                            {
                                Field = apiResourceId, Items = ApiResources, DisplayValueConverter = value => value.Name, ValueConverter = value => value.ApiResourceId,
                                PlaceHolder = new(() => s["Select.SelectAResource"]),
                            }, apiResourceId),
                            Div(Class("demo-preview"),
                                Span(Class("demo-info"), s.T("Select.SelectedResource")),
                                P(Class("demo-value"), Text(() => s.Display(NumericResourceName()))),
                                Span(Class("demo-muted"), s.T("Select.TheFormValueIsTheNumericIdentifierRather")))))),
                    Footer = new Slot(() => Span(Class("demo-value"), Attr("role", "status"),
                        Text(() => s.Format("Common.ResourceID0", s.Display(apiResourceId.Value == 0 ? "Not selected" : apiResourceId.Value.ToString(CultureInfo.InvariantCulture)))))),
                },
                new DemoCard
                {
                    Title = () => s["Select.AFocusedChoice"], Description = () => s["Select.UseASelectWhenPeopleNeedOneValue"],
                    ChildContent = new Slot(() => Ul(Class("demo-bullets"),
                        Li(s.T("Select.OpenAFieldToBrowseItsAvailableOptions")),
                        Li(s.T("Select.UseTheArrowKeysToMoveEnterTo")),
                        Li(s.T("Select.DependentOptionsAreRefreshedWhenTheParentSelection")))),
                })),
        }.Render();
    }
}
