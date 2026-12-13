using Base.Ocr;
using SkiaSharp;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Base.Tests;

// Drawing one page of a PDF as a picture (OCR-01): the PDF is made in the test, no fixture file.
public class PdfRenderTests
{
    private static byte[] Pdf(int pages)
    {
        var b = new PdfDocumentBuilder();
        for (var i = 0; i < pages; i++) b.AddPage(PageSize.A4).AddText("page " + (i + 1), 24, new PdfPoint(60, 700), b.AddStandard14Font(Standard14Font.Helvetica));
        return b.Build();
    }

    private static async Task<Base.Core.Result<byte[]>> Render(byte[] bytes, int page, int width)
    {
        var dir = Directory.CreateTempSubdirectory("base-pdfrender-");
        try
        {
            var path = Path.Combine(dir.FullName, "a.pdf");
            File.WriteAllBytes(path, bytes);
            return await new PdfRender().RenderPageAsync(path, page, width, CancellationToken.None);
        }
        finally { dir.Delete(true); }
    }

    private static SKImageInfo Info(byte[] picture) => SKCodec.Create(new SKMemoryStream(picture))!.Info;

    [Fact]
    public async Task Page_one_of_a_two_page_PDF_is_drawn_at_the_asked_width_and_page_three_is_refused()
    {
        var pdf = Pdf(2);
        var one = await Render(pdf, 0, 300);
        Assert.True(one.Ok, one.Error?.Code);
        var info = Info(one.Value);
        Assert.Equal(300, info.Width);
        Assert.Equal(SKEncodedImageFormat.Webp, SKCodec.Create(new SKMemoryStream(one.Value))!.EncodedFormat);
        Assert.InRange(info.Height, 380, 460);                       // A4 on 300 pixels
        Assert.True((await Render(pdf, 1, 300)).Ok);
        Assert.Equal("ocr_no_such_page", (await Render(pdf, 2, 300)).Error!.Code);
        Assert.Equal("ocr_no_such_page", (await Render(pdf, -1, 300)).Error!.Code);
    }

    [Fact]
    public async Task Garbage_and_a_missing_file_are_unreadable_and_never_throw()
    {
        Assert.Equal("ocr_unreadable", (await Render("this is no pdf"u8.ToArray(), 0, 300)).Error!.Code);
        Assert.Equal("ocr_unreadable", (await Render(Pdf(1)[..200], 0, 300)).Error!.Code);
        var gone = await new PdfRender().RenderPageAsync(Path.Combine(Path.GetTempPath(), "base-pdfrender-none.pdf"), 0, 300, CancellationToken.None);
        Assert.Equal("ocr_unreadable", gone.Error!.Code);
    }

    [Fact]
    public async Task The_width_is_clamped_to_64_and_1600()
    {
        var pdf = Pdf(1);
        Assert.Equal(1600, Info((await Render(pdf, 0, 100_000)).Value).Width);
        Assert.Equal(64, Info((await Render(pdf, 0, 1)).Value).Width);
    }

    [Fact]
    public async Task Two_renders_at_once_run_one_after_another()
    {
        var dir = Directory.CreateTempSubdirectory("base-pdfrender-");
        try
        {
            var path = Path.Combine(dir.FullName, "a.pdf");
            File.WriteAllBytes(path, Pdf(2));
            var render = new PdfRender();
            using var cancelled = new CancellationTokenSource();
            var first = render.RenderPageAsync(path, 0, 1600, CancellationToken.None);
            var second = render.RenderPageAsync(path, 1, 1600, CancellationToken.None);
            var both = await Task.WhenAll(first, second);
            Assert.All(both, r => Assert.True(r.Ok, r.Error?.Code));
            // the gate is shared by every instance: a render waiting behind another is cancelled while it waits, without a picture
            var held = render.RenderPageAsync(path, 0, 1600, CancellationToken.None);
            var waiting = new PdfRender().RenderPageAsync(path, 0, 1600, cancelled.Token);
            cancelled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
            Assert.True((await held).Ok);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public async Task A_very_tall_page_is_drawn_narrower_inside_the_box_never_as_a_huge_picture()
    {
        var b = new PdfDocumentBuilder();
        b.AddPage(100, 4000).AddText("tall", 12, new PdfPoint(10, 3900), b.AddStandard14Font(Standard14Font.Helvetica));
        var r = await Render(b.Build(), 0, 300);
        Assert.True(r.Ok);
        var info = Info(r.Value!);
        Assert.True(info.Height <= 1200, $"height {info.Height}");
        Assert.True(info.Width <= 300, $"width {info.Width}");
    }
}
