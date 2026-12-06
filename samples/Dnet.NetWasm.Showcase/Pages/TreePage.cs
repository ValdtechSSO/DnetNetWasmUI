using System.Collections.Generic;
using System.Linq;
using Dnet.NetWasm.Components.Button;
using Dnet.NetWasm.Components.Tree;
using Dnet.NetWasm.Showcase.Localization;
using Dnet.NetWasm.Showcase.Shared;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using static NetWasm.UI.Html;

namespace Dnet.NetWasm.Showcase.Pages;

/// <summary>/Tree — port of samples/Dnet.Shared/Pages/Tree.razor: a food catalog with expansion, a current item and checkboxes.</summary>
public sealed class TreePage : Component
{
    private sealed class Food(string name, List<Food>? children = null)
    {
        public string Name { get; } = name;

        public List<Food>? Children { get; } = children;
    }

    protected override Node Build()
    {
        var s = Inject<SampleLocalizer>();
        var selectedFoods = new Signal<List<Food>>(new List<Food>());
        var nodeStatus = new Signal<string>("Choose an item to make it current.");
        var expansionStatus = new Signal<string>("Categories start collapsed.");
        var checkboxStatus = new Signal<string>("No selection changes yet.");
        List<Food> treeData =
        [
            new("Fruit", [new("Apple"), new("Banana"), new("Berries")]),
            new("Vegetables", [new("Green", [new("Broccoli"), new("Spinach")]), new("Orange", [new("Pumpkins"), new("Carrots")])]),
            new("Nuts"),
        ];

        var tree = new DnetTree<Food>
        {
            Nodes = new(treeData), DisplayValueConverter = food => s.Text(food.Name), ChildNodes = food => food.Children, CheckboxSelection = true,
            OnTreeNodeClicked = food => nodeStatus.Value = $"Current item: {food.Name}.",
            OnCheckboxClicked = food => checkboxStatus.Value = $"Last selection change: {food.Name}.",
            OnSelectionChange = foods => selectedFoods.Value = foods,
            NodeContent = new Slot<Food>(food => Span(Class("tree-node-label"), Text(() => s.Display(food.Name)))),
        };

        void Expand(bool expand)
        {
            tree.Expand(expand);
            expansionStatus.Value = expand ? "All categories are expanded." : "All categories are collapsed.";
        }

        return new DemoPage
        {
            Id = "demo-tree",
            Title = () => s["Tree.TreeView"],
            Category = () => s["Tree.DataDisplay"],
            Description = () => s["Tree.ExploreANestedCollectionAndMakeSelectionsAt"],
            Badge = () => s["Tree.NestedSelection"],
            ChildContent = new Slot(() => Div(Class("demo-grid"),
                new DemoCard
                {
                    Id = "tree-catalog-card",
                    Title = () => s["Tree.BrowseTheCatalog"],
                    Eyebrow = () => s["Tree.ExpandableHierarchy"],
                    Description = () => s["Tree.OpenACategoryToExploreItsContentsSelecting"],
                    ChildContent = new Slot(() => Spread(
                        Div(Class("demo-actions tree-actions"),
                            new DnetButton { Variant = DnetButtonVariant.Outlined, OnClick = () => Expand(true), Attributes = [Id("tree-expand-all")], ChildContent = s.TS("Tree.ExpandAll") },
                            new DnetButton { Variant = DnetButtonVariant.Outlined, OnClick = () => Expand(false), Attributes = [Id("tree-collapse-all")], ChildContent = s.TS("Tree.CollapseAll") }),
                        Div(Id("tree-catalog"), Class("tree-stage"), tree))),
                    Footer = new Slot(() => Span(Id("tree-current-node"), Attr("role", "status"), Text(() => s.Display(nodeStatus.Value)))),
                },
                Div(Class("demo-stack"),
                    new DemoCard
                    {
                        Id = "tree-selection-card",
                        Title = () => s["Tree.SelectedItems"],
                        Description = () => s["Tree.TheSelectionIncludesBothCategoriesAndIndividualItems"],
                        ChildContent = new Slot(() => Spread(
                            When(() => selectedFoods.Value.Count == 0, () => Div(Class("tree-empty"),
                                Strong(s.T("Tree.YourSelectionIsEmpty")), P(Class("demo-muted"), s.T("Tree.UseACheckboxInTheCatalogToSelect")))),
                            When(() => selectedFoods.Value.Count > 0, () => Ul(Id("tree-selected-names"), Class("demo-bullets"),
                                Each(() => selectedFoods.Value, food => food, food => Li(Text(() => s.Display(food.Name)))))))),
                        Footer = new Slot(() => Span(Id("tree-selected-count"), Attr("role", "status"), Text(() => s.Format("Common.0Selected", selectedFoods.Value.Count)))),
                    },
                    new DemoCard
                    {
                        Id = "tree-guide",
                        Title = () => s["Tree.ExploreABranch"],
                        Description = () => s["Tree.AFamiliarHierarchyKeepsRelatedInformationTogether"],
                        ChildContent = new Slot(() => Spread(
                            Ul(Class("demo-bullets"),
                                Li(s.T("Tree.UseTheChevronToExpandOrCollapseA")),
                                Li(s.T("Tree.SelectALabelToMakeItTheCurrent")),
                                Li(s.T("Tree.UseACheckboxToAddAnItemTo"))),
                            P(Id("tree-expand-value"), Class("demo-info"), Attr("role", "status"), Text(() => s.Display(expansionStatus.Value))),
                            P(Id("tree-checkbox-value"), Class("demo-info"), Attr("role", "status"), Text(() => s.Display(checkboxStatus.Value))))),
                    }))),
        }.Render();
    }
}
