using System.Text.RegularExpressions;

namespace Dnet.NetWasm.BrowserTests;

/// <summary>/Forms: the appearance switch, dependent fields and the Person rules, compared step by step with Dnet.Blazor.</summary>
public sealed class FormsPageTests
{
    [Fact]
    public async Task Appearance_dependent_fields_and_rules_behave_as_in_Dnet_Blazor()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/Forms", lang: "en");
        var page = s.Page;
        var wrappers = page.Locator("#forms-example .dnet-form-field-plain-wrapper");
        await Assertions.Expect(wrappers).ToHaveCountAsync(9);
        await Assertions.Expect(wrappers.First).ToHaveClassAsync(new Regex("dnet-form-field-appearance-fill"));

        // The appearance switch restyles the example form, not the reference gallery.
        await page.SelectOptionAsync("#form-appearance-select", "Standard");
        await Assertions.Expect(wrappers.First).ToHaveClassAsync(new Regex("dnet-form-field-appearance-standard"));
        await Assertions.Expect(page.Locator("#spacing-empty")).ToHaveClassAsync(new Regex("dnet-form-field-appearance-fill"));

        // Clearing the last name disables the email and shows the required message.
        await page.FillAsync("#forms-last-name", "");
        await Assertions.Expect(page.Locator("#forms-email")).ToBeDisabledAsync();
        await Assertions.Expect(page.Locator("#forms-contact .validation-message").First).ToHaveTextAsync("The LastName field is required.");
        await page.FillAsync("#forms-last-name", "Smith");
        await Assertions.Expect(page.Locator("#forms-email")).ToBeEnabledAsync();
        await page.FillAsync("#forms-email", "not-an-email");
        await page.Keyboard.PressAsync("Tab");
        await Assertions.Expect(page.Locator("#forms-email")).ToHaveClassAsync("mat-input-element modified invalid");
        await Assertions.Expect(wrappers.Nth(2).Locator(".validation-message")).ToHaveTextAsync("Enter a valid email address.");

        // Gender comes from the select; age and address follow their rules; the gallery's counter counts.
        await page.Locator("#forms-contact .dnet-plain-select").ClickAsync();
        await page.Locator(".cdk-overlay-pane .dnet-select-list-item").Nth(1).ClickAsync();
        await Assertions.Expect(page.Locator("#forms-contact .dnet-plain-select-value-text")).ToHaveTextAsync("Male");
        await page.Locator("#forms-dates .forms-field").Nth(2).Locator("input").FillAsync("70");
        await page.Keyboard.PressAsync("Tab");   // the number commits on change
        await Assertions.Expect(wrappers.Nth(6).Locator(".validation-message")).ToHaveTextAsync("Age must be between 0 and 50.");
        await page.Locator("#forms-address-input").FillAsync("");
        await page.Locator("#forms-address-input").DispatchEventAsync("change");
        await Assertions.Expect(page.Locator("#forms-address .validation-message")).ToHaveTextAsync("The Address field is required.");
        await Assertions.Expect(page.Locator("#forms-address .dnet-form-field-char-counter")).ToHaveTextAsync(new Regex(@"^\s*0\s*/\s*500\s*$"));
        await Assertions.Expect(page.Locator("#spacing-counter .dnet-form-field-char-counter")).ToHaveTextAsync(new Regex(@"^\s*5\s*/\s*20\s*$"));
        Assert.Empty(s.AppErrors);
    }
}
