using System.Runtime.InteropServices.JavaScript;
using Dnet.NetWasm;
using Dnet.NetWasm.Components.Button;
using NetWasm.UI;
using NetWasm.UI.Browser;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Minimal;

public static partial class Program
{
    public static void Main()
    {
    }

    [JSExport("start")]
    public static void Start() => BrowserApp.Start(new App(), new Services().AddDnet(), "#app");
}

/// <summary>One Dnet button and a counter: the smallest useful Dnet.NetWasm app.</summary>
public sealed class App : Component
{
    protected override Node Build()
    {
        var clicks = new Signal<int>(0);
        return Main(
            new DnetButton { Attributes = [Id("minimal-button")], OnClick = () => clicks.Value++, ChildContent = new Slot(() => Text("Pulsa")) },
            P(Id("minimal-count"), Text(clicks)));
    }
}
