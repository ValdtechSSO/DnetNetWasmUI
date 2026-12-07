namespace Dnet.NetWasm.Components.Tabs.Infrastructure.Models;

/// <summary>The data of <see cref="DnetTabGroup.OnTabClicked"/> (the spelling is Dnet.Blazor's).</summary>
public sealed class TabClikedEventData
{
    /// <summary>The id of the tab the user selected.</summary>
    public int TabId { get; set; }
}
