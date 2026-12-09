using System;
using System.Collections.Generic;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Components.Chips;

/// <summary>
/// Groups <see cref="DnetChip"/>s and coordinates their selection: one chip at a time unless
/// <see cref="Multi"/>. Port of Dnet.Blazor's <c>DnetChipList</c>.
/// </summary>
public sealed partial class DnetChipList
{
    internal static readonly Context<DnetChipList?> Current = new("DnetChipList", null);

    private readonly List<DnetChip> chips = new();
    private readonly List<DnetChip> selected = new();
    private int nextId;

    /// <summary>Raised with the selected chips after the user selects or deselects one.</summary>
    public Action<List<DnetChip>>? OnSelectionChange { get; set; }

    /// <summary>The chips.</summary>
    public Slot? ChildContent { get; set; }

    /// <summary>Whether several chips can be selected at once.</summary>
    public bool Multi { get; set; }

    /// <summary>The chips currently registered, in registration order.</summary>
    public IReadOnlyList<DnetChip> Chips => chips;

    partial void OnInit() => Provide(Current, this);

    internal int AddChip(DnetChip chip)
    {
        chips.Add(chip);
        SyncSelection(chip);
        return ++nextId;
    }

    internal void SyncSelection(DnetChip chip)
    {
        if (!chips.Contains(chip)) return;
        if (!chip.IsSelected())
        {
            selected.Remove(chip);
            return;
        }

        if (!Multi)
        {
            foreach (var other in selected.ToArray())
            {
                if (!ReferenceEquals(other, chip)) other.SelectThisChip(false);
            }

            selected.Clear();
        }

        if (!selected.Contains(chip)) selected.Add(chip);
    }

    internal void RemoveChip(DnetChip chip)
    {
        chips.Remove(chip);
        selected.Remove(chip);
    }

    /// <summary>Applies Dnet.Blazor's selection rules after <paramref name="chip"/> toggled.</summary>
    internal void ChipClicked(DnetChip chip)
    {
        if (!chips.Contains(chip)) return;

        if (!chip.IsSelected())
        {
            selected.Remove(chip);
        }
        else
        {
            if (!Multi)
            {
                foreach (var other in selected.ToArray())
                {
                    if (!ReferenceEquals(other, chip)) other.SelectThisChip(false);
                }

                selected.Clear();
            }

            if (!selected.Contains(chip)) selected.Add(chip);
        }

        OnSelectionChange?.Invoke(new List<DnetChip>(selected));
    }
}
