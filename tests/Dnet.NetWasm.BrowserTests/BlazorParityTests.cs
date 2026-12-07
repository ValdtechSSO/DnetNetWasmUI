using System.Text;
using System.Text.Json;

namespace Dnet.NetWasm.BrowserTests;

/// <summary>
/// Compares the computed styles of every ported component on each demo page with the Dnet.Blazor sample,
/// in the same browser, theme, language and viewport. Runs when DNET_BLAZOR_BASE_URL points at a running
/// Dnet.App.ClientSide (tests/Dnet.NetWasm.BrowserTests/run.sh --with-blazor starts one).
/// </summary>
public sealed class BlazorParityTests
{
    private static string? BlazorUrl => Environment.GetEnvironmentVariable("DNET_BLAZOR_BASE_URL")?.TrimEnd('/');

    // Mark each page/theme or overlay/theme case in the report, including on runs without a Blazor sample.
    private sealed class ParityDataAttribute : MemberDataAttributeBase
    {
        public ParityDataAttribute(string memberName) : base(memberName, [])
        {
            if (!ShowcaseServer.Enabled)
                Skip = "Set DNET_NETWASM_BROWSER_TESTS=true to run browser parity comparisons.";
            else if (string.IsNullOrWhiteSpace(BlazorUrl))
                Skip = "Set DNET_BLAZOR_BASE_URL to the running Dnet.Blazor sample.";
        }

        protected override object[] ConvertDataItem(System.Reflection.MethodInfo testMethod, object item) => (object[])item;
    }

    // Component elements to pair up, in document order, inside each app's main content.
    private static readonly string[] Selectors =
    [
        ".dnet-button", ".dnet-button .dnet-button-icon", ".dnet-button .dnet-button-wrapper",
        ".dnet-badge", ".dnet-badge-indicator",
        ".dnet-skeleton", ".dnet-skeleton-content",
        ".dnet-slide-toggle", ".dnet-slide-toggle-track", ".dnet-slide-toggle-handle", ".dnet-slide-toggle-label",
        ".dnet-chip-list", ".dnet-chip", ".dnet-chip-remove", ".dnet-chips-icon",
        ".dnet-spoiler", ".dnet-spoiler-viewport", ".dnet-spoiler-toggle",
        ".dnet-timeline", ".dnet-timeline-item", ".dnet-timeline-bullet", ".dnet-timeline-status", ".dnet-timeline-title", ".dnet-timeline-timestamp", ".dnet-timeline-opposite",
        ".dnet-accordion", ".dnet-expansion-panel", ".dnet-expansion-panel-header", ".dnet-expansion-indicator", ".dnet-expansion-panel-content",
        ".mat-tab-group", ".mat-tab-header", ".mat-tab-label", ".mat-tab-header-pagination", ".mat-tab-body-wrapper",
        ".dnet-pill-tabs", ".dnet-pill-tabs-list", ".dnet-pill-tabs-tab", ".dnet-pill-tabs-count", ".dnet-pill-tabs-panel",
        ".dnet-checkbox", ".dnet-checkbox-frame", ".dnet-checkbox-background",
        ".dnet-radio-button", ".dnet-radio-outer-circle", ".dnet-radio-inner-circle",
        ".dnet-slider", ".dnet-slider-track", ".dnet-slider-track-active", ".dnet-slider-input", ".dnet-slider-tick", ".dnet-slider-value-indicator",
        ".dnet-stepper-horizontal", ".dnet-stepper-vertical", ".dnet-step", ".dnet-step-header", ".dnet-step-icon", ".dnet-step-icon-content",
        ".dnet-step-label", ".dnet-step-text-label", ".dnet-stepper-horizontal-line", ".dnet-horizontal-content-container",
        ".dnet-horizontal-stepper-content", ".dnet-vertical-content-container", ".dnet-vertical-stepper-content", ".dnet-vertical-content",        ".dnet-calendar", ".dnet-calendar-header", ".dnet-calendar-controls", ".dnet-calendar-period-button", ".dnet-calendar-arrow",
        ".dnet-calendar-previous-button", ".dnet-calendar-next-button", ".dnet-calendar-content-header-item", ".dnet-calendar-row",
        ".dnet-calendar-day", ".dnet-calendar-day-content", ".dnet-calendar-footer", ".dnet-calendar-year-content", ".dnet-calendar-month-content",
        ".dnet-datepickerweek-raw-content", ".dnet-datepickerweekca-raw-header", ".dnet-datepickerweekca-raw-period-button", ".dnet-datepickerweekca-raw-arrow",
        ".dnet-datepickerweekca-raw-previous-button", ".dnet-datepickerweekca-raw-next-button", ".dnet-datepickerweekca-raw-content-header-item",
        ".dnet-datepickerweekca-raw-day", ".dnet-datepickerweekca-raw-day-content",
        ".dnet-dstepper-horizontal", ".dnet-horizontal-dstepper-header-container", ".dnet-dstep-header", ".dnet-dstep-icon", ".dnet-dstep-icon-content",
        ".dnet-dstep-label", ".dnet-dstep-text-label", ".dnet-dstepper-horizontal-line", ".dnet-horizontal-dstepper-content",
        ".dnet-horizontal-dstepper-controls",
        ".dnet-tree-parent-node", ".dnet-tree-icon-wrapper", ".dnet-tree-icon", ".dnet-tree-icon-dummy", ".dnet-tree-content", ".dnet-tree-node-outlet",
    ];

    // Intrinsic size and paint. Widths of block elements depend on the page shell, so only these compare widths.
    private const string Script = """
        ([container, selectors]) => {
          const root = document.querySelector(container);
          const props = ['height','background-color','background-image','color','border-top-color','border-top-width','border-top-left-radius',
            'box-shadow','opacity','font-size','font-weight','line-height','padding-left','padding-top','backdrop-filter','animation-name','cursor'];
          const intrinsic = ['dnet-button','dnet-badge-indicator','dnet-slide-toggle-track','dnet-slide-toggle-handle','dnet-button-icon',
            'dnet-chip','dnet-chip-remove','dnet-pill-tabs-tab','dnet-pill-tabs-count','dnet-checkbox-frame','dnet-radio-outer-circle',
            'dnet-timeline-bullet','dnet-slider-value-indicator','mat-tab-label','dnet-spoiler-toggle'];
          const out = {};
          for (const sel of selectors) {
            out[sel] = [...root.querySelectorAll(sel)].map(el => {
              const s = getComputedStyle(el);
              const v = Object.fromEntries(props.map(p => [p, s.getPropertyValue(p)]));
              if (intrinsic.some(c => el.classList.contains(c)) || el.closest('.cdk-overlay-container')) v.width = (Math.round(el.getBoundingClientRect().width * 2) / 2).toString();
              v.height = (Math.round(el.getBoundingClientRect().height * 2) / 2).toString();
              return v;
            });
          }
          return JSON.stringify(out);
        }
        """;

    public static TheoryData<string, string> Pages()
    {
        var data = new TheoryData<string, string>();
        foreach (var theme in new[] { "light", "dark", "liquid-glass", "liquid-glass-dark" })
        foreach (var page in new[] { "/Buttons", "/Badge", "/Skeleton", "/SlideToggle", "/Spinner", "/Chips", "/Spoiler", "/Timeline",
            "/Expansion", "/Tabs", "/PillTabs", "/Checkbox", "/RadioButton", "/Slider",
            "/Dialog", "/Toast", "/Tooltip", "/ConnectedPanel", "/FloatingPanel", "/InputText", "/Select", "/Autocomplete", "/FormValidation", "/List", "/DoubleList", "/PickList", "/PickList/controlled-rejection", "/Stepper", "/DatePicker", "/TimePicker", "/DynamicStepper", "/Forms", "/Tree", "/ImageEditor", "/Localization", "/theming",
            "/RowSelectionExample", "/SortingExample", "/FilteringExample", "/MultipleRowSelectionExample", "/AdvancedFilteringExample", "/GroupingExample", "/CellTemplatesExample" })
            data.Add(page, theme);
        return data;
    }

    // Form field and select elements, compared on the pages whose controls are all ported (the others still
    // have pickers of later Phase 5 batches).
    private static readonly string[] FormSelectors =
    [
        ".dnet-form-field-plain-wrapper", ".dnet-form-field-header", ".dnet-form-field-plain-label", ".dnet-floating-label--required",
        ".dnet-form-field-plain-control-container", ".dnet-form-field-plain-control", ".mat-input-element", ".dnet-form-field-plain-suffix",
        ".dnet-form-field-plain-control-container .dnet-component-icon-wrapper", ".dnet-component-clear-button", ".dnet-form-field-plain-info",
        ".dnet-hint", ".dnet-error", ".validation-message", ".dnet-form-field-char-counter",
        ".dnet-plain-select", ".dnet-plain-select-trigger", ".dnet-plain-select-value", ".dnet-plain-select-value-text",
        ".dnet-select-multi-value", ".dnet-plain-select-arrow-wrapper", ".dnet-plain-select-arrow",
        ".dnet-select-list-wrapper", ".dnet-select-list-header", ".dnet-select-list-header-text", ".dnet-select-list-items",
        ".dnet-select-list-item", ".dnet-select-list-item-content", ".dnet-select-list-item-headline", ".dnet-select-list-footer",
        ".dnet-autocomplete-list-wrapper", ".dnet-autocomplete-list-header", ".dnet-autocomplete-list-header-text", ".dnet-autocomplete-list-form",
        ".dnet-list-search-icon", ".dnet-autocomplete-list-items", ".dnet-autocomplete-list-item", ".dnet-autocomplete-list-item-headline",
        ".dnet-autocomplete-list-item-content", ".dnet-autocomplete-list-item-prefix", ".dnet-autocomplete-list-item-sufix", ".dnet-autocomplete-list-footer",
        ".dnet-list-wrapper", ".dnet-list-form", ".dnet-list-header", ".dnet-list-header-content", ".dnet-list-header-text", ".dnet-list-header-sort-icon",
        ".dnet-list-header-checkall", ".dnet-list-items", ".dnet-list-item", ".dnet-list-item-prefix", ".dnet-list-item-content", ".dnet-list-item-headline",
        ".dnet-list-item-supporting-text", ".dnet-list-item-check", ".dnet-list-footer", ".dnet-list-count",
        ".dnet-paginator", ".dnet-paginator-container", ".dnet-paginator-page-input", ".dnet-paginator-icon-button", ".dnet-paginator-range-label",
        ".dnet-pick-list", ".dnet-pick-list-search", ".dnet-pick-list-toolbar", ".dnet-pick-list-counter", ".dnet-pick-list-actions",
        ".dnet-pick-list-items", ".dnet-pick-list-item", ".dnet-pick-list-item-content", ".dnet-pick-list-status", ".dnet-pick-list-footer",        ".dnet-datepicker-input", ".dnet-datepicker-icon-wrapper", ".dnet-datepicker-icon", ".dnet-date-range-inputs", ".dnet-date-range-start",
        ".dnet-date-range-separator", ".dnet-date-range-end", ".mat-select", ".mat-select-trigger", ".mat-select-placeholder", ".mat-select-min-line",
        ".dnet-timepicker-input", ".dnet-timepicker-icon-wrapper", ".dnet-timepicker-icon",
    ];

    // Dnet.Blazor virtualizes these lists (only the rows in view exist); the port renders every row (B-13).
    // The rows both apps render are compared, not their number.
    private static readonly HashSet<string> Virtualized = [".dnet-autocomplete-list-item", ".dnet-autocomplete-list-item-headline",
        ".dnet-autocomplete-list-item-content", ".dnet-autocomplete-list-item-prefix", ".dnet-autocomplete-list-item-sufix"];

    private static readonly HashSet<string> FormPages = ["/InputText", "/Select", "/Toast", "/FloatingPanel", "/Autocomplete", "/FormValidation", "/List", "/DoubleList", "/PickList", "/PickList/controlled-rejection", "/DatePicker", "/TimePicker", "/Forms", "/Localization", "/theming"];

    // The grid's parts, compared on the grid pages with deterministic data (/BlGrid repeats rows at random).
    private static readonly string[] GridSelectors =
    [
        ".blg-arcadia-theme", ".blg-root-wrapper", ".blg-body-wrapper", ".blg-header", ".blg-header-container", ".blg-header-cell",
        ".blg-header-cell-container", ".blg-header-cell-label", ".blg-header-cell-text", ".blg-header-cell-actions", ".blg-header-icon-button",
        ".blg-header-sort-button", ".blg-icon", ".blg-adv-toggle-button", ".blg-adv-toggle-button span", ".blg-filter-cell", ".blg-filter-field",
        ".blg-viewport", ".blg-center-cols-container", ".blg-cell", ".blg-cell > span", ".blg-checkbox-no-label", ".blg-tree-toggle",
        ".blg-tree-group-content", ".blg-body-horizontal-scroll", ".blg-body-horizontal-scroll-viewport", ".blg-pinned-left-cols-container",
        ".blg-pinned-right-cols-container", ".blg-grid-status",
    ];

    private static readonly HashSet<string> GridPages = ["/RowSelectionExample", "/SortingExample", "/FilteringExample", "/MultipleRowSelectionExample",
        "/AdvancedFilteringExample", "/GroupingExample", "/CellTemplatesExample"];

    private static string[] SelectorsFor(string path) => GridPages.Contains(path)
        ? [.. Selectors, .. FormSelectors, .. GridSelectors]
        : FormPages.Contains(path) ? [.. Selectors, .. FormSelectors] : Selectors;

    // Overlay elements, compared inside .cdk-overlay-container after the same action in both apps.
    private static readonly string[] OverlaySelectors =
    [
        ".cdk-overlay-backdrop", ".cdk-overlay-pane",
        ".dnet-dialog-container", ".dnet-dialog-header", ".dnet-dialog-title", ".dnet-dialog-icon-wrapper", ".dnet-dialog-icon", ".dnet-dialog-content",
        ".dnet-toast-stack", ".dnet-toast-region", ".dnet-toast", ".dnet-toast__icon", ".dnet-toast-icon", ".dnet-toast__body", ".dnet-toast__title",
        ".dnet-toast__message", ".dnet-toast__actions", ".dnet-toast__action", ".dnet-toast__close", ".dnet-toast__progress", ".dnet-toast__progress-bar",
        ".dnet-tooltip", ".dnet-tooltip-content", ".tooltip-person", ".tooltip-person-avatar",
        ".dnet-connected-panel-container", ".contact-filter", ".contact-filter header", ".contact-filter footer",
        ".dnet-floating-panel-container", ".profile-editor", ".profile-editor-header", ".profile-editor-actions",
        ".profile-editor-actions .dnet-button",        ".dnet-datepicker-content", ".dnet-calendar", ".dnet-calendar-header", ".dnet-calendar-period-button", ".dnet-calendar-next-button",
        ".dnet-calendar-content-header-item", ".dnet-calendar-day", ".dnet-calendar-day-content", ".dnet-calendar-footer", ".dnet-calendar-header-footer",
        ".dnet-datepicker-reset-button-wrapper", ".dnet-datepicker-reset-button", ".dnet-datepicker-actions", ".dnet-datepicker-action",
        ".dnet-datepickerweek-content", ".dnet-datepickerweekca-header", ".dnet-datepickerweekca-period-button", ".dnet-datepickerweekca-arrow",
        ".dnet-datepickerweekca-previous-button", ".dnet-datepickerweekca-next-button", ".dnet-datepickerweekca-content-header-item",
        ".dnet-datepickerweekca-day", ".dnet-datepickerweekca-day-content",
        ".dnet-timepicker-panel", ".dnet-timepicker-panel-header", ".dnet-timepicker-options", ".dnet-timepicker-option", ".dnet-timepicker-option svg",
        ".dnet-timepicker-actions", ".dnet-timepicker-action", ".dnet-timepicker-dial-display", ".dnet-timepicker-dial-field",
        ".dnet-timepicker-dial-separator", ".dnet-timepicker-dial-period", ".dnet-timepicker-dial-period-option", ".dnet-timepicker-dial-stage",
        ".dnet-timepicker-dial-face", ".dnet-timepicker-dial-hand", ".dnet-timepicker-dial-hand-line", ".dnet-timepicker-dial-selector",
        ".dnet-timepicker-dial-center", ".dnet-timepicker-dial-number", ".dnet-timepicker-dial-dot",
        ".header-preference-panel", ".header-preference-heading", ".header-preference-heading p", ".header-preference-heading h2",
        ".header-preference-options", ".header-preference-option", ".header-preference-option .dnet-button-wrapper", ".header-preference-language-code",
        ".header-preference-option-label", ".header-preference-selected", ".header-theme-icon", ".header-preference-footer", ".header-preference-footer .dnet-button",
        ".blg-advanced-filter-container", ".blg-adv-filter-form", ".blg-adv-filter-operator", ".blg-adv-filter-value", ".blg-adv-filter-condition",
        ".blg-adv-filter-additional-operator", ".blg-adv-filter-additional-value", ".blg-adv-filter-actions", ".blg-adv-filter-actions .dnet-button",
        ".dnet-image-editor", ".dnet-image-editor-header", ".dnet-image-editor-subtitle", ".dnet-image-editor-error", ".dnet-image-editor-toolbar",
        ".dnet-image-editor-toolbar .dnet-button", ".dnet-image-editor-button-content", ".dnet-image-editor .dnet-icon", ".dnet-image-editor .dnet-icon-text",
        ".dnet-image-editor-toolbar-end", ".dnet-image-editor-body", ".dnet-image-editor-stage", ".dnet-image-viewport", ".dnet-editing-image",
        ".dnet-editing-image-canvas", ".dnet-crop-container", ".dnet-crop-box-mask-top", ".dnet-crop-box-mask-bottom", ".dnet-crop-box-mask-left",
        ".dnet-crop-box-mask-right", ".dnet-crop-box", ".dnet-crop-box-dummy", ".dnet-crop-box-resizer", ".dnet-crop-box-size", ".dnet-image-editor-zoom",
        ".dnet-image-editor-zoom .dnet-button", ".dnet-image-editor-zoom-value", ".dnet-image-editor-panel", ".dnet-image-editor-section",
        ".dnet-image-editor-section-title", ".dnet-image-editor-preview", ".dnet-image-preview-canvas", ".dnet-image-editor-caption",
        ".dnet-image-editor-ratios", ".dnet-image-editor-ratios .dnet-chip-list", ".dnet-image-editor-ratios .dnet-chip", ".dnet-image-editor-fields",
        ".dnet-image-editor-field-label", ".dnet-image-editor-footer", ".dnet-image-editor-footer .dnet-button",
    ];

    public static TheoryData<string, string, string> Overlays()
    {
        var data = new TheoryData<string, string, string>();
        foreach (var theme in new[] { "light", "dark", "liquid-glass", "liquid-glass-dark" })
        foreach (var (page, action) in new[]
        {
            ("/Dialog", "click:#dialog-open"), ("/Toast", "click:#toast-show-stack"), ("/Toast", "click:#toast-show"),
            ("/Tooltip", "hover:#tooltip-basic-trigger"), ("/Tooltip", "hover:#tooltip-component-trigger"),
            ("/ConnectedPanel", "click:#connected-panel-trigger"), ("/FloatingPanel", "click:#floating-panel-open"),
            ("/Select", "click:#select-dependent .dnet-plain-select"),
            ("/Autocomplete", "click:#autocomplete-basic-input"), ("/Autocomplete", "click:#autocomplete-decorated-input"),
            ("/DatePicker", "click:#date-picker-single .date-picker-trigger"), ("/DatePicker", "click:#date-picker-range .date-picker-trigger"),
            ("/DatePicker", "click:#date-picker-week .mat-select"),
            ("/TimePicker", "click:#time-picker-dial .dnet-timepicker-icon-wrapper"), ("/TimePicker", "click:#time-picker-dial-12 .dnet-timepicker-icon-wrapper"),
            ("/TimePicker", "click:#time-picker-basic .dnet-timepicker-icon-wrapper"),
            ("/Localization", "click:#localization-date input"), ("/Localization", "click:#localization-time input"),
            ("/theming", "click:#theme-select .dnet-plain-select"),
            ("/Buttons", "click:#dnet-language-selector > button"), ("/Buttons", "click:#dnet-theme-selector > button"),
            ("/AdvancedFilteringExample", "click:.blg-adv-toggle-button"),
            ("/ImageEditor", "click:#image-editor-demo"),
        })
            data.Add(page, action, theme);
        return data;
    }

    [Theory]
    [ParityData(nameof(Overlays))]
    public async Task Overlays_compute_the_same_styles_as_Dnet_Blazor(string path, string action, string theme)
    {
        await using var s = await Showcase.OpenAsync(path, theme, "en");
        var blazor = await s.Page.Context.NewPageAsync();
        await OpenBlazorAsync(blazor, $"{BlazorUrl}{path}?theme={theme}&lang=en", theme);
        await blazor.EvaluateAsync("document.fonts.ready.then(() => true)");

        async Task Open(IPage page)
        {
            var target = action[(action.IndexOf(':') + 1)..];
            if (action.StartsWith("hover:", StringComparison.Ordinal)) await page.HoverAsync(target);
            else
            {
                await page.ClickAsync(target);
                // The trigger sits elsewhere in each app's shell: park the pointer so no overlay part is hovered by chance.
                await page.Mouse.MoveAsync(1, 1);
            }

            await page.Locator(".cdk-overlay-pane").First.WaitForAsync();
            if (path == "/ImageEditor") await page.Locator(".dnet-crop-container").WaitForAsync();   // the picture is decoded
            await page.WaitForTimeoutAsync(700);   // delayed tooltips, entry transitions
        }

        await Open(blazor);
        var overlaySelectors = path is "/Dialog" or "/FloatingPanel" or "/ConnectedPanel" or "/Select" or "/Autocomplete" or "/AdvancedFilteringExample" or "/ImageEditor"
            ? [.. OverlaySelectors, .. FormSelectors]
            : OverlaySelectors;
        var theirs = await Collect(blazor, ".cdk-overlay-container", overlaySelectors);
        await Open(s.Page);
        var ours = await Collect(s.Page, ".cdk-overlay-container", overlaySelectors);

        var differences = new StringBuilder();
        foreach (var selector in overlaySelectors)
        {
            var a = theirs[selector];
            var b = ours[selector];
            var virtualized = Virtualized.Contains(selector) && a.Count > 0 && b.Count >= a.Count;
            if (a.Count != b.Count && !virtualized)
            {
                differences.AppendLine($"{selector}: Dnet.Blazor has {a.Count}, Dnet.NetWasm has {b.Count}");
                continue;
            }

            for (var i = 0; i < a.Count; i++)
            foreach (var (prop, expected) in a[i])
            {
                // The progress bar runs a scaleX animation: its box depends on the time elapsed, not on styles.
                if (prop is "width" or "height" && selector == ".dnet-toast__progress-bar") continue;
                b[i].TryGetValue(prop, out var actual);
                if (expected != actual) differences.AppendLine($"{selector}[{i}] {prop}: Blazor '{expected}' vs NetWasm '{actual}'");
            }
        }

        var report = differences.ToString();
        if (report.Length > 0)
        {
            var dir = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/parity");
            Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(Path.Combine(dir, $"overlay-{path.Trim('/')}-{action.Replace(':', '-').Replace('#', '_')}-{theme}.txt"), report);
        }

        Assert.True(report.Length == 0, $"{path} {action} ({theme}) differs from Dnet.Blazor:\n{report}");
    }

    [Theory]
    [ParityData(nameof(Pages))]
    public async Task Components_compute_the_same_styles_as_Dnet_Blazor(string path, string theme)
    {
        await using var s = await Showcase.OpenAsync(path, theme, "en");

        var blazor = await s.Page.Context.NewPageAsync();
        await OpenBlazorAsync(blazor, $"{BlazorUrl}{path}?theme={theme}&lang=en", theme);
        await blazor.EvaluateAsync("document.fonts.ready.then(() => true)");
        await blazor.WaitForTimeoutAsync(500);
        var selectors = SelectorsFor(path);
        var theirs = await Collect(blazor, "main.dnet-desktop-content", selectors);

        // Both apps use the AdminLayout dashboard, so the content area has the same width.
        await s.Page.WaitForTimeoutAsync(500);
        var ours = await Collect(s.Page, "main.dnet-desktop-content", selectors);

        var differences = new StringBuilder();
        foreach (var selector in selectors)
        {
            var a = theirs[selector];
            var b = ours[selector];
            if (a.Count != b.Count)
            {
                differences.AppendLine($"{selector}: Dnet.Blazor has {a.Count}, Dnet.NetWasm has {b.Count}");
                continue;
            }

            for (var i = 0; i < a.Count; i++)
            foreach (var (prop, expected) in a[i])
            {
                b[i].TryGetValue(prop, out var actual);
                if (expected != actual) differences.AppendLine($"{selector}[{i}] {prop}: Blazor '{expected}' vs NetWasm '{actual}'");
            }
        }

        var report = differences.ToString();
        if (report.Length > 0)
        {
            var dir = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/parity");
            Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(Path.Combine(dir, $"{path.Trim('/')}-{theme}.txt"), report);
        }

        Assert.True(report.Length == 0, $"{path} ({theme}) differs from Dnet.Blazor:\n{report}");
    }

    // The AdminLayout dashboard: column, menu, header with its preference buttons, footer.
    private static readonly string[] ShellSelectors =
    [
        ".dnet-grid-container", ".dnet-left-column", ".dnet-aside", ".dnet-aside .dnet-navigation-row", ".dnet-aside-menu-button", ".dnet-aside nav",
        ".dnet-aside nav > ul", ".dnet-aside li", ".dnet-tree-cmp-link", ".dnet-tree-cmp-link > a", ".dnet-tree-cmp-link-indicator", ".dnet-menu-tile",
        ".dnet-menu-text", ".dnet-menu-img", ".dnet-menu-img span", ".collapse-sign", ".collapse-sign svg", ".positioning-helper", ".menu-item-parent", ".width-child",
        ".desktop-minify-menu", ".minifyme", ".minifyme svg", ".dnet-header", ".dnet-header-content-wrapper", ".dnet-header-menu-button", ".dnet-menu-button",
        ".dnet-header-content", ".dnet-desktop-header-content", ".dnet-dashboard-right-container", ".dnet-dashboard-preferences", ".dnet-dashboard-preference",
        ".dnet-dashboard-preference .dnet-button", ".dnet-dashboard-language-code", ".header-theme-icon", ".dnet-dashboard-user-data", ".dnet-dashboard-icon-wrapper",
        ".dnet-dashboard-icon", ".dnet-desktop-content", ".dnet-footer", ".dnet-footer-content", ".dnet-footer .widget", ".dnet-footer .btn", ".dnet-right-column",
    ];

    public static TheoryData<string, string> ShellStates()
    {
        var data = new TheoryData<string, string>();
        foreach (var theme in new[] { "light", "dark", "liquid-glass", "liquid-glass-dark" })
        foreach (var state in new[] { "initial", "group-open", "minified", "minified-hover", "narrow-menu" })
            data.Add(state, theme);
        return data;
    }

    [Theory]
    [ParityData(nameof(ShellStates))]
    public async Task The_dashboard_shell_computes_the_same_styles_as_Dnet_Blazor(string state, string theme)
    {
        var narrow = state == "narrow-menu";
        await using var s = await Showcase.OpenAsync("/Buttons", theme, "en", width: narrow ? 500 : 1280, height: 900);
        var blazor = await s.Page.Context.NewPageAsync();
        await OpenBlazorAsync(blazor, $"{BlazorUrl}/Buttons?theme={theme}&lang=en", theme);
        await blazor.EvaluateAsync("document.fonts.ready.then(() => true)");

        async Task Prepare(IPage page)
        {
            // Both apps keep the minified state in localStorage["DnetBlazor"]; start from the full menu.
            await page.EvaluateAsync("localStorage.removeItem('DnetBlazor')");
            await page.ReloadAsync();
            await page.Locator("main.dnet-desktop-content").WaitForAsync(new() { Timeout = 30_000 });
            await page.WaitForFunctionAsync($"document.documentElement.dataset.dnetTheme === '{(theme == "light" ? "" : theme)}'", null, new() { Timeout = 15_000 });
            await page.WaitForTimeoutAsync(1500);
            var groupLink = page.Locator(".dnet-aside nav > ul > li").Nth(3).Locator("> .dnet-tree-cmp-link > a");
            switch (state)
            {
                case "group-open":
                    await groupLink.ClickAsync();
                    break;
                case "minified":
                    await page.ClickAsync(".desktop-minify-menu");
                    break;
                case "minified-hover":
                    await page.ClickAsync(".desktop-minify-menu");
                    await page.Locator(".dnet-aside nav > ul > li").Nth(4).HoverAsync();
                    break;
                case "narrow-menu":
                    await page.ClickAsync(".dnet-header .dnet-menu-button");
                    break;
            }

            if (state != "minified-hover") await page.Mouse.MoveAsync(640, 450);
            await page.WaitForTimeoutAsync(700);
        }

        await Prepare(blazor);
        var theirs = await Collect(blazor, ".dnet-grid-container", ShellSelectors);
        await Prepare(s.Page);
        var ours = await Collect(s.Page, ".dnet-grid-container", ShellSelectors);

        var differences = new StringBuilder();
        foreach (var selector in ShellSelectors)
        {
            var a = theirs[selector];
            var b = ours[selector];
            if (a.Count != b.Count)
            {
                differences.AppendLine($"{selector}: Dnet.Blazor has {a.Count}, Dnet.NetWasm has {b.Count}");
                continue;
            }

            for (var i = 0; i < a.Count; i++)
            foreach (var (prop, expected) in a[i])
            {
                b[i].TryGetValue(prop, out var actual);
                if (expected != actual) differences.AppendLine($"{selector}[{i}] {prop}: Blazor '{expected}' vs NetWasm '{actual}'");
            }
        }

        var report = differences.ToString();
        if (report.Length > 0)
        {
            var dir = Path.Combine(ShowcaseServer.FindRoot(), "artifacts/parity");
            Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(Path.Combine(dir, $"shell-{state}-{theme}.txt"), report);
        }

        Assert.True(report.Length == 0, $"Shell {state} ({theme}) differs from Dnet.Blazor:\n{report}");
    }

    // The Blazor sample applies the theme after its first render; on a cold WASM start that can take a
    // while, so wait once more after a reload before giving up.
    private static async Task OpenBlazorAsync(IPage page, string url, string theme)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await page.GotoAsync(url);
                await page.Locator("main.dnet-desktop-content").WaitForAsync(new() { Timeout = 30_000 });
                // The sample applies light as an empty data-dnet-theme.
                var expected = theme == "light" ? "" : theme;
                await page.WaitForFunctionAsync($"document.documentElement.dataset.dnetTheme === '{expected}'", null, new() { Timeout = 15_000 });
                return;
            }
            catch (TimeoutException) when (attempt == 0)
            {
            }
        }
    }

    private static Task<Dictionary<string, List<Dictionary<string, string>>>> Collect(IPage page, string container) =>
        Collect(page, container, Selectors);

    private static async Task<Dictionary<string, List<Dictionary<string, string>>>> Collect(IPage page, string container, string[] selectors)
    {
        var json = await page.EvaluateAsync<string>(Script, new object[] { container, selectors });
        return JsonSerializer.Deserialize<Dictionary<string, List<Dictionary<string, string>>>>(json)!;
    }
}
