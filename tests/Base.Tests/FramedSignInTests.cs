using Base.Web;
using Microsoft.AspNetCore.Http;

namespace Base.Tests;

/// <summary>The automatic hub sign-in of a page in a desk window (decision 467): one start per visit, never a loop.</summary>
public class FramedSignInTests
{
    [Fact]
    public void A_first_arrival_in_a_frame_starts_and_the_second_without_a_session_shows_the_button()
    {
        Assert.True(FramedSignIn.ShouldStart(true, true, false, "/items?id=3"));
        var back = FramedSignIn.Mark("/items?id=3");           // the way back of the automatic start
        Assert.Equal("/items?id=3&bd_auto=1", back);
        Assert.False(FramedSignIn.ShouldStart(true, true, false, back));          // no session came: the page asks for a press
        Assert.Equal(back, FramedSignIn.Mark(back));           // marking twice changes nothing
    }

    [Fact]
    public void Without_a_next_the_marker_goes_on_the_home_page_and_is_found_again()
    {
        var back = FramedSignIn.Mark(null);
        Assert.Equal("/?bd_auto=1", back);
        Assert.True(FramedSignIn.Marked(back));
        Assert.False(FramedSignIn.Marked("/x?bd_auto=10"));
    }

    [Fact]
    public void Outside_a_frame_without_a_hub_or_after_a_failed_flow_nothing_starts()
    {
        Assert.False(FramedSignIn.ShouldStart(false, true, false, null));
        Assert.False(FramedSignIn.ShouldStart(true, false, false, null));
        Assert.False(FramedSignIn.ShouldStart(true, true, true, null));
    }

    [Fact]
    public void A_frame_is_what_the_browser_says_it_is()
    {
        var frame = new DefaultHttpContext(); frame.Request.Headers["Sec-Fetch-Dest"] = "iframe";
        var top = new DefaultHttpContext(); top.Request.Headers["Sec-Fetch-Dest"] = "document";
        Assert.True(FramedSignIn.InFrame(frame.Request));
        Assert.False(FramedSignIn.InFrame(top.Request));
        Assert.False(FramedSignIn.InFrame(new DefaultHttpContext().Request));
    }

    [Fact]
    public void A_way_back_the_hub_would_drop_never_starts_by_itself()
    {
        Assert.True(FramedSignIn.ShouldStart(true, true, false, "/items?q=a"));
        Assert.False(FramedSignIn.ShouldStart(true, true, false, "/items?q=a,b"));                       // a comma: SafePath refuses, the marker would be lost
        Assert.False(FramedSignIn.ShouldStart(true, true, false, "/" + new string('a', 200)));           // too long with the marker
        Assert.All(new[] { "/items?q=a,b", "/x+y", "/a@b", "/a;b", "/a(b)", "/a!" }, n => Assert.False(FramedSignIn.ShouldStart(true, true, false, n)));
    }
}
