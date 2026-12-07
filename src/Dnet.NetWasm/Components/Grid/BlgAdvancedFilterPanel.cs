using System;
using System.Collections.Generic;
using System.Globalization;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Enums;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Models;
using Dnet.NetWasm.Components.Overlay.Infrastructure.Services;
using Dnet.NetWasm.Infrastructure.Models.SearchModels;
using Dnet.NetWasm.Infrastructure.Models.SearchModels.FilterModels;
using Dnet.NetWasm.Localization;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Grid;

/// <summary>
/// The advanced filter of a column: an operator and a value, and optionally a second condition joined with And/Or. Filter is
/// enabled while the filter is complete. Port of Dnet.Blazor's <c>BlgAdvancedFilterPanel</c>.
/// </summary>
/// <remarks>
/// The fields edit <see cref="FilterData"/> as Dnet.Blazor's bindings do. Dnet.Blazor wraps them in an <c>EditForm</c> with a data
/// annotations validator; the filter model has no validation attributes, so the port checks completeness only, as the panel's own
/// rule does. Dates display in the column's format and are stored as invariant <c>yyyy-MM-dd</c>.
/// </remarks>
public sealed partial class BlgAdvancedFilterPanel
{
    private const string ButtonSizeStyle =
        "--dnet-btn-height:var(--dnet-grid-filter-button-height, inherit);" +
        "--dnet-btn-padding:var(--dnet-grid-filter-button-padding, inherit);";

    private static readonly List<FilterChoice> TextOperators =
    [
        new((int)FilterOperator.None, "Grid.Operator.None"),
        new((int)FilterOperator.Equals, "Grid.Operator.Equals"),
        new((int)FilterOperator.NotEquals, "Grid.Operator.NotEquals"),
        new((int)FilterOperator.StartsWith, "Grid.Operator.StartsWith"),
        new((int)FilterOperator.EndsWith, "Grid.Operator.EndsWith"),
        new((int)FilterOperator.Contains, "Grid.Operator.Contains"),
        new((int)FilterOperator.NotContains, "Grid.Operator.NotContains"),
    ];

    private static readonly List<FilterChoice> ComparisonOperators =
    [
        new((int)FilterOperator.None, "Grid.Operator.None"),
        new((int)FilterOperator.Equals, "Grid.Operator.Equals"),
        new((int)FilterOperator.NotEquals, "Grid.Operator.NotEquals"),
        new((int)FilterOperator.GreaterThan, "Grid.Operator.GreaterThan"),
        new((int)FilterOperator.LessThan, "Grid.Operator.LessThan"),
    ];

    private static readonly List<FilterChoice> Conditions =
    [
        new((int)FilterCondition.None, "Grid.Operator.None"),
        new((int)FilterCondition.And, "Grid.Condition.And"),
        new((int)FilterCondition.Or, "Grid.Condition.Or"),
    ];

    private static readonly List<string> BooleanValues = ["true", "false"];

    private DnetLocalizer localizer = null!;
    private List<FilterChoice> operators = TextOperators;
    private Signal<int> operatorValue = null!;
    private Signal<int> additionalOperatorValue = null!;
    private Signal<int> conditionValue = null!;
    private Signal<string> value = null!;
    private Signal<string> additionalValue = null!;
    private Signal<int?> numberValue = null!;
    private Signal<int?> additionalNumberValue = null!;
    private Signal<string> dateValue = null!;
    private Signal<string> additionalDateValue = null!;
    private readonly Signal<int> version = new(0);

    /// <summary>The column's filter, edited in place.</summary>
    public AdvancedFilterModel FilterData { get; set; } = null!;

    /// <summary>The format used to display date values.</summary>
    public string? DateFormat { get; set; }

    /// <summary>The overlay that shows the panel (Dnet.Blazor's cascading <c>OverlayReferenceId</c>).</summary>
    public OverlayReference? Reference { get; set; }

    partial void OnInit()
    {
        localizer = DnetLocalization.Resolve();
        operators = FilterData.Type == CellDataType.Text ? TextOperators : ComparisonOperators;
        if (FilterData.Type == CellDataType.Boolean) FilterData.Operator = FilterOperator.Equals;
        operatorValue = new Signal<int>((int)FilterData.Operator);
        additionalOperatorValue = new Signal<int>((int)FilterData.AdditionalOperator);
        conditionValue = new Signal<int>((int)FilterData.Condition);
        value = new Signal<string>(FilterData.Value ?? "");
        additionalValue = new Signal<string>(FilterData.AdditionalValue ?? "");
        numberValue = new Signal<int?>(ParseNumber(FilterData.Value));
        additionalNumberValue = new Signal<int?>(ParseNumber(FilterData.AdditionalValue));
        dateValue = new Signal<string>(FormatDate(FilterData.Value) ?? "");
        additionalDateValue = new Signal<string>(FormatDate(FilterData.AdditionalValue) ?? "");
    }

    private sealed record FilterChoice(int Value, string Label);

    private string BooleanLabel(string item) => localizer[item == "true" ? "Grid.True" : "Grid.False"];

    private bool HasAdditionalCondition()
    {
        _ = version.Value;
        return FilterData.Condition != FilterCondition.None;
    }

    private string ResolvedDateFormat() =>
        !string.IsNullOrWhiteSpace(DateFormat) ? DateFormat! : !string.IsNullOrWhiteSpace(FilterData.DateFormat) ? FilterData.DateFormat! : "yyyy-MM-dd";

    private void Changed() => version.Value = version.Peek() + 1;

    private void OperatorChanged(int newValue)
    {
        FilterData.Operator = (FilterOperator)newValue;
        Changed();
    }

    private void AdditionalOperatorChanged(int newValue)
    {
        FilterData.AdditionalOperator = (FilterOperator)newValue;
        Changed();
    }

    private void ConditionChanged(int newValue)
    {
        FilterData.Condition = (FilterCondition)newValue;
        Changed();
    }

    private void ValueChanged(string newValue)
    {
        FilterData.Value = newValue;
        Changed();
    }

    private void AdditionalValueChanged(string newValue)
    {
        FilterData.AdditionalValue = newValue;
        Changed();
    }

    private void NumberChanged(int? newValue)
    {
        FilterData.Value = newValue?.ToString(CultureInfo.InvariantCulture);
        Changed();
    }

    private void AdditionalNumberChanged(int? newValue)
    {
        FilterData.AdditionalValue = newValue?.ToString(CultureInfo.InvariantCulture);
        Changed();
    }

    private void DateChanged(string newValue)
    {
        FilterData.Value = NormalizeDate(newValue);
        Changed();
    }

    private void AdditionalDateChanged(string newValue)
    {
        FilterData.AdditionalValue = NormalizeDate(newValue);
        Changed();
    }

    private bool TryParseFilterDate(string? text, out DateTime date)
    {
        // Dnet.Blazor parses the column's format with the current culture first; the port parses invariantly (B-01).
        return DateTime.TryParseExact(text, ResolvedDateFormat(), CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
            || DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    private string? FormatDate(string? text) => TryParseFilterDate(text, out var date) ? localizer.Culture.FormatDate(date, ResolvedDateFormat()) : text;

    // The picker displays the column's format; the filtering engine reads invariant dates.
    private string? NormalizeDate(string? text) => TryParseFilterDate(text, out var date) ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : text;

    private static int? ParseNumber(string? text) => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ? result : null;

    private bool HasValue(string? text) => FilterData.Type switch
    {
        CellDataType.Number => ParseNumber(text).HasValue,
        CellDataType.Boolean => bool.TryParse(text, out _),
        CellDataType.Date => TryParseFilterDate(text, out _),
        _ => !string.IsNullOrWhiteSpace(text),
    };

    private bool FormInvalid()
    {
        _ = version.Value;
        var hasPrimary = FilterData.Operator != FilterOperator.None && HasValue(FilterData.Value);
        var hasAdditional = FilterData.Type == CellDataType.Boolean || FilterData.Condition == FilterCondition.None
            || (FilterData.AdditionalOperator != FilterOperator.None && HasValue(FilterData.AdditionalValue));
        return !hasPrimary || !hasAdditional;
    }

    private void HandleValidSubmit()
    {
        if (FormInvalid()) return;
        if (FilterData.Type == CellDataType.Date)
        {
            FilterData.Value = NormalizeDate(FilterData.Value);
            if (FilterData.Condition != FilterCondition.None) FilterData.AdditionalValue = NormalizeDate(FilterData.AdditionalValue);
        }

        Reference?.Detach(new OverlayResult { CloseReason = CloseReason.Ok, ComponentData = FilterData, OverlayReferenceId = Reference.GetOverlayReferenceId() });
    }

    private void OnReset() =>
        Reference?.Detach(new OverlayResult { CloseReason = CloseReason.Cancel, ComponentData = true, OverlayReferenceId = Reference.GetOverlayReferenceId() });
}
