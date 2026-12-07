using Dnet.NetWasm.Components.AdminLayout;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Enums;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Interfaces;
using Dnet.NetWasm.Components.AdminLayout.Infrastructure.Models;
using Dnet.NetWasm.Components.AdminLayout.Menu;
using NetWasm.UI.Dom;
using NetWasm.UI.Routing;

namespace Dnet.NetWasm.UnitTests;

/// <summary>
/// Dnet.Blazor has no AdminLayout tests; these cases come from its source and from the Blazor sample's MainLayout, observed in
/// the running sample (classes, NavLink classes and aria-current, the stored JSON, what a message changes).
/// </summary>
public class AdminLayoutTests
{
    private const string Stored = "{\"currentUser\":null,\"rights\":null,\"isMinified\":false}";
    private const string StoredMinified = "{\"currentUser\":null,\"rights\":null,\"isMinified\":true}";

    // The layout is mounted after the window size is set, as it reads the width when it mounts.
    private sealed class Host(Func<Node> build) : Component
    {
        public Signal<bool> Shown { get; } = new(false);

        protected override Node Build() => Div(When(() => Shown.Value, build, () => Span()));
    }

    private sealed class CountingMessages : IThemeMessageService<ThemeConfigData>
    {
        private Action<ActionMessage<ThemeConfigData>>? handlers;

        public int Subscribers => handlers?.GetInvocationList().Length ?? 0;

        public event Action<ActionMessage<ThemeConfigData>>? OnMessage
        {
            add => handlers += value;
            remove => handlers -= value;
        }

        public void SendMessage(ActionMessage<ThemeConfigData> actionMessage) => handlers?.Invoke(actionMessage);
    }

    private static List<NavigationMenu> Menus() =>
    [
        new() { Link = "/", Text = "Home", IconClass = "blg-menu-img blg-icon-dashboard", Children = [], IsNode = true, HasImage = true },
        new() { Link = "/Buttons", Text = "Buttons", MinifiedText = "Bt", Children = [], IsNode = true },
        new()
        {
            Link = "/BlGrid", Text = "BlGrid", MinifiedText = "Blg", IsNode = true, HasImage = true,
            Children = [new() { Link = "/BlGrid", Text = "Complex example", Children = [] }, new() { Link = "/FilteringExample", Text = "Filtering Example", Children = [] }],
        },
        new() { Link = "/theming", Text = "Theming", MinifiedText = "Th", Children = [], IsNode = true },
    ];

    // The Blazor sample's MainLayout.
    private static DesktopLayout Layout(Prop<bool>? showMinifier = null, Prop<bool>? isMinified = null, Prop<bool>? headerHidden = null) => new()
    {
        IsLeftColumnHidden = false, IsRightColumnHidden = true, IsFooterHidden = false, IsHeaderHidden = headerHidden ?? false,
        ShowMinifier = showMinifier ?? true, IsMinified = isMinified ?? false, IsDesktopMode = true,
        Attributes = [Style("--dnet-dash-header-height:65px;")],
        ChildContent = new Slot(() => Spread(
            new DesktopLeftColumn
            {
                ChildContent = new Slot(() => new DesktopNavigation
                {
                    MenuChildContent = new Slot(() => new DesktopNavigationMenu { Menus = Menus() }.Render()),
                    MinifierChildContent = new Slot(() => new DesktopMinifyMenu().Render()),
                }.Render()),
            },
            new DesktopHeader { ChildContent = new Slot(() => Span(Class("header-text"), "Header")) },
            new DesktopContent { ChildContent = new Slot(() => P(Class("page"), "Page")) },
            new DesktopFooter { ChildContent = new Slot(() => Span("2023 © Datalnet")) },
            new DesktopRightColumn())),
    };

    private static TestRenderer Render(Func<Node> build, int windowWidth = 1280, Services? services = null, string path = "/Buttons")
    {
        var host = new Host(build);
        var r = TestRenderer.Render(host, services ?? new Services().AddDnet());
        // Installed after the renderer, which belongs to the app the router is installed for.
        Router.Reset();
        Router.Install(new MemoryHistory(path), "/");
        r.Viewport = new Rect(0, 0, windowWidth, 800);
        host.Shown.Value = true;
        Scheduler.Flush();
        return r;
    }

    private static void Report(TestRenderer r, string stored)
    {
        r.Dispatch(r.Find("dnet-local-storage"), new DomEvent("change", value: stored));
        Scheduler.Flush();
    }

    private static string GridClass(TestRenderer r) => r.Find(".dnet-grid-container").GetAttribute("class")!;

    // Document order: Home, Buttons, BlGrid, its two children, Theming.
    private static TestElement Item(TestRenderer r, int index) => r.FindAll("li")[index];

    private static TestElement MainLink(TestElement item) => item.FindAll(".dnet-tree-cmp-link")[0].Find("a");

    [Fact]
    public void Renders_the_dashboard_and_stores_the_parameter_when_nothing_is_stored()
    {
        try
        {
            using var r = Render(() => Layout().Render());

            var grid = r.Find(".dnet-grid-container");
            Assert.Equal("dnet-grid-container  hidden-right-column desktop-layout", grid.GetAttribute("class"));
            Assert.Equal("--dnet-dash-header-height:65px;", grid.GetAttribute("style"));
            Assert.Single(r.FindAll(".dnet-left-column aside.dnet-aside .company-content .dnet-aside-menu-button button.dnet-menu-button"));
            Assert.Equal("X", r.Find(".dnet-aside-menu-button button").Text.Trim());
            Assert.Equal(6, r.FindAll(".dnet-aside .dnet-navigation-flex nav ul li").Count);
            Assert.Single(r.FindAll(".minifier-content .desktop-minify-menu .minifyme .img-container svg"));
            var menuButton = r.Find(".dnet-header .dnet-header-menu-button button");
            Assert.Equal("button", menuButton.GetAttribute("type"));
            Assert.Equal("Abrir menú de navegación", menuButton.GetAttribute("aria-label"));
            Assert.Equal("Header", r.Find(".dnet-header .dnet-header-content .header-text").Text);
            Assert.Equal("Page", r.Find("main.dnet-desktop-content .page").Text);
            Assert.Equal("2023 © Datalnet", r.Find("footer.dnet-footer .dnet-footer-content span").Text);
            Assert.Single(r.FindAll(".dnet-right-column"));

            var storage = r.Find("dnet-local-storage");
            Assert.True(storage.HasAttribute("hidden"));
            Assert.Equal("DnetBlazor", storage.GetAttribute("data-key"));
            Assert.False(storage.HasAttribute("data-value"));

            Report(r, "");
            Assert.Equal(Stored, r.Find("dnet-local-storage").GetAttribute("data-value"));
            Assert.Equal("dnet-grid-container  hidden-right-column desktop-layout", GridClass(r));
        }
        finally
        {
            Router.Reset();
        }
    }

    [Fact]
    public void The_stored_state_applies_when_the_minifier_shows_otherwise_the_parameter_is_stored()
    {
        try
        {
            using (var r = Render(() => Layout().Render()))
            {
                Report(r, StoredMinified);
                Assert.Equal("dnet-grid-container  minified hidden-right-column desktop-layout", GridClass(r));
                Assert.False(r.Find("dnet-local-storage").HasAttribute("data-value"));
            }

            using (var r = Render(() => Layout(showMinifier: false, isMinified: true).Render()))
            {
                Assert.Equal("dnet-grid-container  minified hidden-right-column desktop-layout hidden-minifier", GridClass(r));
                Report(r, Stored);
                Assert.Equal("dnet-grid-container  minified hidden-right-column desktop-layout hidden-minifier", GridClass(r));
                Assert.Equal(StoredMinified, r.Find("dnet-local-storage").GetAttribute("data-value"));

                // The minifier does nothing while the layout hides it.
                r.Click(r.Find(".desktop-minify-menu"));
                Scheduler.Flush();
                Assert.Contains(" minified", GridClass(r));
            }
        }
        finally
        {
            Router.Reset();
        }
    }

    [Fact]
    public void Menu_entries_render_as_in_the_sample_and_links_follow_the_route()
    {
        try
        {
            using var r = Render(() => Layout().Render());
            Report(r, Stored);

            var home = Item(r, 0);
            Assert.Equal("dnet-tree-cmp-link", home.FindAll(".dnet-tree-cmp-link")[0].GetAttribute("class"));
            var homeLink = MainLink(home);
            Assert.Equal("/", homeLink.GetAttribute("href"));
            Assert.Equal("has-image", homeLink.GetAttribute("class"));
            Assert.False(homeLink.HasAttribute("aria-current"));
            Assert.Equal("dnet-tree-cmp-link-indicator no-minified", homeLink.Find("div").GetAttribute("class"));
            Assert.Equal("blg-menu-img blg-icon-dashboard", homeLink.Find(".dnet-menu-img span").GetAttribute("class"));
            Assert.Equal("Home", homeLink.Find(".dnet-menu-text").Text);
            var helper = home.Find(".positioning-helper");
            Assert.Equal("positioning-helper", helper.GetAttribute("class"));
            Assert.Equal("top: ; left: ", helper.GetAttribute("style"));
            // The flyout's link matches by prefix, and "/" matches every path, as Blazor's NavLink.
            Assert.Equal("active", helper.Find("a").GetAttribute("class"));
            Assert.Equal("page", helper.Find("a").GetAttribute("aria-current"));
            Assert.Equal("Home", helper.Find(".menu-item-parent").Text);

            var buttons = MainLink(Item(r, 1));
            Assert.Equal("dnet-tree-cmp-link no-image", Item(r, 1).FindAll(".dnet-tree-cmp-link")[0].GetAttribute("class"));
            Assert.Equal(" active", buttons.GetAttribute("class"));
            Assert.Equal("page", buttons.GetAttribute("aria-current"));
            Assert.Equal("Bt", buttons.Find(".dnet-menu-tile").Text);
            Assert.Equal("true", buttons.Find(".dnet-menu-tile").GetAttribute("aria-hidden"));
            Assert.Equal("Buttons", buttons.Find(".dnet-menu-text").Text);

            var theming = MainLink(Item(r, 5));
            Assert.Equal("", theming.GetAttribute("class"));
            Assert.False(Item(r, 5).Find(".positioning-helper a").HasAttribute("class"));

            var blGrid = Item(r, 2);
            var toggle = MainLink(blGrid);
            Assert.False(toggle.HasAttribute("href"));
            Assert.False(toggle.HasAttribute("class"));
            Assert.Equal("dnet-tree-cmp-link-indicator", toggle.Find("div").GetAttribute("class"));
            Assert.Equal("Blg", toggle.Find(".dnet-menu-tile").Text);
            Assert.Equal("BlGrid", toggle.Find(".dnet-menu-text").Text);
            Assert.Equal("bi bi-chevron-right", toggle.Find("b.collapse-sign svg").GetAttribute("class"));
            Assert.Equal("BlGrid", blGrid.Find(".positioning-helper .menu-item-parent").Text);
            Assert.Equal(2, blGrid.FindAll(".positioning-helper ul.width-child li").Count);
            var child = MainLink(Item(r, 3));
            Assert.Equal("/BlGrid", child.GetAttribute("href"));
            Assert.Equal("dnet-tree-cmp-link-indicator no-minified", child.Find("div").GetAttribute("class"));
            Assert.Empty(child.FindAll(".dnet-menu-tile"));
            Assert.Equal("Complex example", child.Find(".dnet-menu-text").Text);
            Assert.Empty(Item(r, 3).Find(".positioning-helper a").FindAll("span"));

            // A plain click routes in the app; the active link follows.
            r.Click(theming);
            Scheduler.Flush();
            Assert.Equal("/theming", Router.Current!.PathName);
            Assert.Equal(" active", MainLink(Item(r, 5)).GetAttribute("class"));
            Assert.Equal("", MainLink(Item(r, 1)).GetAttribute("class"));
            Assert.False(MainLink(Item(r, 1)).HasAttribute("aria-current"));
        }
        finally
        {
            Router.Reset();
        }
    }

    [Fact]
    public void Minifying_shows_the_short_texts_and_keeps_an_open_group_as_Dnet_Blazor_does()
    {
        try
        {
            using var r = Render(() => Layout().Render());
            Report(r, Stored);

            r.Click(MainLink(Item(r, 2)));
            Scheduler.Flush();
            var blGrid = Item(r, 2);
            Assert.Equal("bi bi-chevron-down", MainLink(blGrid).Find("b svg").GetAttribute("class"));
            Assert.Equal("positioning-helper open", blGrid.Find(".positioning-helper").GetAttribute("class"));
            Assert.Empty(blGrid.FindAll(".positioning-helper .menu-item-parent"));

            r.Click(r.Find(".desktop-minify-menu"));
            Scheduler.Flush();
            Assert.Equal("dnet-grid-container  minified hidden-right-column desktop-layout", GridClass(r));
            Assert.Equal(StoredMinified, r.Find("dnet-local-storage").GetAttribute("data-value"));
            blGrid = Item(r, 2);
            // The message resets the toggle; the group stays open on a desktop-wide window.
            Assert.Equal("bi bi-chevron-right", MainLink(blGrid).Find("b svg").GetAttribute("class"));
            Assert.Equal("positioning-helper open", blGrid.Find(".positioning-helper").GetAttribute("class"));
            Assert.Empty(MainLink(blGrid).FindAll(".dnet-menu-tile"));
            Assert.Equal("Blg", MainLink(blGrid).Find(".dnet-menu-text").Text);
            var buttons = MainLink(Item(r, 1));
            Assert.Equal("dnet-tree-cmp-link-indicator yes-minified", buttons.Find("div").GetAttribute("class"));
            Assert.Empty(buttons.FindAll(".dnet-menu-tile"));
            Assert.Equal("Bt", buttons.Find(".dnet-menu-text").Text);
            Assert.Equal("", MainLink(Item(r, 0)).Find(".dnet-menu-text").Text);
            var child = MainLink(Item(r, 3));
            Assert.Equal("dnet-tree-cmp-link-indicator no-minified", child.Find("div").GetAttribute("class"));
            Assert.Equal("Complex example", child.Find(".dnet-menu-text").Text);

            // A group does not toggle while minified.
            r.Click(MainLink(Item(r, 2)));
            Scheduler.Flush();
            Assert.Equal("bi bi-chevron-right", MainLink(Item(r, 2)).Find("b svg").GetAttribute("class"));

            r.Click(r.Find(".desktop-minify-menu"));
            Scheduler.Flush();
            Assert.Equal("dnet-grid-container  hidden-right-column desktop-layout", GridClass(r));
            Assert.Equal(Stored, r.Find("dnet-local-storage").GetAttribute("data-value"));
            Assert.Equal("BlGrid", MainLink(Item(r, 2)).Find(".dnet-menu-text").Text);
        }
        finally
        {
            Router.Reset();
        }
    }

    [Fact]
    public void Narrow_windows_open_and_close_the_navigation_and_a_link_closes_open_groups()
    {
        try
        {
            using var r = Render(() => Layout().Render(), windowWidth: 500);
            Report(r, Stored);

            r.Click(r.Find(".dnet-header .dnet-menu-button"));
            Scheduler.Flush();
            Assert.Equal("dnet-grid-container  responsive-menu hidden-right-column desktop-layout", GridClass(r));
            r.Click(r.Find(".dnet-aside .dnet-menu-button"));
            Scheduler.Flush();
            Assert.Equal("dnet-grid-container  hidden-right-column desktop-layout", GridClass(r));

            r.Click(r.Find(".dnet-header .dnet-menu-button"));
            r.Click(MainLink(Item(r, 2)));
            Scheduler.Flush();
            Assert.Equal("positioning-helper open", Item(r, 2).Find(".positioning-helper").GetAttribute("class"));
            r.Click(MainLink(Item(r, 3)));
            Scheduler.Flush();
            Assert.Equal("/BlGrid", Router.Current!.PathName);
            Assert.Equal("dnet-grid-container  hidden-right-column desktop-layout", GridClass(r));
            Assert.Equal("positioning-helper", Item(r, 2).Find(".positioning-helper").GetAttribute("class"));
            Assert.Equal("bi bi-chevron-right", MainLink(Item(r, 2)).Find("b svg").GetAttribute("class"));
        }
        finally
        {
            Router.Reset();
        }
    }

    [Fact]
    public void Pointer_over_an_entry_places_its_flyout_beside_it()
    {
        try
        {
            using var r = Render(() => Layout().Render());
            var blGrid = Item(r, 2);
            r.SetRect(blGrid, new Rect(0, 199, 270, 38));
            r.Dispatch(blGrid, new DomEvent("mouseover"));
            Scheduler.Flush();
            Assert.Equal("top: 199px; left: 270px", Item(r, 2).Find(".positioning-helper").GetAttribute("style"));

            // A child entry is placed by its offset from the parent's flyout.
            r.SetRect(Item(r, 2).Find(".positioning-helper"), new Rect(60, 199, 249, 120));
            r.SetRect(Item(r, 4), new Rect(60, 237.4, 249, 38));
            r.Dispatch(Item(r, 4), new DomEvent("mouseover"));
            Scheduler.Flush();
            Assert.Equal("top: 38px; left: 249px", Item(r, 4).Find(".positioning-helper").GetAttribute("style"));
        }
        finally
        {
            Router.Reset();
        }
    }

    [Fact]
    public void Messages_from_the_app_and_changed_parameters_set_the_layout_state()
    {
        try
        {
            var headerHidden = new Signal<bool>(false);
            var messages = new Dnet.NetWasm.Components.AdminLayout.Infrastructure.Services.ThemeMessageService<ThemeConfigData>();
            var services = new Services().AddDnet().Add<IThemeMessageService<ThemeConfigData>>(messages);
            using var r = Render(() => Layout(headerHidden: new(() => headerHidden.Value)).Render(), services: services);
            Report(r, StoredMinified);

            headerHidden.Value = true;
            Scheduler.Flush();
            Assert.Equal("dnet-grid-container  minified hidden-header hidden-right-column desktop-layout", GridClass(r));

            // The sample's SetupTheme message: a fixed header and column, no minifier. The stored state still applies.
            messages.SendMessage(new ActionMessage<ThemeConfigData>
            {
                Emitter = ThemeMessageEmitter.DefaultComponent,
                Data = new ThemeConfigData { IsLeftColumnFixed = true, IsHeaderFixed = true, ShowMinifier = false },
            });
            Scheduler.Flush();
            Assert.Equal("dnet-grid-container  minified hidden-right-column desktop-layout fixed-left-column fixed-header hidden-minifier", GridClass(r));

            // Hiding the column clears the minified state; a hidden header is not fixed.
            messages.SendMessage(new ActionMessage<ThemeConfigData>
            {
                Emitter = ThemeMessageEmitter.DefaultComponent,
                Data = new ThemeConfigData { IsLeftColumnHidden = true, IsLeftColumnFixed = true, IsHeaderHidden = true, IsHeaderFixed = true, IsDesktopMode = false },
            });
            Scheduler.Flush();
            Assert.Equal("dnet-grid-container  hidden-header hidden-lateral-columns", GridClass(r));
        }
        finally
        {
            Router.Reset();
        }
    }

    [Fact]
    public void Components_stop_listening_to_messages_when_removed()
    {
        try
        {
            var counting = new CountingMessages();
            var services = new Services().AddDnet().Add<IThemeMessageService<ThemeConfigData>>(counting);
            var r = Render(() => Layout().Render(), services: services);
            // The layout, and per entry its tree and its link (six entries).
            Assert.Equal(1 + 6 * 2, counting.Subscribers);
            r.Dispose();
            Assert.Equal(0, counting.Subscribers);
        }
        finally
        {
            Router.Reset();
        }
    }

    [Fact]
    public void The_stored_JSON_is_read_and_written_in_Dnet_Blazors_format()
    {
        Assert.Null(LayoutStorage.ReadMinified(null));
        Assert.Null(LayoutStorage.ReadMinified(""));
        Assert.Null(LayoutStorage.ReadMinified("null"));
        Assert.True(LayoutStorage.ReadMinified(StoredMinified));
        Assert.False(LayoutStorage.ReadMinified(Stored));
        Assert.True(LayoutStorage.ReadMinified("{\"CurrentUser\":{\"UserName\":\"a\"},\"IsMinified\" : true}"));
        Assert.False(LayoutStorage.ReadMinified("{}"));
        Assert.Equal(Stored, LayoutStorage.Write(false));
        Assert.Equal(StoredMinified, LayoutStorage.Write(true));
    }
}
