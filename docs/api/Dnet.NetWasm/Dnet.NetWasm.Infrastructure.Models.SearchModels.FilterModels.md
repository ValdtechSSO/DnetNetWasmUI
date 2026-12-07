# Dnet.NetWasm.Infrastructure.Models.SearchModels.FilterModels

Assembly `Dnet.NetWasm`. [Index](../README.md)

## AdvancedFilterModel

```csharp
public class AdvancedFilterModel
```

A filter on a column.

- `public AdvancedFilterModel()`
- `public FilterOperator AdditionalOperator { get; set; }`: Second operator.
- `public string AdditionalValue { get; set; }`: Second value (ranges).
- `public string Column { get; set; }`: Column.
- `public FilterCondition Condition { get; set; }`: Condition between the two operators.
- `public string DateFormat { get; set; }`: Date format.
- `public FilterCondition FilterLinkCondition { get; set; }`: How this filter joins the previous one.
- `public FilterOperator Operator { get; set; }`: Operator.
- `public CellDataType Type { get; set; }`: Data type.
- `public string Value { get; set; }`: Value.

## FilterCondition

```csharp
public enum FilterCondition
```

How filters combine.

- `And = 1`: And.
- `None = 0`: None.
- `Or = 2`: Or.

## FilterOperator

```csharp
public enum FilterOperator
```

Filter operator.

- `Contains = 5`: Contains.
- `EndsWith = 4`: Ends with.
- `Equals = 1`: Equals.
- `GreaterThan = 7`: Greater than.
- `GreaterThanOrEqual = 10`: Greater than or equal.
- `LessThan = 8`: Less than.
- `LessThanOrEqual = 11`: Less than or equal.
- `None = 0`: None.
- `NotContains = 6`: Does not contain.
- `NotEquals = 2`: Not equals.
- `Range = 9`: Range.
- `StartsWith = 3`: Starts with.
