using Dnet.NetWasm.Components.Badge;
using Dnet.NetWasm.Components.Button;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Examples;

// <snippet name="counter-csharp">
public sealed class CounterExample : Component
{
    protected override Node Build()
    {
        var clicks = new Signal<int>(0);
        return Section(
            new DnetBadge
            {
                Content = new(() => clicks.Value),          // a getter: the badge follows the signal
                Hidden = new(() => clicks.Value == 0),
                ChildContent = new Slot(() => H2("Orders")),
            },
            new DnetButton
            {
                Variant = DnetButtonVariant.Outlined,
                Attributes = [Id("example-add")],          // caller attributes land on the <button>
                OnClick = () => clicks.Value++,
                ChildContent = new Slot(() => Text("Add an order")),
            },
            P(Id("example-count"), Text(() => clicks.Value + " orders")));
    }
}
// </snippet>
