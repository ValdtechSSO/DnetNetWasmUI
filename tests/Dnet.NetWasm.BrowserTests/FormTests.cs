namespace Dnet.NetWasm.BrowserTests;

/// <summary>Phase 5, form family: DnetFormField and the text, text-area, number and date inputs on /InputText.</summary>
public sealed class FormTests
{
    // The first FormFieldTest column of /InputText.
    private static ILocator Column(IPage page) => page.Locator(".d-flex.dnet-m-l-30.dnet-m-t-30 > div").First;

    private static ILocator FieldAt(IPage page, int index) => Column(page).Locator(".dnet-form-field-plain-wrapper").Nth(index);

    [Fact]
    public async Task Clearing_a_required_field_shows_its_error_and_typing_fixes_it()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/InputText", lang: "en");
        var field = FieldAt(s.Page, 0);
        var input = field.Locator("input");
        await Assertions.Expect(input).ToHaveValueAsync("John");
        await Assertions.Expect(input).ToHaveClassAsync("mat-input-element valid");
        await Assertions.Expect(field.Locator(".dnet-hint")).ToHaveTextAsync("Required field");

        await field.Locator(".dnet-component-icon-wrapper").ClickAsync();
        await Assertions.Expect(input).ToHaveValueAsync("");
        await Assertions.Expect(input).ToHaveClassAsync("mat-input-element modified invalid");
        await Assertions.Expect(input).ToHaveAttributeAsync("aria-invalid", "true");
        await Assertions.Expect(field.Locator(".dnet-error .validation-message")).ToHaveTextAsync("The Name field is required.");
        await Assertions.Expect(field.Locator(".dnet-component-icon-wrapper")).ToHaveAttributeAsync("aria-hidden", "true");

        await input.PressSequentiallyAsync("Ana");
        await Assertions.Expect(input).ToHaveClassAsync("mat-input-element modified valid");
        await Assertions.Expect(input).Not.ToHaveAttributeAsync("aria-invalid", "true");
        await Assertions.Expect(field.Locator(".dnet-hint")).ToHaveTextAsync("Required field");
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Labels_follow_focus_and_value_and_stop_typing_reports_after_the_pause()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/InputText", lang: "en");
        var phone = FieldAt(s.Page, 3);
        var input = phone.Locator("input");
        await Assertions.Expect(phone).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("dnet-form-field-label-raised"));
        await input.FocusAsync();
        await input.FillAsync("");
        await input.BlurAsync();
        await Assertions.Expect(phone).Not.ToHaveClassAsync(new System.Text.RegularExpressions.Regex("dnet-form-field-label-raised"));
        await input.FocusAsync();
        await Assertions.Expect(phone).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("dnet-form-field-label-raised"));
        await Assertions.Expect(phone.Locator(".dnet-form-field-plain-suffix .dnet-app-formfield-headphones")).ToHaveCountAsync(1);

        var typeAhead = FieldAt(s.Page, 1);
        await typeAhead.Locator("input").FillAsync("");
        await typeAhead.Locator("input").PressSequentiallyAsync("Smith", new() { Delay = 30 });
        await Assertions.Expect(typeAhead.Locator(".dnet-hint")).ToHaveTextAsync("On stop typing: Smith");
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Numbers_dates_disabled_fields_and_the_text_area_behave_as_in_Dnet_Blazor()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/InputText", lang: "en");
        var page = s.Page;

        var age = FieldAt(page, 4).Locator("input");
        await Assertions.Expect(age).ToHaveAttributeAsync("type", "number");
        await Assertions.Expect(age).ToHaveValueAsync("34");
        await age.FillAsync("60");
        await age.BlurAsync();   // number inputs commit on change
        await Assertions.Expect(age).ToHaveAttributeAsync("aria-invalid", "true");
        // Without hint or error content the field has no info row at all, as in Dnet.Blazor; the input carries the state.
        await Assertions.Expect(FieldAt(page, 4).Locator(".dnet-form-field-plain-info")).ToHaveCountAsync(0);
        await Assertions.Expect(age).ToHaveClassAsync("mat-input-element modified invalid");
        await age.FillAsync("40");
        await age.BlurAsync();
        await Assertions.Expect(age).Not.ToHaveAttributeAsync("aria-invalid", "true");

        var company = FieldAt(page, 5);
        await Assertions.Expect(company.Locator("input")).ToBeDisabledAsync();
        await Assertions.Expect(company.Locator(".dnet-form-field-plain-control-container")).ToHaveClassAsync("dnet-form-field-plain-control-container dnet-control-disable");
        await company.Locator(".dnet-component-icon-wrapper").ClickAsync();
        await Assertions.Expect(company.Locator("input")).ToHaveValueAsync("Datalnet");

        var birthday = FieldAt(page, 7).Locator("input");
        await Assertions.Expect(birthday).ToHaveAttributeAsync("type", "date");
        await Assertions.Expect(birthday).ToHaveValueAsync(DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));

        // Dnet.Blazor renders maxlength="0" on a text area without MaxCharacters, which blocks typing (B-12).
        var address = FieldAt(page, 8).Locator("textarea");
        await Assertions.Expect(address).Not.ToHaveAttributeAsync("maxlength", "0");
        await address.FillAsync("");
        await address.PressSequentiallyAsync("Calle 1");
        await Assertions.Expect(address).ToHaveValueAsync("Calle 1");
        Assert.Empty(s.AppErrors);
    }

    [Fact]
    public async Task Form_validation_page_checks_as_the_user_types_links_issues_saves_and_resets()
    {
        if (!ShowcaseServer.Enabled) return;
        await using var s = await Showcase.OpenAsync("/FormValidation", lang: "en");
        var page = s.Page;
        var postal0 = page.Locator("#validation-address-0-postal");
        var pill = page.Locator(".validation-status-pill");

        // Validated when the form is built: the empty postal codes are invalid from the start.
        await Assertions.Expect(postal0).ToHaveClassAsync("mat-input-element invalid");
        await Assertions.Expect(postal0).ToHaveAttributeAsync("aria-invalid", "true");
        await Assertions.Expect(page.Locator("#validation-first-name")).ToHaveClassAsync("mat-input-element valid");
        await Assertions.Expect(page.Locator("#validation-address-0-postal-help .validation-message")).ToHaveTextAsync("Postal code is required.");
        await Assertions.Expect(pill).ToHaveTextAsync("Needs attention");
        await Assertions.Expect(page.Locator("#validation-summary h3")).ToHaveTextAsync("2 fields need attention");
        await Assertions.Expect(page.Locator("#validation-save")).ToBeDisabledAsync();

        await postal0.FillAsync("28001");
        await page.Locator("#validation-address-1-postal").FillAsync("08001");
        await Assertions.Expect(postal0).ToHaveClassAsync("mat-input-element modified valid");
        await Assertions.Expect(page.Locator("#validation-address-0-postal-help")).ToHaveTextAsync("Include letters or spaces if needed.");
        await Assertions.Expect(pill).ToHaveTextAsync("Ready to save");
        await Assertions.Expect(page.Locator(".validation-ready")).ToHaveTextAsync("All required fields are complete.");

        await page.Locator("#validation-first-name").FillAsync("");
        await Assertions.Expect(page.Locator("#validation-first-name")).ToHaveClassAsync("mat-input-element modified invalid");
        await page.Locator("#validation-summary a").First.ClickAsync();
        await Assertions.Expect(page.Locator("#validation-first-name")).ToBeFocusedAsync();

        await page.Locator("#validation-first-name").FillAsync("Ana");
        await page.ClickAsync("#validation-save");
        await Assertions.Expect(pill).ToHaveTextAsync("Saved");
        await Assertions.Expect(page.Locator("#validation-status")).ToHaveTextAsync("Profile saved in this demo.");

        await page.ClickAsync("#validation-reset");
        await Assertions.Expect(pill).ToHaveTextAsync("Needs attention");
        await Assertions.Expect(page.Locator("#validation-first-name")).ToHaveValueAsync("John");
        await Assertions.Expect(postal0).ToHaveValueAsync("");
        await Assertions.Expect(postal0).ToHaveClassAsync("mat-input-element invalid");
        await Assertions.Expect(page.Locator("#validation-status")).ToHaveTextAsync("");
        Assert.Empty(s.AppErrors);
    }
}
