using NetWasm.UI;
using NetWasm.UI.Routing;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/ — port of samples/Dnet.Shared/Pages/Index.razor: an empty block that sends the browser to /BlGrid after rendering.</summary>
public sealed class HomePage : Component
{
    protected override Node Build()
    {
        OnMount(() => Router.Current?.Navigate("/BlGrid", false));
        return Div(Class("dnet-m-l-40 dnet-m-t-40"));
    }
}
