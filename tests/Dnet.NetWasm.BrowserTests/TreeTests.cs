namespace Dnet.NetWasm.BrowserTests;

/// <summary>/Tree: expansion, the current item and checkbox selection, compared step by step with Dnet.Blazor.</summary>
public sealed class TreeTests
{
    private static async Task<string[]> Labels(IPage page) =>
        (await page.Locator("#tree-catalog .dnet-tree-content").AllTextContentsAsync()).Select(t => t.Trim()).ToArray();

    [Fact]
    public async Task Expansion_current_item_and_selection_behave_as_in_Dnet_Blazor()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Tree", lang: "en");
        var page = s.Page;
        await Assertions.Expect(page.Locator("#tree-catalog [role=treeitem]")).ToHaveCountAsync(3);
        Assert.Equal(["Fruit", "Vegetables", "Nuts"], await Labels(page));

        await page.Locator("#tree-catalog .dnet-tree-icon-wrapper").First.ClickAsync();
        await Assertions.Expect(page.Locator("#tree-catalog [role=treeitem]")).ToHaveCountAsync(6);
        await Assertions.Expect(page.Locator("#tree-catalog .dnet-tree-icon-wrapper").First).ToHaveAttributeAsync("aria-label", "Collapse node");
        await page.Locator("#tree-catalog .dnet-tree-content").Nth(2).ClickAsync();
        await Assertions.Expect(page.Locator("#tree-catalog .dnet-tree-content.active")).ToHaveTextAsync("Banana");
        await Assertions.Expect(page.Locator("#tree-current-node")).ToHaveTextAsync("Current item: Banana.");

        // A branch's checkbox selects its descendants; the selection card lists them.
        await page.Locator("#tree-catalog .dnet-tree-content").Nth(4).PressAsync("ArrowRight");
        await page.Locator("#tree-catalog [role=treeitem]").Nth(4).Locator(".dnet-checkbox-layout").First.ClickAsync();
        await Assertions.Expect(page.Locator("#tree-selected-count")).ToHaveTextAsync("7 selected");
        await Assertions.Expect(page.Locator("#tree-checkbox-value")).ToHaveTextAsync("Last selection change: Vegetables.");
        await page.ClickAsync("#tree-expand-all");
        await Assertions.Expect(page.Locator("#tree-catalog [role=treeitem]")).ToHaveCountAsync(12);
        await Assertions.Expect(page.Locator("#tree-expand-value")).ToHaveTextAsync("All categories are expanded.");
        await page.Locator("#tree-catalog [role=treeitem]").Nth(6).Locator(".dnet-checkbox-layout").First.ClickAsync();
        await Assertions.Expect(page.Locator("#tree-selected-names li")).ToHaveTextAsync(["Vegetables", "Green", "Spinach", "Orange", "Pumpkins", "Carrots"]);
        await page.ClickAsync("#tree-collapse-all");
        await Assertions.Expect(page.Locator("#tree-catalog [role=treeitem]")).ToHaveCountAsync(3);
        Assert.Empty(s.AppErrors);
    }
}
