using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Virtualize;
using NetWasm.UI;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Examples;

public sealed class VirtualizeExample : Component
{
    // <snippet name="virtualize">
    protected override Node Build()
    {
        var orders = Enumerable.Range(1, 10_000).Select(i => $"Order {i:D5}").ToList();

        // Only the rows in view, plus OverscanCount (15) on each side, are in the DOM; two spacers keep the scroll range.
        var list = new DnetVirtualize<string>
        {
            Items = orders,
            ItemSize = 40f,                                 // the first estimate; rendered rows are measured
            ItemContent = order => Div(Class("example-order"), order),   // one node per row
        };

        return Div(
            new DnetButton
            {
                Variant = DnetButtonVariant.Outlined,
                Attributes = [Id("example-jump")],
                OnClick = () => _ = list.ScrollToItemAsync(5_000),
                ChildContent = new Slot(() => Text("Go to order 05001")),
            },
            // The scroll container: the element that holds the list, with a height and overflow.
            Div(Id("example-orders"), Style("height: 320px; overflow-y: auto"), list.Render()));
    }
    // </snippet>
}
