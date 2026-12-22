using Base.Ui;

namespace Base.Tests;

/// <summary>MediaItem and MediaItemList: the list view of media, the state words, the checked ranges, the progress on a line of its own, escaped words.</summary>
public class MediaItemTests
{
    private static string Render(IComponent c, string language = "en") => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(
        ("media.state.have", "In the library"), ("media.state.partial", "Partly there \u00b7 {percent} %"), ("media.state.downloading", "Downloading"), ("media.state.downloading_percent", "Downloading \u00b7 {percent} %"),
        ("media.state.searching", "Searching"), ("media.state.requested", "Requested"), ("media.state.requestable", "Requestable"), ("media.state.missing", "Not there"),
        ("media.all", "See all"), ("media.state.partial_count", "Partly here \u00b7 {have} of {of}"), ("media.like", "Like {title}"), ("media.unlike", "Unlike {title}"), ("media.menu", "More"), ("media.select", "Choose {title}"), ("media.progress", "Progress"),
        ("langflags.audio", "{language} (audio)"), ("langflags.subtitles", "{language} (subtitles)"), ("t.go", "Play")));

    [Theory]
    [InlineData(MediaAvailability.Have, null, "In the library", "have", "#check", "100 100")]
    [InlineData(MediaAvailability.Partial, 40, "Partly there \u00b7 40 %", "partial", "#check", "40 100")]
    [InlineData(MediaAvailability.Downloading, 40, "Downloading \u00b7 40 %", "busy", "#arrow-down", "40 100")]
    [InlineData(MediaAvailability.Downloading, null, "Downloading</span>", "busy", "#arrow-down", null)]
    [InlineData(MediaAvailability.Searching, null, "Searching", "searching", "#search", "25 100")]
    [InlineData(MediaAvailability.Requested, null, "Requested", "asked", "#clock", null)]
    [InlineData(MediaAvailability.Requestable, null, "Requestable", "askable", "#plus", null)]
    [InlineData(MediaAvailability.Missing, null, "Not there", "gone", "#x", null)]
    public void Every_state_is_a_tinted_tag_with_its_ring_its_icon_and_its_word(MediaAvailability state, int? percent, string word, string cls, string icon, string? dash)
    {
        var html = Render(new MediaItem("T", "/m") { Availability = state, AvailabilityPercent = percent });
        var tag = html[html.IndexOf("class=\"media-state ", StringComparison.Ordinal)..];
        Assert.StartsWith("class=\"media-state " + cls + "\"", tag);
        Assert.Contains(word, tag);
        Assert.Contains(icon, tag);
        if (dash is null) Assert.DoesNotContain("media-ring-arc", tag[..tag.IndexOf("</span></span>", StringComparison.Ordinal)]);
        else Assert.Contains("stroke-dasharray=\"" + dash + "\"", tag);
        Assert.DoesNotContain("media-state", Render(new MediaItem("T", "/m")));
    }

    [Fact]
    public void The_percent_and_the_rank_are_checked_and_the_words_of_the_data_are_escaped()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaItem("T", "/m") { AvailabilityPercent = 101 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaItem("T", "/m") { Progress = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaItem("T", "/m") { Rank = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaItem("T", "/m") { Rank = 100 }));
        Assert.Throws<ArgumentException>(() => Render(new MediaItem("T", "/m") { Id = "A b" }));
        var html = Render(new MediaItem("A <b> & \"c\"", "/m?x=1&y=2") { Kind = "K<i>", Year = "2024", Genre = "G&H", Text = "<script>x</script>", Facts = ["a<b"], ProgressText = "S1 <E5>", Progress = 10 });
        Assert.Contains("A &lt;b&gt; &amp; &quot;c&quot;", html);
        Assert.DoesNotContain("<b>", html);
        Assert.DoesNotContain("<script>", html);
        Assert.DoesNotContain("K<i>", html);
        Assert.Contains("S1 &lt;E5&gt;", html);
        Assert.Contains("href=\"/m?x=1&amp;y=2\"", html);
        Assert.DoesNotContain("style=", html);
    }

    [Fact]
    public void The_progress_is_a_line_of_its_own_under_the_tags_with_the_text_first_and_a_flat_bar()
    {
        var html = Render(new MediaItem("T", "/m") { Availability = MediaAvailability.Have, Languages = [new LanguageFlag("de"), new LanguageFlag("en", Audio: false), new LanguageFlag("ja")], Facts = ["24 episodes", "1080p"], Progress = 40, ProgressText = "S1 \u00b7 E5 \u00b7 11 min left" });
        Assert.Equal(1, html.Split("class=\"media-item-prog\"").Length - 1);
        Assert.True(html.IndexOf("class=\"media-item-tags\"", StringComparison.Ordinal) < html.IndexOf("class=\"media-item-prog\"", StringComparison.Ordinal));      // under the tags, never beside them
        var prog = html[html.IndexOf("class=\"media-item-prog\"", StringComparison.Ordinal)..];
        Assert.True(prog.IndexOf("S1 \u00b7 E5 \u00b7 11 min left", StringComparison.Ordinal) < prog.IndexOf("meter-w-40", StringComparison.Ordinal));
        Assert.DoesNotContain("media-item-prog", html[..html.IndexOf("class=\"media-item-prog\"", StringComparison.Ordinal)]);
        Assert.Equal(3, html.Split("class=\"media-item-tag\"").Length - 1);                                        // the flags tag and the two facts: quiet tags
        Assert.Equal(2, html.Split("<span class=\"lang-flag\"").Length - 1 + html.Split("<span class=\"lang-flag subtitles\"").Length - 1);      // at most two flags
        Assert.DoesNotContain("media-item-prog", Render(new MediaItem("T", "/m")));
        var css = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "Media", "Media.css"));
        Assert.Contains(".media-item-prog .meter-row { order: -1; flex: 0 0 min(280px, 50%); }", css);     // the bar first, at most 280 px
        Assert.Contains(".media-item-prog .meter { height: 4px; margin: 0; border-radius: var(--r-full); box-shadow: none; }", css);
    }

    [Fact]
    public void The_item_has_the_cover_the_main_column_and_the_actions_in_one_plate_and_the_phone_has_no_text()
    {
        var html = Render(new MediaItem("Title", "/m") { Id = "i-7", Rank = 3, Image = "/p.jpg", Kind = "Anime", KindAsIcon = true, KindIcon = Ic.Manga, Year = "2023", Genre = "Action", Rating = "7.9", Text = "A story.",
            Primary = new LinkButton("/play", "t.go", true) { IconName = "play" }, Heart = new MediaHeart("/like", true), MenuItems = [MenuItem.Link(null, "/x", text: "Add")] });
        Assert.Contains("class=\"media-item ranked\" id=\"i-7\"", html);
        Assert.Contains("<span class=\"media-item-rank\" aria-hidden=\"true\">3</span>", html);
        var order = new[] { "media-item-rank", "media-item-cover", "media-item-main", "media-item-acts" }.Select(x => html.IndexOf(x, StringComparison.Ordinal)).ToArray();
        Assert.Equal(order.OrderBy(i => i), order);
        Assert.Equal(1, html.Split("class=\"media-link\"").Length - 1);                                      // one link; the cover is decoration
        Assert.Contains("<span class=\"sr-only\">Anime</span>", html);
        Assert.Contains("<span class=\"media-item-rating\"><svg", html);
        Assert.Contains("class=\"media-item-text\">A story.</p>", html);
        var acts = html[html.IndexOf("class=\"media-item-acts\"", StringComparison.Ordinal)..];
        Assert.True(acts.IndexOf("href=\"/play\"", StringComparison.Ordinal) < acts.IndexOf("media-heart", StringComparison.Ordinal));     // the primary, then the heart, then the menu
        Assert.True(acts.IndexOf("media-heart", StringComparison.Ordinal) < acts.IndexOf("menu-wrap", StringComparison.Ordinal));
        var css = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "Media", "Media.css"));
        Assert.Contains("grid-template-columns: 72px minmax(0, 1fr) auto; grid-template-areas: \"cover main acts\";", css);
        Assert.Contains("border-radius: var(--r-card); background: var(--surface); box-shadow: var(--raised); }", css[css.IndexOf(".media-item {", StringComparison.Ordinal)..]);
        Assert.Contains(".media-items { display: grid; gap: var(--s2);", css);
        var phone = css[css.IndexOf("@media (max-width: 599px) {\n  .media-item {", StringComparison.Ordinal)..];
        Assert.Contains(".media-item { grid-template-columns: 56px minmax(0, 1fr) auto;", phone);           // the keys stay at the right on a phone
        Assert.Contains(".media-item-text { display: none; }", phone);
        Assert.Contains(".media-item-acts { flex-direction: column;", phone);
        Assert.Contains(".media-item-acts .btn.go:not(.top-act) { width: 36px; height: 36px;", phone);      // the primary as a round icon key
    }

    [Fact]
    public void The_list_has_the_head_of_a_row_without_arrows_and_one_plate_per_item()
    {
        var html = Render(new MediaItemList(new MediaItem("A", "/a"), new MediaItem("B", "/b")) { Title = "Continue", AllHref = "/all" });
        Assert.Contains("<h2 class=\"ct\">Continue</h2>", html);
        Assert.Contains("<a class=\"media-all\" href=\"/all\"><span>See all</span><svg", html);
        Assert.DoesNotContain("media-arrow", html);
        Assert.Equal(2, html.Split("class=\"media-item\"").Length - 1);
        Assert.Equal(2, html.Split("<li>").Length - 1);
        Assert.DoesNotContain("<h2", Render(new MediaItemList(new MediaItem("A", "/a"))));
    }

    [Fact]
    public void A_primary_post_is_the_primary_key_as_a_submit_button_of_one_form()
    {
        var html = Render(new MediaItem("T", "/m") { PrimaryPost = new MediaPost("/request", ("id", "<7>")), PrimaryPostKey = "t.go", PrimaryPostIcon = "play" });
        var acts = html[html.IndexOf("class=\"media-item-acts\"", StringComparison.Ordinal)..];
        Assert.Equal(1, html.Split("<form").Length - 1);
        Assert.Contains("<form method=\"post\" action=\"/request\"><input type=\"hidden\" name=\"id\" value=\"&lt;7&gt;\"><button class=\"btn go\" type=\"submit\"><svg", acts);
        Assert.Contains("Play</button></form>", acts);
        Assert.Equal(1, html.Split("<button").Length - 1);
        Assert.Throws<InvalidOperationException>(() => Render(new MediaItem("T", "/m") { Primary = new LinkButton("/p", "t.go"), PrimaryPost = new MediaPost("/r"), PrimaryPostKey = "t.go" }));
        Assert.Throws<InvalidOperationException>(() => Render(new MediaItem("T", "/m") { PrimaryPost = new MediaPost("/r") }));
    }

    [Fact]
    public void Every_step_of_the_list_size_has_its_class_and_changes_cover_text_and_lines()
    {
        var css = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "Media", "Media.css"));
        var looks = new List<string>();
        for (var n = 1; n <= MediaView.Steps; n++)
        {
            var html = Render(new MediaItemList(new MediaItem("A", "/a")) { Size = n });
            Assert.Contains("class=\"media-row media-item-list stack s sized media-size-" + n + "\"", html);
            var rule = System.Text.RegularExpressions.Regex.Match(css, @"\n\.media-item-list\.media-size-" + n + @" \{ (--item-cover: [^}]+) \}");
            Assert.True(rule.Success, "step " + n);
            looks.Add(rule.Groups[1].Value);
        }
        Assert.Equal(MediaView.Steps, looks.Select(l => l.Split(';')[0]).Distinct().Count());          // every step another cover width
        Assert.Contains("--item-lines: 4", looks[6]);
        Assert.Contains(".media-item-list.media-size-1 .media-item-text { display: none; }", css);
        Assert.DoesNotContain("sized", Render(new MediaItemList(new MediaItem("A", "/a"))));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaItemList() { Size = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaItemList() { Size = 8 }));
    }

    [Fact]
    public void A_wide_row_shows_three_lines_and_several_genres_are_joined()
    {
        var css = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "Media", "Media.css"));
        Assert.Contains("@media (min-width: 900px) { .media-item-text { -webkit-line-clamp: 3; } }", css);
        var html = Render(new MediaItem("T", "/m") { Year = "2024", Genre = "Old", Genres = ["Drama", "<Crime>"] });
        Assert.Contains("2024 \u00b7 Drama, &lt;Crime&gt;", html.Replace("&#xB7;", "\u00b7"));
        Assert.DoesNotContain("Old", html);
        Assert.Contains("Drama", Render(new MediaItem("T", "/m") { Genres = ["Drama"] }));
    }

    [Fact]
    public void An_item_can_be_ticked_like_a_card_and_in_select_mode_the_label_covers_the_row()
    {
        var html = Render(new MediaItem("T", "/m") { SelectName = "pick", Value = "7", Selecting = true, Selected = true, Availability = MediaAvailability.Have, Heart = new MediaHeart("/like", false) });
        Assert.Contains("class=\"media-item selecting\"", html);
        Assert.EndsWith("<label class=\"media-pick\"><input type=\"checkbox\" name=\"pick\" value=\"7\" checked aria-label=\"Choose T\"></label></div>", html);
        Assert.Contains("media-state", html);                                             // availability and check box together
        Assert.DoesNotContain("media-pick", Render(new MediaItem("T", "/m")));
        var css = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "Media", "Media.css"));
        Assert.Contains(".selecting .media-pick { inset: 0; width: auto; height: auto; cursor: pointer; }", css);
        Assert.Contains(".media-item:is(:hover, :focus-within, .selecting) .media-pick > input { opacity: 1; }", css);
        Assert.Contains(".media-item:has(.media-pick > input:checked) { box-shadow: var(--raised), 0 0 0 3px var(--accent); }", css);
    }

    [Fact]
    public void A_long_info_line_ends_in_an_ellipsis_and_the_rating_stays_whole()
    {
        var css = File.ReadAllText(Repo.Path_("src", "Base.Ui", "Components", "Media", "Media.css"));
        Assert.Contains(".media-item-info { display: block; min-width: 0; overflow: hidden; white-space: nowrap; text-overflow: ellipsis; }", css);     // text-overflow does nothing on a flex box
        Assert.Contains(".media-item-rating { display: inline-flex; align-items: center; gap: var(--s1); flex: none; }", css);
    }
}
