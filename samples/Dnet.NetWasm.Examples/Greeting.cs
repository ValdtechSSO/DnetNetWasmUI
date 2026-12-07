using NetWasm.UI;
using NetWasm.UI.Reactive;

namespace Dnet.NetWasm.Examples;

// <snippet name="greeting-code">
/// <summary>A .nwui template (Greeting.nwui) with its code-behind: the props, the state and the handlers the template calls.</summary>
public sealed partial class Greeting
{
    private readonly Signal<int> waves = new(0);

    /// <summary>Who to greet. A Prop, so the parent can pass a value or a getter.</summary>
    public Prop<string> Name { get; set; } = "world";

    private void Wave() => waves.Value++;
}
// </snippet>

public sealed class GreetingExample : Component
{
    protected override Node Build() => new Greeting { Name = "Dnet" }.Render();
}
