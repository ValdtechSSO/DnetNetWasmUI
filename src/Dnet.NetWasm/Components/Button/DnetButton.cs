using System;
using Dnet.NetWasm.Infrastructure;
using NetWasm.UI;

namespace Dnet.NetWasm.Components.Button;

/// <summary>
/// An action button: Filled (primary) or Outlined (secondary), in three sizes, with an optional leading
/// icon. Port of Dnet.Blazor's <c>DnetButton</c>: same markup, classes and tokens.
/// </summary>
/// <remarks>
/// Caller attributes (<c>class</c>, <c>disabled</c>, <c>aria-*</c>, <c>id</c>, DOM events) land on the
/// <c>&lt;button&gt;</c>; a caller <c>type</c> is ignored in favour of <see cref="ButtonType"/>, as in Dnet.Blazor.
/// </remarks>
public sealed partial class DnetButton
{
    /// <summary>
    /// Adds the <c>dnet-button-initial-focus</c> class. Like Dnet.Blazor 6.2.1 it does not move focus
    /// (see docs/migration/compatibility.md).
    /// </summary>
    public Prop<bool> InitialFocus { get; set; } = false;

    /// <summary>The button size. Medium is 40px high; Small is 32px and Large is 56px.</summary>
    public Prop<DnetButtonSize> Size { get; set; } = DnetButtonSize.Medium;

    /// <summary>The action style. Filled is the primary default; Outlined is a secondary action.</summary>
    public Prop<DnetButtonVariant> Variant { get; set; } = DnetButtonVariant.Filled;

    /// <summary>A decorative leading icon, sized and spaced according to <see cref="Size"/>.</summary>
    public Slot? IconContent { get; set; }

    /// <summary>Raised when the user clicks the button.</summary>
    public Action? OnClick { get; set; }

    /// <summary>The HTML button type.</summary>
    public Prop<string> ButtonType { get; set; } = "button";

    /// <summary>The button label.</summary>
    public Slot? ChildContent { get; set; }

    private void Click() => OnClick?.Invoke();

    private string CssClass() => DnetClasses.Join(
        "dnet-button",
        "dnet-button-size-" + SizeName(Size.Value),
        "dnet-button-variant-" + VariantName(Variant.Value),
        DnetClasses.When(InitialFocus.Value, "dnet-button-initial-focus"));

    internal static string SizeName(DnetButtonSize size) => size switch
    {
        DnetButtonSize.Small => "small",
        DnetButtonSize.Medium => "medium",
        DnetButtonSize.Large => "large",
        _ => throw new ArgumentOutOfRangeException(nameof(size), size, "Unknown button size."),
    };

    internal static string VariantName(DnetButtonVariant variant) => variant switch
    {
        DnetButtonVariant.Filled => "filled",
        DnetButtonVariant.Outlined => "outlined",
        _ => throw new ArgumentOutOfRangeException(nameof(variant), variant, "Unknown button variant."),
    };
}
