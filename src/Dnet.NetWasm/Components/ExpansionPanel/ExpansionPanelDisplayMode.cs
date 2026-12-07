namespace Dnet.NetWasm.Components.ExpansionPanel;

/// <summary>How the panels of a <see cref="DnetExpansionPanel"/> are laid out.</summary>
public enum ExpansionPanelDisplayMode
{
    /// <summary>Panels stay joined.</summary>
    Flat = 1,
    /// <summary>An expanded panel separates from its neighbours.</summary>
    Spacing = 2,
}
