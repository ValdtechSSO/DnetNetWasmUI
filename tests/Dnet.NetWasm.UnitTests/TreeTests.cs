using Dnet.NetWasm.Components.Tree;
using NetWasm.UI.Dom;

namespace Dnet.NetWasm.UnitTests;

/// <summary>Dnet.Blazor has no tree tests; these cases come from its source and the sample's /Tree page.</summary>
public class TreeTests
{
    private sealed class Food(string name, List<Food>? children = null)
    {
        public string Name { get; } = name;
        public List<Food>? Children { get; } = children;
    }

    private static List<Food> Catalog() =>
    [
        new("Fruit", [new("Apple"), new("Banana"), new("Berries")]),
        new("Vegetables", [new("Green", [new("Broccoli"), new("Spinach")]), new("Orange", [new("Pumpkins"), new("Carrots")])]),
        new("Nuts"),
    ];

    private static TestRenderer Render(Component tree) => TestRenderer.Render(tree, new Services().AddDnet());

    private static string[] Labels(TestRenderer r) => r.FindAll(".dnet-tree-content").Select(c => c.Text.Trim()).ToArray();

    [Fact]
    public void Roots_start_collapsed_and_the_chevron_and_arrows_expand_them()
    {
        bool? toggled = null;
        using var r = Render(new DnetTree<Food> { Nodes = new(Catalog()), DisplayValueConverter = food => food.Name, ChildNodes = food => food.Children });

        Assert.Equal("dnet-desktop-navigation-menu", r.Find("div").GetAttribute("class"));
        Assert.Equal("tree", r.Find("ul").GetAttribute("role"));
        Assert.Equal(["Fruit", "Vegetables", "Nuts"], Labels(r));
        var items = r.FindAll("[role=treeitem]");
        Assert.Equal("false", items[0].GetAttribute("aria-expanded"));
        Assert.Equal("false", items[0].GetAttribute("aria-selected"));
        Assert.False(items[2].HasAttribute("aria-expanded"));
        Assert.Single(items[2].FindAll(".dnet-tree-icon-dummy"));
        var toggle = items[0].Find(".dnet-tree-icon-wrapper");
        Assert.Equal("Expandir nodo", toggle.GetAttribute("aria-label"));
        Assert.Equal("dnet-tree-icon dnet-icon-node-close", toggle.Find("span").GetAttribute("class"));
        Assert.Equal("0", items[0].Find(".dnet-tree-content").GetAttribute("tabindex"));
        Assert.Empty(r.FindAll(".dnet-tree-node-outlet"));

        r.Click(toggle);
        Scheduler.Flush();
        Assert.Equal(["Fruit", "Apple", "Banana", "Berries", "Vegetables", "Nuts"], Labels(r));
        Assert.Equal("true", r.FindAll("[role=treeitem]")[0].GetAttribute("aria-expanded"));
        Assert.Equal("Contraer nodo", r.FindAll(".dnet-tree-icon-wrapper")[0].GetAttribute("aria-label"));
        Assert.Equal("dnet-tree-node-outlet open", r.Find(".dnet-tree-node-outlet").GetAttribute("class"));
        Assert.Equal("group", r.Find(".dnet-tree-node-outlet ul").GetAttribute("role"));

        // ArrowRight expands a collapsed parent, ArrowLeft collapses an expanded one.
        var vegetables = r.FindAll(".dnet-tree-content")[4];
        r.KeyDown(vegetables, "ArrowRight");
        Scheduler.Flush();
        Assert.Equal(["Fruit", "Apple", "Banana", "Berries", "Vegetables", "Green", "Orange", "Nuts"], Labels(r));
        r.KeyDown(r.FindAll(".dnet-tree-content")[0], "ArrowLeft");
        Scheduler.Flush();
        Assert.Equal(["Fruit", "Vegetables", "Green", "Orange", "Nuts"], Labels(r));
        Assert.Null(toggled);
    }

    [Fact]
    public void Clicking_a_label_makes_it_the_only_active_node()
    {
        var clicked = new List<string>();
        using var r = Render(new DnetTree<Food>
        {
            Nodes = new(Catalog()), DisplayValueConverter = food => food.Name, ChildNodes = food => food.Children,
            OnTreeNodeClicked = food => clicked.Add(food.Name),
            NodeContent = new Slot<Food>(food => Span(Class("tree-node-label"), food.Name)),
        });

        Assert.Equal("Fruit", r.Find(".dnet-tree-content .tree-node-label").Text);
        var contents = r.FindAll(".dnet-tree-content");
        r.Click(contents[0]);
        Scheduler.Flush();
        Assert.Equal("dnet-tree-content active", r.FindAll(".dnet-tree-content")[0].GetAttribute("class"));
        r.KeyDown(r.FindAll(".dnet-tree-content")[2], "Enter");
        Scheduler.Flush();
        Assert.Equal("dnet-tree-content", r.FindAll(".dnet-tree-content")[0].GetAttribute("class"));
        Assert.Equal("dnet-tree-content active", r.FindAll(".dnet-tree-content")[2].GetAttribute("class"));
        Assert.Equal(["Fruit", "Nuts"], clicked);

        // Clicking the active node again deactivates it, as Dnet.Blazor toggles it.
        r.Click(r.FindAll(".dnet-tree-content")[2]);
        Scheduler.Flush();
        Assert.Empty(r.FindAll(".dnet-tree-content.active"));
    }

    [Fact]
    public void Checkboxes_select_a_branch_and_report_every_selected_item()
    {
        var changes = new List<string>();
        List<Food>? selection = null;
        DnetTree<Food> tree = null!;
        using var r = Render(tree = new DnetTree<Food>
        {
            Nodes = new(Catalog()), DisplayValueConverter = food => food.Name, ChildNodes = food => food.Children, CheckboxSelection = true,
            OnCheckboxClicked = food => changes.Add(food.Name), OnSelectionChange = foods => selection = foods,
        });

        var boxes = r.FindAll("input[type=checkbox]");
        Assert.Equal(3, boxes.Count);
        Assert.Equal("Seleccionar Vegetables", boxes[1].GetAttribute("aria-label"));

        r.Dispatch(boxes[1], new DomEvent("change", isChecked: true));
        Scheduler.Flush();
        Assert.Equal(["Vegetables"], changes);
        Assert.Equal(["Vegetables", "Green", "Broccoli", "Spinach", "Orange", "Pumpkins", "Carrots"], selection!.Select(f => f.Name));
        Assert.Equal("true", r.FindAll("[role=treeitem]")[1].GetAttribute("aria-selected"));

        // The children's checkboxes show the selection once their branch is open.
        tree.Expand(true);
        Scheduler.Flush();
        Assert.Equal(12, r.FindAll("[role=treeitem]").Count);
        var checkedLabels = r.FindAll("[role=treeitem]").Where(i => i.GetAttribute("aria-selected") == "true")
            .Select(i => i.Find(".dnet-tree-content").Text.Trim()).ToArray();
        Assert.Equal(["Vegetables", "Green", "Broccoli", "Spinach", "Orange", "Pumpkins", "Carrots"], checkedLabels);
        Assert.Equal(true, r.FindAll("input[type=checkbox]")[6].GetProperty("checked"));

        // Clearing a child keeps its parent selected, as Dnet.Blazor does.
        var broccoli = r.FindAll("input[type=checkbox]").First(b => b.GetAttribute("aria-label") == "Seleccionar Broccoli");
        r.Dispatch(broccoli, new DomEvent("change", isChecked: false));
        Scheduler.Flush();
        Assert.Equal(["Vegetables", "Green", "Spinach", "Orange", "Pumpkins", "Carrots"], selection!.Select(f => f.Name));

        tree.Expand(false);
        Scheduler.Flush();
        Assert.Equal(3, r.FindAll("[role=treeitem]").Count);
        Assert.Equal(3, tree.MountedNodeCount);
    }

    [Fact]
    public void Another_collection_rebuilds_the_tree()
    {
        var nodes = new Signal<ICollection<Food>?>(Catalog());
        DnetTree<Food> tree = null!;
        using var r = Render(tree = new DnetTree<Food> { Nodes = new(() => nodes.Value), DisplayValueConverter = food => food.Name, ChildNodes = food => food.Children });
        tree.Expand(true);
        Scheduler.Flush();
        Assert.Equal(12, Labels(r).Length);

        nodes.Value = [new Food("Bread"), new Food("Cheese")];
        Scheduler.Flush();
        Assert.Equal(["Bread", "Cheese"], Labels(r));

        tree.UpdateNodes([new Food("Rice", [new Food("Basmati")])]);
        Scheduler.Flush();
        Assert.Equal(["Rice"], Labels(r));
    }
}
