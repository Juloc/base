using System.Diagnostics;
using System.Net.WebSockets;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using Base.Service;
using Base.Ui;
using Microsoft.Extensions.DependencyInjection;

namespace Base.Tests;

/// <summary>
/// The soft page change in a real browser (decision 880): back and forward return to the same list at the same place, and a browser without the Navigation API or without <c>moveBefore</c> still works. The app is the
/// start app with the catalogue's demo bar, listening on a free port of this machine; the browser is the headless Chromium of the machine (<c>WALK_CHROME</c>, as the walkthrough finds it), and without one the tests skip.
/// </summary>
public partial class SoftNavBrowserTests
{
    private const string Demo = "/base/catalog/bar";
    private const string Second = "a[href=\"/base/catalog/bar?p=2\"]";

    [Fact]
    public async Task Back_and_forward_return_to_the_same_list_at_the_same_place()
    {
        await using var page = await Page.OpenAsync();
        foreach (var (address, first, place) in new[] { (Demo, "row 1", 600), (Demo + "?q=2", "row 2", 250) })
        {
            await page.GoAsync(address);
            await page.MarkAsync();
            await page.ScrollAsync(place);
            await page.ClickAsync(Second);
            await page.AtAsync(Demo + "?p=2", "Second list", 0);
            await page.ScrollAsync(300);
            await page.RunAsync("history.back()");
            await page.AtAsync(address, "First list", place);
            Assert.EndsWith(first, await page.TextAsync("document.querySelector('#bar-list > li .row-title, #bar-list > li').textContent.trim()"));        // the filter of the address holds
            await page.RunAsync("history.forward()");
            await page.AtAsync(Demo + "?p=2", "Second list", 300);
            await page.RunAsync("history.back()");
            await page.AtAsync(address, "First list", place);
            Assert.True(await page.SameDocumentAsync(), "every one of these changes was soft");
        }
        page.AssertQuiet();
    }

    [Fact]
    public async Task Without_the_navigation_api_the_links_and_back_load_plainly_and_the_bar_starts()
    {
        await using var page = await Page.OpenAsync("Object.defineProperty(window, 'navigation', { value: undefined, configurable: true });");
        await page.GoAsync(Demo);
        Assert.Equal("undefined", await page.TextAsync("typeof window.navigation"));
        await page.MarkAsync();
        await page.ClickAsync(Second);
        await page.AtAsync(Demo + "?p=2", "Second list", 0);
        Assert.False(await page.SameDocumentAsync(), "a plain load");
        await page.RunAsync("history.back()");
        await page.AtAsync(Demo, "First list", 0);
        page.AssertQuiet();
    }

    [Fact]
    public async Task Without_move_before_the_living_element_survives_the_change()
    {
        await using var page = await Page.OpenAsync("for (const type of [Element, Document, DocumentFragment]) delete type.prototype.moveBefore;");
        await page.GoAsync(Demo);
        Assert.Equal("undefined", await page.TextAsync("typeof document.body.moveBefore"));
        await page.MarkAsync();
        await page.RunAsync("window.__bar = document.querySelector('b-bardemo')");
        await page.ClickAsync(Second);
        await page.AtAsync(Demo + "?p=2", "Second list", 0);
        await page.RunAsync("history.back()");
        await page.AtAsync(Demo, "First list", 0);
        Assert.True(await page.SameDocumentAsync());
        Assert.Equal("true", await page.TextAsync("String(window.__bar === document.querySelector('b-bardemo') && document.querySelectorAll('b-bardemo').length === 1)"));
        // its number goes on: the element was not made again
        var was = int.Parse(await page.TextAsync("document.querySelector('.bar-demo-n').textContent"), System.Globalization.CultureInfo.InvariantCulture);
        await page.UntilAsync("Number(document.querySelector('.bar-demo-n').textContent) > " + was);
        page.AssertQuiet();
    }

    /// <summary>
    /// Every page of the base, of its catalogue and of the start app that has an address of its own loads without a script error, wide and on a phone, before a change goes into dev (the walkthrough says so for every app,
    /// but only at night). A broken module of a part shows here at once: the catalogue draws every part, the start app has the lists. A new page is in it by itself.
    /// </summary>
    [Fact]
    public async Task No_page_throws_a_script_error_while_it_loads()
    {
        var routes = new[] { typeof(Base.Ui.Page).Assembly, typeof(Base.Web.BaseApp).Assembly, typeof(StartApp.StartAppHost).Assembly }
            .SelectMany(a => a.GetTypes()).Select(t => t.GetCustomAttribute<PageAttribute>()).OfType<PageAttribute>()
            .Where(p => !p.PostOnly && !p.Route.Contains('{')).Select(p => p.Route).Distinct().Order(StringComparer.Ordinal).ToArray();
        Assert.Contains("/", routes);          // the start app's list
        Assert.Contains("/base/catalog", routes);
        await using var page = await Page.OpenAsync(role: "admin");
        await page.SeedAsync();
        foreach (var width in new[] { 1440, 375 })
        {
            await page.WidthAsync(width);
            foreach (var route in routes) await page.LoadAsync(route, width);
        }
        page.AssertNoScriptError();
    }

    /// <summary>More tabs than fit (a person with seventeen areas): a key stands at the end where more follows, it and the wheel lead to the last tab, and at the end the page scrolls on (decision 1087).</summary>
    [Fact]
    public async Task A_long_row_of_tabs_is_walked_with_its_keys_and_the_wheel()
    {
        const string Bar = "document.querySelector('.swipe-end').parentElement.querySelector(':scope > .tabbar.swipe')";
        static string Key(int step) => $"getComputedStyle({Bar}.parentElement.querySelector(':scope > .swipe-end[data-step=\"{step}\"]')).visibility === 'visible'";
        await using var page = await Page.OpenAsync(role: "admin");
        await page.WidthAsync(1440);
        await page.LoadAsync("/base/catalog?only=title-tabs", 1440);
        await page.UntilAsync("!!customElements.get('b-swipe') && document.fonts.status === 'loaded'");
        Assert.False(await page.IsAsync(Key(1)), "what fits has no keys");
        await page.LoadAsync("/base/catalog?only=row-ends", 1440);
        await page.UntilAsync(Key(1));
        Assert.False(await page.IsAsync(Key(-1)), "at the start nothing lies before");
        await page.RunAsync($"{Bar}.parentElement.querySelector(':scope > .swipe-end[data-step=\"1\"]').click()");
        await page.UntilAsync($"{Bar}.scrollLeft > 200 && {Key(-1)}");
        const string Wheel = "!" + Bar + ".firstElementChild.dispatchEvent(new WheelEvent('wheel', { deltaY: 9000, bubbles: true, cancelable: true }))";
        await page.UntilAsync($"({Wheel}, !{Bar}.classList.contains('more-right'))");
        Assert.False(await page.IsAsync(Wheel), "at the end the wheel belongs to the page again");
        // a phone has the keys too, so a person sees that there is more (decision 1091)
        await page.WidthAsync(390);
        await page.LoadAsync("/base/catalog?only=row-ends", 390);
        await page.UntilAsync(Key(1));
        // a row of another width shows its chosen item again (a turned phone, a switched device view), without a reload, and back
        const string Chosen = "(() => { const row = " + Bar + ", a = row.querySelector('[aria-current]').getBoundingClientRect(), b = row.getBoundingClientRect(); return a.left >= b.left - 1 && a.right <= b.right + 1; })()";
        await page.WidthAsync(1440);
        await page.RunAsync($"{{ const tabs = {Bar}.querySelectorAll(':scope > a'); tabs.forEach((t) => t.removeAttribute('aria-current')); tabs[8].setAttribute('aria-current', 'page'); }}");
        await page.WidthAsync(390);
        await page.UntilAsync(Chosen);
        await page.WidthAsync(1440);
        await page.UntilAsync(Chosen);
        page.AssertNoScriptError();
    }

    /// <summary>The line between the list and the entry: dragged and moved by keys, held in its limits, remembered, and there again after a reload before anything else (decision 1008).</summary>
    [Theory]
    [InlineData("side", "ArrowLeft", "ArrowRight", 320, 480)]
    [InlineData("below", "ArrowUp", "ArrowDown", 200, 200)]
    public async Task The_divider_is_dragged_moved_by_keys_and_remembered(string way, string back, string on, int least, int other)
    {
        const string Divider = "document.querySelector('.split-divider')";
        await using var page = await Page.OpenAsync(role: "admin");
        await page.WidthAsync(1440);
        await page.LoadAsync("/base/catalog/long-split?divider=" + way, 1440);
        await page.UntilAsync($"{Divider} && {Divider}.getAttribute('aria-valuenow')");
        var now = $"String(Math.round(document.querySelector('.split-side').getBoundingClientRect().{(way == "side" ? "width" : "height")}))";
        async Task<int> Now() => int.Parse(await page.TextAsync(now), System.Globalization.CultureInfo.InvariantCulture);
        Task Key(string key, bool shift = false) => page.RunAsync($"{Divider}.dispatchEvent(new KeyboardEvent('keydown', {{ key: '{key}', shiftKey: {(shift ? "true" : "false")}, bubbles: true, cancelable: true }}))");
        var start = await Now();
        await Key(on);
        Assert.Equal(start + 16, await Now());
        await Key(back, shift: true);
        Assert.Equal(Math.Max(least, start + 16 - 64), await Now());
        await Key("Home");
        Assert.Equal(least, await Now());
        await Key("End");
        var most = await Now();
        Assert.Equal(await page.TextAsync($"{Divider}.getAttribute('aria-valuemax')"), most.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(await page.IsAsync($"document.querySelector('.split-entry').getBoundingClientRect().{(way == "side" ? "width" : "height")} >= {other - 1}"));
        await Key("Enter");
        Assert.Equal(start, await Now());
        await page.DragAsync(".split-divider", way == "side" ? 100 : 0, way == "side" ? 0 : 60);
        var kept = await Now();
        Assert.InRange(kept, start + (way == "side" ? 98 : 58), start + (way == "side" ? 102 : 62));
        await page.LoadAsync("/base/catalog/long-split?divider=" + way, 1440);
        Assert.Equal(kept, await Now());
        await page.WidthAsync(1280);          // a smaller window: the limits hold and the kept size stays
        await page.UntilAsync($"Number({Divider}.getAttribute('aria-valuemax')) >= Number({Divider}.getAttribute('aria-valuenow'))");
        Assert.Equal(kept.ToString(System.Globalization.CultureInfo.InvariantCulture), await page.TextAsync($"localStorage.getItem('base.split.size.{way}')"));
        await page.RunAsync($"{Divider}.dispatchEvent(new MouseEvent('dblclick', {{ bubbles: true }}))");
        Assert.Equal("null", await page.TextAsync($"String(localStorage.getItem('base.split.size.{way}'))"));
        Assert.True(await page.IsAsync("document.documentElement.scrollWidth <= innerWidth"));
        page.AssertNoScriptError();
    }

    /// <summary>The open look (decision 1035): the list's title, bar and first row stand at the same place with and without an opened entry, beside and below, and the list's side has nothing past it at 320 px.</summary>
    [Fact]
    public async Task The_open_look_keeps_the_list_where_it_is_with_and_without_an_entry()
    {
        const string Where = "['.split-side > .split-title', '.split-side > .split-bar', '.split-side .split-list a.row'].map((s) => { const r = document.querySelector(s).getBoundingClientRect(); return [r.x, r.y, r.width, r.height].map(Math.round).join(' '); }).join(' | ')";
        const string Over = "String((() => { const box = document.querySelector('.split-side > .split-scroll'); return box.scrollWidth - box.clientWidth; })())";
        await using var page = await Page.OpenAsync(role: "admin");
        foreach (var width in new[] { 1440, 2560 })
        {
            await page.WidthAsync(width);
            foreach (var way in new[] { "", "&below=1" })
            {
                await page.LoadAsync("/base/catalog/mail-split?m=0" + way, width);
                var alone = await page.TextAsync(Where);
                await page.LoadAsync("/base/catalog/mail-split?m=3" + way, width);
                Assert.Equal(alone, await page.TextAsync(Where));
            }
        }
        await page.WidthAsync(1440);
        await page.LoadAsync("/base/catalog/mail-split?m=3", 1440);
        await page.RunAsync("document.documentElement.style.setProperty('--split-side', '320px')");
        Assert.Equal("320", await page.TextAsync("String(Math.round(document.querySelector('.split-side').getBoundingClientRect().width))"));
        Assert.Equal("0", await page.TextAsync(Over));
        await page.WidthAsync(320);
        await page.LoadAsync("/base/catalog/mail-split", 320);
        Assert.True(await page.IsAsync("document.querySelector('.split-side').offsetHeight > 0 && document.querySelector('.split-entry').offsetHeight === 0"), "the list's page shows the list");
        Assert.True(await page.IsAsync("document.documentElement.scrollWidth <= innerWidth"));
        Assert.Equal("0", await page.TextAsync(Over));
        page.AssertNoScriptError();
    }

    /// <summary>A swipe on a row with a finger (<c>RowGestures</c>): far enough it sends the selection form with the action and that row, a short pull goes back, a finger from the window's edge does nothing and the list still scrolls up and down.</summary>
    [Fact]
    public async Task A_swipe_sends_the_selection_form_and_leaves_the_edge_and_scrolling_alone()
    {
        const string Row = "document.querySelector('.split-list li:has(> .rg-tick)')";
        const string Moved = "String(" + Row + ".querySelector('.row').style.translate) + '|' + location.search";
        await using var page = await Page.OpenAsync(role: "admin");
        await page.WidthAsync(375);
        await page.TouchAsync();
        await page.LoadAsync("/base/catalog/mail-split", 375);
        await page.UntilAsync("customElements.get('b-rowgestures')");
        var y = int.Parse(await page.TextAsync($"String(Math.round({Row}.getBoundingClientRect().y + {Row}.offsetHeight / 2))"), System.Globalization.CultureInfo.InvariantCulture);
        await page.SwipeAsync(200, y, 60, 0, slow: true);          // a short, slow pull: the row goes back
        await page.UntilAsync($"!{Row}.classList.contains('rg-swiping')");
        Assert.Equal("|", await page.TextAsync(Moved));
        await page.SwipeAsync(10, y, 300, 0);          // from the edge: the browser's own gesture
        Assert.Equal("|", await page.TextAsync(Moved));
        await page.SwipeAsync(200, y + 200, 0, -300);          // up: the page scrolls
        await page.UntilAsync("scrollY > 100");
        Assert.True(await page.IsAsync("!document.querySelector('.rg-swiping') && !document.querySelector('.rg-tick:checked')"));
        // the fling of that finger goes on for a moment: a new page, so the rows stand where they stood
        await page.LoadAsync("/base/catalog/mail-split", 375);
        await page.UntilAsync("customElements.get('b-rowgestures') && scrollY === 0");
        await page.SwipeAsync(60, y, 260, 0);
        await page.UntilAsync("location.search.startsWith('?did=')");
        Assert.Equal("?did=archive&rows=m1", await page.TextAsync("location.search"));
        page.AssertNoScriptError();
    }

    /// <summary>The keys under the newest mail (<c>ActionPlace.Under</c>): written where the app put them, at the bottom of the column while that place lies further down; on a phone the top bar holds them and the pill is not drawn.</summary>
    [Fact]
    public async Task The_pill_under_the_newest_mail_sticks_to_the_bottom_of_its_column()
    {
        const string Dock = "document.querySelector('.actions-dock.under')";
        const string Entry = "document.querySelector('.split-entry > .split-scroll')";
        await using var page = await Page.OpenAsync(role: "admin");
        await page.WidthAsync(1440);
        await page.LoadAsync("/base/catalog/mail-split?m=3&long=1", 1440);
        await page.UntilAsync($"{Dock}.offsetHeight > 0");
        Assert.Equal("1", await page.TextAsync("String(document.querySelectorAll('.actions-dock').length)"));
        var below = $"String(Math.round({Entry}.getBoundingClientRect().bottom - {Dock}.getBoundingClientRect().bottom))";
        Assert.InRange(int.Parse(await page.TextAsync(below), System.Globalization.CultureInfo.InvariantCulture), 0, 40);
        const string Column = Dock + ".parentElement";          // the box that sticks (IconsWhenNarrow)
        Assert.True(await page.IsAsync($"{Dock}.getBoundingClientRect().top < {Column}.previousElementSibling.getBoundingClientRect().bottom"), "it lies over the long mail");
        await page.RunAsync($"{Entry}.scrollTop = {Entry}.scrollHeight");
        await page.UntilAsync($"{Dock}.getBoundingClientRect().top >= {Column}.previousElementSibling.getBoundingClientRect().bottom - 1 && {Dock}.getBoundingClientRect().bottom <= {Column}.nextElementSibling.getBoundingClientRect().top + 1");
        await page.LoadAsync("/base/catalog/mail-split?m=3", 1440);          // a short mail: right under it
        Assert.True(await page.IsAsync($"Math.abs({Dock}.getBoundingClientRect().top - {Column}.previousElementSibling.getBoundingClientRect().bottom) <= 32"));
        await page.WidthAsync(375);
        await page.LoadAsync("/base/catalog/mail-split?m=3", 375);
        Assert.True(await page.IsAsync($"{Dock}.offsetHeight === 0 && document.querySelector('.shell-head .top-acts') !== null"));
        page.AssertNoScriptError();
    }

    /// <summary>The forms of decision 1045 in a browser: the pill in a narrow column shows its signs with every key in the line, and on a phone the bar is seen only when the search key asks, the way back closes it and no row moves.</summary>
    [Fact]
    public async Task The_pill_shows_signs_in_its_column_and_the_phones_bar_opens_on_asking()
    {
        const string Dock = "document.querySelector('.actions-dock.under')";
        const string Keys = Dock + ".querySelectorAll('.dock-acts > .btn.dock-act:not(.page-more-btn, .bar-del, .below-1280)')";
        await using var page = await Page.OpenAsync(role: "admin");
        await page.WidthAsync(1440);
        await page.LoadAsync("/base/catalog/mail-split?m=3", 1440);
        await page.UntilAsync($"{Dock}.offsetHeight > 0");
        Assert.InRange(int.Parse(await page.TextAsync($"String({Dock}.parentElement.clientWidth)"), System.Globalization.CultureInfo.InvariantCulture), 520, 760);
        Assert.Equal("6", await page.TextAsync($"String({Keys}.length)"));
        Assert.True(await page.IsAsync($"[...{Keys}].every(k => k.offsetWidth === 50 && k.querySelector('.act-label').offsetWidth <= 1 && k.title)"), "signs alone, with their names as tooltips");
        Assert.True(await page.IsAsync($"{Dock}.querySelector('.bar-del .act-label').offsetWidth > 20"), "delete keeps its word");
        Assert.True(await page.IsAsync($"![...{Dock}.querySelectorAll('.act-menu > [data-moved]')].some(k => getComputedStyle(k).display !== 'none')"));
        Assert.True(await page.IsAsync($"[...{Dock}.querySelectorAll('.below-1280')].every(k => getComputedStyle(k).display === 'none')"));

        const string Form = "document.querySelector('.fbar.on-ask > .fb-form')";
        const string Row = "document.querySelector('.split-list a.row').getBoundingClientRect().top";
        const string Search = "document.querySelector('.shell-head > .top-search')";
        await page.WidthAsync(390);
        await page.LoadAsync("/base/catalog/mail-split", 390);
        await page.UntilAsync($"getComputedStyle({Form}).display === 'none' && getComputedStyle({Search}).display !== 'none'");
        var top = await page.TextAsync($"String({Row})");
        await page.ClickAsync(".shell-head > .top-search");
        await page.UntilAsync($"getComputedStyle({Form}).display !== 'none' && getComputedStyle({Search}).display === 'none'");
        Assert.Equal(top, await page.TextAsync($"String({Row})"));
        await page.RunAsync("history.back()");
        await page.UntilAsync($"getComputedStyle({Form}).display === 'none' && getComputedStyle({Search}).display !== 'none'");
        Assert.Equal(top, await page.TextAsync($"String({Row})"));
        page.AssertNoScriptError();
    }

    /// <summary>Back to a list whose row is gone (archived or deleted from its entry): the list is there at once, no rows are asked beyond what the person had, and nothing goes on loading by itself.</summary>
    [Fact]
    public async Task Back_to_a_list_whose_row_is_gone_shows_it_at_once_and_loads_nothing_more()
    {
        const string Rows = "document.querySelectorAll('#list-rows > li').length";
        const string Link = "[...document.querySelectorAll('#list-rows a')].find((a) => a.textContent.trim().startsWith('Entry 40'))";
        await using var page = await Page.OpenAsync(role: "admin");
        // the row is gone: what was kept names one that is not there; with neighbours the next one takes its place, without them the old scroll place
        foreach (var neighbours in new[] { true, false })
        {
            await page.LoadAsync("/base/catalog/long-list", 1280);
            var first = await page.TextAsync($"String({Rows})");
            // to the end again at every look: on a busy machine a load may still run when the page is scrolled, and a fixed number of scrolls then stops short of the third page
            await page.UntilAsync($"(scrollTo(0, document.documentElement.scrollHeight), {Rows} > 2 * {first})");
            await page.RunAsync($"{Link}.scrollIntoView({{ block: 'center' }})");
            // away from the end nothing new is asked, but a load that was on its way still adds its rows: what the person had is counted when the list stands still
            string reached;
            do
            {
                reached = await page.TextAsync($"String({Rows})");
                await Task.Delay(1500, TestContext.Current.CancellationToken);
            }
            while (await page.TextAsync($"String({Rows})") != reached);
            await page.RunAsync($"{Link}.scrollIntoView({{ block: 'center' }})");
            await Task.Delay(400, TestContext.Current.CancellationToken);
            var was = await page.TextAsync("String(scrollY)");
            await page.RunAsync($"{Link}.click()");
            await page.UntilAsync("location.pathname === '/base/catalog/long-entry' && document.readyState === 'complete'");
            await page.RunAsync("for (const key of Object.keys(sessionStorage).filter((k) => k.startsWith('base.back:'))) { const s = JSON.parse(sessionStorage.getItem(key)); s.row = 'gone';"
                + (neighbours ? "" : " s.next = []; s.prev = [];") + " sessionStorage.setItem(key, JSON.stringify(s)); }");
            await page.RunAsync("history.back()");
            await page.UntilAsync("location.pathname === '/base/catalog/long-list' && document.readyState === 'complete' && !document.querySelector('.b-returning')");
            await Task.Delay(1500, TestContext.Current.CancellationToken);
            var count = int.Parse(await page.TextAsync($"String({Rows})"), System.Globalization.CultureInfo.InvariantCulture);
            // never more than the person had
            Assert.True(count <= int.Parse(reached, System.Globalization.CultureInfo.InvariantCulture), $"{count} rows, {reached} reached (neighbours: {neighbours})");
            await Task.Delay(2500, TestContext.Current.CancellationToken);
            Assert.Equal(count.ToString(System.Globalization.CultureInfo.InvariantCulture), await page.TextAsync($"String({Rows})"));
            var now = await page.TextAsync("String(scrollY)");
            Assert.True(Math.Abs(double.Parse(now, System.Globalization.CultureInfo.InvariantCulture) - double.Parse(was, System.Globalization.CultureInfo.InvariantCulture)) <= 80, $"the page stood at {was} and stands at {now}");
        }
        page.AssertNoScriptError();
    }

    private sealed class LongMenus : IPersonMenu
    {
        private const string Long = "a.very.long.name.of.a.person@subdomain.example.com";

        public IReadOnlyList<MenuFold> For(Caller caller) => [new("a1", Ic.User, [new MenuEntry("/timeline/a1", null, Long), new MenuEntry("/timeline/b1", "nav.items")], Text: Long)
            { Badge = MenuBadge.Of(1234, MenuBadgeTone.Quiet), Inner = new MenuFold("a1-f", Ic.Folder, [new MenuEntry("/timeline/f1", null, Long + Long) { Badge = MenuBadge.Of(1234, MenuBadgeTone.Quiet) }], null, Long) }];
    }

    /// <summary>The side menu scrolls up and down only: with an account of 50 letters, its group and the folders in it open or closed, and under the settings (decision 991). On a phone nothing stands out of the page.</summary>
    [Fact]
    public async Task The_menu_never_scrolls_sideways_however_long_a_name_is()
    {
        await using var page = await Page.OpenAsync(role: "admin", configure: b => b.Services.AddSingleton<IPersonMenu>(new LongMenus()),
            options: o => o with { Places = [.. o.Places.Select(p => p.Path == "/timeline" ? p with { PersonMenu = true, NavGroup = "nav.items", GroupKey = ("/settings", "settings.title", Ic.Sliders) } : p)] });
        const string Out = "[...document.querySelectorAll('.side, .side *')].filter((e) => { const was = e.scrollLeft; e.scrollLeft = 50; const moved = e.scrollLeft > 0; e.scrollLeft = was; return moved && !/hidden|clip/.test(getComputedStyle(e).overflowX); }).map((e) => e.className).join(', ')";
        foreach (var width in new[] { 900, 1280, 2560 })
        {
            await page.WidthAsync(width);
            foreach (var route in new[] { "/", "/settings" })
            {
                await page.LoadAsync(route, width);
                Assert.Equal("", await page.TextAsync(Out));
                if (route != "/") continue;
                await page.RunAsync("document.querySelector('.side .pm > .ng-head').click()");
                await page.UntilAsync("document.querySelector('.side .pm.open')");
                Assert.Equal("", await page.TextAsync(Out));
                await page.RunAsync("document.querySelector('.side .pm .pm > .ng-head').click()");
                await page.UntilAsync("document.querySelector('.side .pm .pm.open')");
                Assert.Equal("", await page.TextAsync(Out));
                Assert.Equal("true", await page.TextAsync("String([...document.querySelectorAll('.side .pm-name')].every((n) => getComputedStyle(n).textOverflow === 'ellipsis'))"));
                Assert.Equal("1", await page.TextAsync("String(document.querySelectorAll('.side .nav-label.with-key a[href=\"/settings\"]').length)"));
            }
        }
        await page.WidthAsync(375);
        await page.LoadAsync("/", 375);
        Assert.Equal("true", await page.TextAsync("String(document.documentElement.scrollWidth <= innerWidth)"));
        page.AssertNoScriptError();
    }

    // one signed-in tab of a headless Chromium on the running app, spoken to by the DevTools protocol
    private sealed partial class Page : IAsyncDisposable
    {
        private readonly ClientWebSocket _socket = new();
        private readonly List<string> _errors = [], _script = [];
        private string _at = "";
        private TestDb _db = null!;
        private StartAppKit _kit = null!;
        private Process? _browser;
        private string _profile = "";
        private int _id;

        private static CancellationToken Ct => TestContext.Current.CancellationToken;

        private static string? Chrome() => new[] { Environment.GetEnvironmentVariable("WALK_CHROME"), "/usr/bin/chromium", "/usr/bin/chromium-browser", "/usr/bin/google-chrome", "/usr/bin/google-chrome-stable",
            @"C:\Program Files\Google\Chrome\Application\chrome.exe", @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe" }.FirstOrDefault(p => p is not null && File.Exists(p));

        public static async Task<Page> OpenAsync(string before = "", string role = "viewer", Action<Microsoft.AspNetCore.Builder.WebApplicationBuilder>? configure = null, Func<Base.Web.BaseAppOptions, Base.Web.BaseAppOptions>? options = null, Action<Microsoft.AspNetCore.Builder.WebApplication>? map = null, bool bar = true, bool mouse = false)
        {
            var chrome = Chrome();
            Assert.SkipWhen(chrome is null, "no Chromium on this machine (WALK_CHROME names one)");
            var page = new Page { _db = await TestDb.CreateAsync(migrate: false) };
            try
            {
                page._kit = await StartAppKit.StartAsync(page._db, listen: true, configure: configure, map: map,
                    options: o => (options ?? (x => x))(o) with { FrameBar = bar ? () => new Base.Web.Catalogue.FrameBarDemo() : null, SecondFactor = Base.Accounts.SecondFactorMode.Optional });
                var person = await page._kit.AddPersonAsync("Test Viewer", role, "en");
                await page.StartAsync(chrome!, mouse);
                foreach (var domain in new[] { "Page", "Runtime", "Log", "Network" }) await page.SendAsync(domain + ".enable");
                await page.SendAsync("Emulation.setDeviceMetricsOverride", new JsonObject { ["width"] = 1280, ["height"] = 800, ["deviceScaleFactor"] = 1, ["mobile"] = false });
                await page.SendAsync("Network.setCookie", new JsonObject { ["name"] = StartAppKit.Cookie, ["value"] = person.Token, ["url"] = page._kit.Origin });
                if (before.Length > 0) await page.SendAsync("Page.addScriptToEvaluateOnNewDocument", new JsonObject { ["source"] = before });
                return page;
            }
            catch { await page.DisposeAsync(); throw; }
        }

        private async Task StartAsync(string chrome, bool mouse)
        {
            // inside a container or on a runner Chromium may not build its sandbox; it only ever opens the test's own app
            foreach (var sandbox in new[] { true, false })
            {
                _profile = Directory.CreateTempSubdirectory("base-softnav-browser-").FullName;
                var start = new ProcessStartInfo(chrome) { RedirectStandardError = true, RedirectStandardOutput = true };
                foreach (var a in new[] { "--headless=new", "--remote-debugging-port=0", "--user-data-dir=" + _profile, "--no-first-run", "--no-default-browser-check", "--disable-gpu", "--disable-dev-shm-usage", "about:blank" })
                    start.ArgumentList.Add(a);
                // headless says it has no mouse; this says it has one (media hover and pointer: fine)
                if (mouse) start.ArgumentList.Add("--blink-settings=primaryHoverType=2,availableHoverTypes=2,primaryPointerType=4,availablePointerTypes=4");
                if (!sandbox) start.ArgumentList.Add("--no-sandbox");
                _browser = Process.Start(start)!;
                _browser.ErrorDataReceived += (_, _) => { }; _browser.OutputDataReceived += (_, _) => { };
                _browser.BeginErrorReadLine(); _browser.BeginOutputReadLine();
                var file = Path.Combine(_profile, "DevToolsActivePort");
                for (var i = 0; i < 600 && !File.Exists(file) && !_browser.HasExited; i++) await Task.Delay(100, Ct);
                if (File.Exists(file)) break;
                Stop();
                Assert.True(sandbox, "Chromium opened no DevTools port: " + chrome);
            }
            await Task.Delay(100, Ct);
            var port = (await File.ReadAllLinesAsync(Path.Combine(_profile, "DevToolsActivePort"), Ct))[0];
            using var http = new HttpClient();
            for (var i = 0; ; i++)
            {
                var tab = JsonNode.Parse(await http.GetStringAsync($"http://127.0.0.1:{port}/json/list", Ct))!.AsArray().FirstOrDefault(t => (string?)t!["type"] == "page");
                if (tab is not null) { await _socket.ConnectAsync(new Uri((string)tab["webSocketDebuggerUrl"]!), Ct); return; }
                Assert.True(i < 100, "Chromium shows no tab");
                await Task.Delay(100, Ct);
            }
        }

        // one command at a time: what arrives before its answer are events, of which the errors are kept
        private async Task<JsonNode> SendAsync(string method, JsonObject? parameters = null, bool leaving = false)
        {
            var id = ++_id;
            var message = new JsonObject { ["id"] = id, ["method"] = method, ["params"] = parameters ?? [] };
            await _socket.SendAsync(Encoding.UTF8.GetBytes(message.ToJsonString()), WebSocketMessageType.Text, true, Ct);
            var buffer = new byte[64 * 1024];
            while (true)
            {
                using var whole = new MemoryStream();
                WebSocketReceiveResult part;
                do { part = await _socket.ReceiveAsync(new ArraySegment<byte>(buffer), Ct); whole.Write(buffer, 0, part.Count); } while (!part.EndOfMessage);
                var answer = JsonNode.Parse(whole.ToArray())!;
                if ((int?)answer["id"] == id) { if (leaving && answer["error"] is not null) return new JsonObject(); Assert.True(answer["error"] is null, method + ": " + answer["error"]); return answer["result"]!; }
                Keep(answer);
            }
        }

        private void Keep(JsonNode message)
        {
            var p = message["params"];
            switch ((string?)message["method"])
            {
                case "Runtime.exceptionThrown": _errors.Add(p!["exceptionDetails"]!.ToJsonString()); _script.Add(_at + ": " + ((string?)p["exceptionDetails"]!["exception"]?["description"] ?? (string?)p["exceptionDetails"]!["text"])); break;
                case "Runtime.consoleAPICalled" when (string?)p!["type"] == "error": _errors.Add(p["args"]!.ToJsonString()); break;
                case "Log.entryAdded" when (string?)p!["entry"]!["level"] == "error" && !((string?)p["entry"]!["url"] ?? "").EndsWith("/favicon.ico", StringComparison.Ordinal): _errors.Add(p["entry"]!.ToJsonString()); break;
            }
        }

        // leaving: a page may just be going on to another one by itself; its document then answers with an error, which is no answer (null)
        private async Task<JsonNode?> EvaluateAsync(string expression, bool leaving = false) =>
            (await SendAsync("Runtime.evaluate", new JsonObject { ["expression"] = expression, ["returnByValue"] = true, ["awaitPromise"] = true, ["userGesture"] = true }, leaving))["result"]?["value"];

        public Task RunAsync(string script) => EvaluateAsync(script + "; 0");

        public async Task<string> TextAsync(string expression) => (string)(await EvaluateAsync(expression))!;

        public async Task UntilAsync(string condition)
        {
            var watch = Stopwatch.StartNew();
            while (true)
            {
                // a document that is just being left answers with an error or not at all: ask again
                if (await EvaluateAsync($"(() => {{ try {{ return !!({condition}); }} catch {{ return false; }} }})()", leaving: true) is { } value && (bool)value) return;
                if (watch.Elapsed > TimeSpan.FromSeconds(30)) Assert.Fail("waited 30 s for: " + condition + "\n" + await EvaluateAsync("location.href + ' y=' + scrollY", leaving: true) + "\n" + string.Join('\n', _errors));
                await Task.Delay(100, Ct);
            }
        }

        private const string Started = "document.readyState === 'complete' && document.querySelector('.frame-bar:not([hidden]) .bar-demo') && customElements.get('b-bardemo')";

        public async Task GoAsync(string path)
        {
            await SendAsync("Page.navigate", new JsonObject { ["url"] = _kit.Origin + path });
            await UntilAsync($"location.pathname + location.search === '{path}' && {Started}");
        }

        /// <summary>The page at this address shows this list at this place, with the bar up.</summary>
        public Task AtAsync(string path, string list, int place) =>
            UntilAsync($"location.pathname + location.search === '{path}' && {Started} && document.querySelector('#bar-list > li')?.textContent.includes('{list}') && Math.abs(scrollY - {place}) <= 2");

        public async Task ScrollAsync(int place)
        {
            await RunAsync($"scrollTo({{ top: {place}, behavior: 'instant' }})");
            await UntilAsync($"Math.abs(scrollY - {place}) <= 2");
            await Task.Delay(300, Ct);        // the browser notes the place of an entry a moment after it was reached
        }

        public async Task<bool> IsAsync(string condition) => (bool)(await EvaluateAsync(condition))!;

        /// <summary>A real drag of the mouse from the middle of the element by so many pixels.</summary>
        public async Task DragAsync(string selector, int x, int y)
        {
            var at = (await TextAsync($"(() => {{ const r = document.querySelector('{selector}').getBoundingClientRect(); return Math.round(r.x + r.width / 2) + ' ' + Math.round(r.y + r.height / 2); }})()")).Split(' ').Select(n => int.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            Task Mouse(string type, int px, int py) => SendAsync("Input.dispatchMouseEvent", new JsonObject { ["type"] = type, ["x"] = px, ["y"] = py, ["button"] = "left", ["buttons"] = type == "mouseReleased" ? 0 : 1, ["clickCount"] = 1 });
            await Mouse("mousePressed", at[0], at[1]);
            await Mouse("mouseMoved", at[0] + x / 2, at[1] + y / 2);
            await Mouse("mouseMoved", at[0] + x, at[1] + y);
            await Mouse("mouseReleased", at[0] + x, at[1] + y);
        }

        public Task TouchAsync() => SendAsync("Emulation.setTouchEmulationEnabled", new JsonObject { ["enabled"] = true, ["maxTouchPoints"] = 1 });

        /// <summary>A finger that goes from a point by so many pixels in a few steps; slow: it takes long enough that the pull is no flick.</summary>
        public async Task SwipeAsync(int x, int y, int byX, int byY, bool slow = false)
        {
            Task Touch(string type, params (int X, int Y)[] at) => SendAsync("Input.dispatchTouchEvent", new JsonObject { ["type"] = type, ["touchPoints"] = new JsonArray([.. at.Select(p => (JsonNode)new JsonObject { ["x"] = p.X, ["y"] = p.Y })]) });
            await Touch("touchStart", (x, y));
            for (var i = 1; i <= 6; i++)
            {
                if (slow) await Task.Delay(50, Ct);
                await Touch("touchMove", (x + byX * i / 6, y + byY * i / 6));
            }
            await Touch("touchEnd");
            await Task.Delay(100, Ct);
        }

        public Task ClickAsync(string selector) => RunAsync($"document.querySelector('{selector}').click()");

        public Task MarkAsync() => RunAsync("window.__mark = 1");

        public async Task<bool> SameDocumentAsync() => (bool)(await EvaluateAsync("window.__mark === 1"))!;

        /// <summary>Rows for the person's lists, more than a page of them: a table, its pager and the pill of chosen rows are there.</summary>
        public Task SeedAsync() => _db.ExecAsync("insert into sk_items (id, user_id, title) select gen_random_uuid(), u.id, 'Item ' || n from users u, generate_series(1, 60) n");

        public async Task<string> ItemIdAsync() => (await _db.ScalarAsync<string>("select id::text from sk_items limit 1"))!;

        public async Task PictureAsync(string file)
        {
            var shot = await SendAsync("Page.captureScreenshot", new JsonObject { ["format"] = "png" });
            await File.WriteAllBytesAsync(file, Convert.FromBase64String((string)shot["data"]!), Ct);
        }

        public Task WidthAsync(int width, int height = 900) =>
            SendAsync("Emulation.setDeviceMetricsOverride", new JsonObject { ["width"] = width, ["height"] = height, ["deviceScaleFactor"] = 1, ["mobile"] = width < 900 });

        /// <summary>Loads an address (it may lead on to another page) and gives its modules the moment they need to start; what they throw is kept with the address.</summary>
        public async Task LoadAsync(string path, int width)
        {
            _at = path + " at " + width;
            await EvaluateAsync("window.__left = 1", leaving: true);
            await SendAsync("Page.navigate", new JsonObject { ["url"] = _kit.Origin + path });
            await UntilAsync("window.__left !== 1 && document.readyState === 'complete'");
            await Task.Delay(150, Ct);
            await EvaluateAsync("0", leaving: true);          // the events that came meanwhile are read with this answer
        }

        public void AssertNoScriptError() => Assert.True(_script.Count == 0, string.Join('\n', _script));

        public void AssertQuiet() => Assert.True(_errors.Count == 0, string.Join('\n', _errors));

        private void Stop()
        {
            if (_browser is { HasExited: false }) { _browser.Kill(entireProcessTree: true); _browser.WaitForExit(10_000); }
            _browser?.Dispose();
            _browser = null;
            if (_profile.Length == 0) return;          // the app did not start: its own error is the one to see
            try { Directory.Delete(_profile, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        public async ValueTask DisposeAsync()
        {
            _socket.Dispose();
            Stop();
            if (_kit is not null) await _kit.DisposeAsync();
            await _db.DisposeAsync();
        }
    }
}
