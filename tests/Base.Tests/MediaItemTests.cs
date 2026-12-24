using Base.Ui;

namespace Base.Tests;

/// <summary>MediaItem and MediaItemList: the list view of media, the state words, the checked ranges, the progress on a line of its own, escaped words.</summary>
public class MediaItemTests
{
    private static string Render(IComponent c, string language = "en") => HtmlWriterTests.Render((ref Html h) => c.Write(ref h), HtmlWriterTests.Texts(
        ("media.state.have", "Available"), ("media.state.partial", "{percent} %"), ("media.state.downloading", "Downloading"), ("media.state.downloading_percent", "Downloading \u00b7 {percent} %"),
        ("media.state.searching", "Searching"), ("media.state.requested", "Requested"), ("media.state.requestable", "Requestable"), ("media.state.missing", "Not available"), ("media.avail.have", "Available"), ("media.avail.partial", "Partly available ({percent} %)"), ("media.avail.partial_count", "{have} of {of} available"), ("media.avail.downloading", "Downloading"), ("media.avail.searching", "Searching"), ("media.avail.requested", "Requested"), ("media.avail.missing", "Not available"),
        ("media.all", "See all"), ("media.state.partial_count", "{have} / {of}"), ("media.like", "Like {title}"), ("media.unlike", "Unlike {title}"), ("media.menu", "More"), ("media.select", "Choose {title}"), ("media.progress", "Progress"),
        ("langflags.audio", "{language} (audio)"), ("langflags.subtitles", "{language} (subtitles)"), ("t.go", "Play")));

    [Theory]
    [InlineData(MediaAvailability.Have, null, ">Available<", "have", "#check", null)]
    [InlineData(MediaAvailability.Partial, 40, ">40 %<", "partial", null, "40 100")]
    [InlineData(MediaAvailability.Downloading, 40, "Downloading \u00b7 40 %", "busy", "#arrow-down", "40 100")]
    [InlineData(MediaAvailability.Downloading, null, "Downloading</span>", "busy", "#arrow-down", null)]
    [InlineData(MediaAvailability.Searching, null, "Searching", "searching", "#search", "25 100")]
    [InlineData(MediaAvailability.Requested, null, "Requested", "asked", "#clock", null)]
    [InlineData(MediaAvailability.Requestable, null, "Requestable", "askable", "#plus", null)]
    [InlineData(MediaAvailability.Missing, null, "Not available", "gone", "#x", null)]
    public void Every_state_is_a_tag_with_its_sign_and_its_word(MediaAvailability state, int? percent, string word, string cls, string? icon, string? dash)
    {
        var html = Render(new MediaItem("T", "/m") { Availability = state, AvailabilityPercent = percent });
        var tag = html[html.IndexOf("class=\"media-state ", StringComparison.Ordinal)..];
        Assert.StartsWith("class=\"media-state " + cls + "\" role=\"img\" aria-label=\"", tag);
        Assert.Contains(word, tag);
        if (icon is null) Assert.DoesNotContain("<use", tag[..tag.IndexOf("</span>", StringComparison.Ordinal)]); else Assert.Contains(icon, tag);      // partly there: the ring alone is the sign
        if (dash is null) Assert.DoesNotContain("media-ring-arc", tag);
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
    public void A_count_is_short_to_see_and_whole_to_hear()
    {
        var html = Render(new MediaItem("T", "/m") { Availability = MediaAvailability.Partial, AvailabilityCount = (6, 12) });
        Assert.Contains("aria-label=\"6 of 12 available\" title=\"6 of 12 available\"", html);
        Assert.Contains("<span>6 / 12</span>", html);
        Assert.Contains("stroke-dasharray=\"50 100\"", html);
    }

    [Fact]
    public void The_facts_are_one_plain_line_and_the_progress_is_there_only_for_a_title_that_is_started()
    {
        var html = Render(new MediaItem("T", "/m") { Kind = "Series", Year = "2024", Genre = "Drama", Rating = "7.9", Facts = ["24 episodes", "1080p"], Progress = 40, ProgressText = "S1 \u00b7 E5 \u00b7 11 min left" });
        var line = html[html.IndexOf("class=\"media-item-meta\"", StringComparison.Ordinal)..html.IndexOf("</p>", StringComparison.Ordinal)].Replace("&#xB7;", "\u00b7");
        Assert.Contains("Series \u00b7 2024 \u00b7 Drama</span>", line);
        Assert.Contains("<span class=\"media-item-rating\">\u00b7 <svg", line);
        Assert.Contains("<span class=\"media-item-facts\"><span>\u00b7 24 episodes</span><span>\u00b7 1080p</span></span>", line);
        Assert.DoesNotContain("media-item-tag", html);                                                              // no pills
        Assert.Contains("meter-w-40", html);
        Assert.Contains("11 min left", html);
        Assert.DoesNotContain("media-item-prog", Render(new MediaItem("T", "/m") { Progress = 0, ProgressText = "x" }));
        Assert.DoesNotContain("media-item-prog", Render(new MediaItem("T", "/m")));
    }

    [Fact]
    public void The_columns_at_the_right_are_as_wide_in_every_row_and_a_key_a_row_does_not_have_leaves_its_place()
    {
        var none = Render(new MediaItem("T", "/m") { Languages = [new LanguageFlag("de"), new LanguageFlag("en", Audio: false), new LanguageFlag("ja")] });
        Assert.Contains("<div class=\"media-item-side\"><span class=\"media-item-langs\">", none);
        Assert.Equal(2, none.Split("<span class=\"lang-flag\"").Length - 1 + none.Split("<span class=\"lang-flag subtitles\"").Length - 1);      // at most two flags
        Assert.Contains("<div class=\"media-item-acts\"><span class=\"media-item-gap\"></span><span class=\"media-item-gap\"></span></div>", none);
        var css = string.Concat(new[] { "Media/Media.css", "Media/MediaItems.css", "Button/MediaKeys.css" }.Select(f => File.ReadAllText(Repo.Path_(["src", "Base.Ui", "Components", .. f.Split('/')]))));
        Assert.Contains("grid-template-columns: var(--item-cover) minmax(0, 1fr) 14rem auto;", css);              // a fixed width, not the width of the words
        Assert.Contains(".media-item-acts :is(.btn, summary).icon-only:not(.top-act) { width: var(--key); height: var(--key);", css);      // one size for every key
        Assert.Contains("@media (min-width: 1400px) { .media-item-text { -webkit-line-clamp: 2; } }", css);          // one line of the description, two on a very wide screen
    }

    [Fact]
    public void The_item_has_the_cover_the_main_column_the_state_and_the_round_keys_in_one_plate()
    {
        var html = Render(new MediaItem("Title", "/m") { Id = "i-7", Rank = 3, Image = "/p.jpg", Kind = "Anime", KindAsIcon = true, KindIcon = Ic.Manga, Year = "2023", Genre = "Action", Rating = "7.9", Text = "A story.", Availability = MediaAvailability.Have,
            Primary = new LinkButton("/play", "t.go", true) { IconName = "play" }, Heart = new MediaHeart("/like", true), MenuItems = [MenuItem.Link(null, "/x", text: "Add")] });
        Assert.Contains("class=\"media-item ranked\" id=\"i-7\"", html);
        Assert.Contains("<span class=\"media-item-rank\" aria-hidden=\"true\">3</span>", html);
        var order = new[] { "media-item-rank", "media-item-cover", "media-item-main", "media-item-side", "media-item-acts" }.Select(x => html.IndexOf(x, StringComparison.Ordinal)).ToArray();
        Assert.Equal(order.OrderBy(i => i), order);
        Assert.Equal(1, html.Split("class=\"media-link\"").Length - 1);                                      // one link; the cover is decoration
        Assert.Contains("<span class=\"sr-only\">Anime</span>", html);
        Assert.Contains("class=\"media-item-text\">A story.</p>", html);
        var acts = html[html.IndexOf("class=\"media-item-acts\"", StringComparison.Ordinal)..];
        Assert.True(acts.IndexOf("media-heart", StringComparison.Ordinal) < acts.IndexOf("href=\"/play\"", StringComparison.Ordinal));     // the heart, the main action, then the menu
        Assert.True(acts.IndexOf("href=\"/play\"", StringComparison.Ordinal) < acts.IndexOf("menu-wrap", StringComparison.Ordinal));
        Assert.Matches("<a class=\"btn go icon-only[^\"]*\" href=\"/play\"[^>]*aria-label=\"Play\"", acts);           // the icon only, the words are its name
        Assert.Contains("#right", Render(new MediaItem("T", "/m") { Primary = new LinkButton("/play", "t.go") }));      // without an icon a chevron, never an empty circle
        Assert.DoesNotContain("style=", html);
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
        Assert.Contains("<form method=\"post\" action=\"/request\"><input type=\"hidden\" name=\"id\" value=\"&lt;7&gt;\"><button class=\"btn go icon-only\"", acts);
        Assert.Contains("aria-label=\"Play\"", acts);
        Assert.Equal(1, html.Split("<button").Length - 1);
        Assert.Throws<InvalidOperationException>(() => Render(new MediaItem("T", "/m") { Primary = new LinkButton("/p", "t.go"), PrimaryPost = new MediaPost("/r"), PrimaryPostKey = "t.go" }));
        Assert.Throws<InvalidOperationException>(() => Render(new MediaItem("T", "/m") { PrimaryPost = new MediaPost("/r") }));
    }

    [Fact]
    public void The_list_always_has_a_size_and_the_cover_and_the_text_follow_it()
    {
        Assert.Contains("class=\"media-row media-item-list stack s sized pt-7 po-3\"", Render(new MediaItemList(new MediaItem("A", "/a")) { Size = 73 }));
        Assert.Contains("sized pt-4 po-0\"", Render(new MediaItemList(new MediaItem("A", "/a"))));       // none given: the size the slider stands at
        var css = string.Concat(new[] { "Media/Media.css", "Media/MediaItems.css", "Button/MediaKeys.css" }.Select(f => File.ReadAllText(Repo.Path_(["src", "Base.Ui", "Components", .. f.Split('/')]))));
        Assert.Contains("--item-cover: calc(36px + var(--size) * 0.9px);", css);
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaItemList() { Size = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Render(new MediaItemList() { Size = 101 }));
    }

    [Fact]
    public void Several_genres_are_joined()
    {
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
        var css = string.Concat(new[] { "Media/Media.css", "Media/MediaItems.css", "Button/MediaKeys.css" }.Select(f => File.ReadAllText(Repo.Path_(["src", "Base.Ui", "Components", .. f.Split('/')]))));
        Assert.Contains(".selecting .media-pick { inset: 0; width: auto; height: auto; cursor: pointer; }", css);
        Assert.Contains(".media-item:is(:hover, :focus-within, .selecting) .media-pick > input { opacity: 1; }", css);
        Assert.Contains(".media-item:has(.media-pick > input:checked) { box-shadow: var(--raised-ticked); }", css);
    }

    [Fact]
    public void A_long_info_line_ends_in_an_ellipsis_the_rating_stays_whole_and_the_last_facts_drop_out_first()
    {
        var css = string.Concat(new[] { "Media/Media.css", "Media/MediaItems.css", "Button/MediaKeys.css" }.Select(f => File.ReadAllText(Repo.Path_(["src", "Base.Ui", "Components", .. f.Split('/')]))));
        Assert.Contains(".media-item-info { display: block; grid-column: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; }", css);     // text-overflow does nothing on a flex box
        Assert.Matches(@"\.media-item-meta \{ display: grid; grid-template-columns: minmax\(0, max-content\) auto minmax\(0, 1fr\);", css);
        Assert.Matches(@"\.media-item-facts \{[^}]*flex-wrap: wrap;[^}]*height: 1lh; overflow: hidden;", css);
    }

    [Fact]
    public void A_row_may_carry_a_state_and_a_line_of_the_pages_own_and_short_rows_stand_beside_each_other()
    {
        var item = new MediaItem("T", "/m") { State = new Text("waiting"), Line = new Text("asked yesterday") };
        var html = Render(item);
        Assert.Contains("class=\"media-item-state\">waiting<", html);
        Assert.Contains("class=\"media-item-line\">asked yesterday<", html);
        Assert.DoesNotContain("media-item-state", Render(new MediaItem("T", "/m") { State = new Text("waiting"), Availability = MediaAvailability.Have }));     // the availability wins
        Assert.Contains("class=\"media-items beside\"", Render(new MediaItemList(item) { Beside = true }));
        Assert.Contains("class=\"media-items\"", Render(new MediaItemList(item)));
    }
}
