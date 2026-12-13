using Base.Core;
using RapidOcrNet;
using SkiaSharp;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Tokens;

namespace Base.Ocr;

/// <summary>
/// The reader behind <see cref="IOcr"/> (OCR-01). One read at a time in the process; the engine is made on the first read and kept; ONNX runs on one thread; every read is cancelled after
/// <see cref="OcrOptions.Timeout"/>; a file over a limit is refused before it is decoded.
/// </summary>
internal sealed class OcrReader(OcrOptions options) : IOcr, IDisposable
{
    private readonly SemaphoreSlim _one = new(1, 1);
    private RapidOcr? _engine;

    public async Task<Result<OcrResult>> ReadAsync(string path, string mediaType, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var pdf = string.Equals(mediaType, "application/pdf", StringComparison.OrdinalIgnoreCase);
        if (!pdf && !(mediaType ?? "").StartsWith("image/", StringComparison.OrdinalIgnoreCase)) return Fail("ocr_unreadable", "Only pictures and PDF files can be read.");
        FileInfo file;
        try { file = new FileInfo(path); } catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return Fail("ocr_unreadable", "The file is not there."); }
        if (!file.Exists) return Fail("ocr_unreadable", "The file is not there.");
        if (file.Length > options.MaxBytes) return Fail("ocr_too_large", "The file is too large.");

        await _one.WaitAsync(ct);
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(options.Timeout);
            try
            {
                return await Task.Run(() => pdf ? ReadPdfAsync(path, limit.Token) : ReadPictureAsync(path, limit.Token), limit.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return Fail("ocr_timeout", "Reading took too long.");
            }
        }
        finally
        {
            _one.Release();
            Memory.GiveBack();      // a picture of many megapixels leaves native memory behind; hand it back (decision of 0.4.7)
        }
    }

    // ---- a picture ----

    private async Task<Result<OcrResult>> ReadPictureAsync(string path, CancellationToken ct)
    {
        byte[] data;
        try { data = await File.ReadAllBytesAsync(path, ct); } catch (IOException) { return Fail("ocr_unreadable", "The file could not be read."); }
        return await RecogniseAsync(data, 1, "ocr", ct);
    }

    private async Task<Result<OcrResult>> RecogniseAsync(byte[] data, int pages, string engineName, CancellationToken ct)
    {
        var (lines, error) = await RecogniseLinesAsync(data, 1, ct);
        return error is null ? new OcrResult(lines!, engineName, pages) : Fail(error, Message(error));
    }

    /// <summary>The lines of one picture; <paramref name="page"/> is written into each. An error code when the picture is refused or cannot be read.</summary>
    private async Task<(List<OcrLine>? Lines, string? Error)> RecogniseLinesAsync(byte[] data, int page, CancellationToken ct)
    {
        SKBitmap? grey;
        string? error;
        try { (grey, error) = Picture.Prepare(data, options, ct); }
        catch (Exception e) when (e is not OperationCanceledException) { return (null, "ocr_unreadable"); }
        if (grey is null) return (null, error);
        using (grey)
        {
            var engine = Engine();
            var lines = new List<OcrLine>();
            foreach (var strip in Layout.Strips(grey.Height, options.Strip, options.Overlap))
            {
                ct.ThrowIfCancellationRequested();
                using var bmp = new SKBitmap(grey.Width, strip.Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
                using (var canvas = new SKCanvas(bmp))
                    canvas.DrawBitmap(grey, new SKRect(0, strip.Y0, grey.Width, strip.Y0 + strip.Height), new SKRect(0, 0, grey.Width, strip.Height));
                RapidOcrNet.OcrResult found;
                try { found = await engine.DetectAsync(bmp, RapidOcrOptions.Default, null, ct); }
                catch (Exception e) when (e is not OperationCanceledException) { return (null, "ocr_unreadable"); }
                foreach (var block in found.TextBlocks)
                {
                    var pts = block.BoxPoints;
                    if (pts is null || pts.Length == 0 || string.IsNullOrWhiteSpace(block.Text)) continue;
                    float x0 = pts.Min(p => (float)p.X), x1 = pts.Max(p => (float)p.X);
                    float y0 = pts.Min(p => (float)p.Y) + strip.Y0, y1 = pts.Max(p => (float)p.Y) + strip.Y0;
                    if (!strip.Keeps((y0 + y1) / 2)) continue;       // the neighbouring strip owns this line
                    var scores = block.CharScores;
                    lines.Add(new OcrLine(block.Text, x0, y0, x1, y1, scores is { Length: > 0 } ? scores.Average() : 0f, page));
                }
            }
            return (lines, null);
        }
    }

    // ---- a PDF ----

    private async Task<Result<OcrResult>> ReadPdfAsync(string path, CancellationToken ct)
    {
        // the pages are counted from the bytes BEFORE a PDF library opens the file (a lying /Count or a broken table must not decide)
        int? counted;
        try
        {
            await using var stream = File.OpenRead(path);
            counted = PdfPages.Count(stream, ct);
        }
        catch (IOException) { return Fail("ocr_unreadable", "The file could not be read."); }
        if (counted is null) return Fail("ocr_unreadable", "The PDF has no pages this reader finds.");
        if (counted > options.MaxPdfPages) return Fail("ocr_too_many_pages", "The PDF has too many pages.");

        var lines = new List<OcrLine>();
        var recognised = false;
        PdfDocument doc;
        try { doc = PdfDocument.Open(path); }
        catch (Exception e) when (e is not OperationCanceledException) { return Fail("ocr_unreadable", "The PDF could not be opened."); }
        using (doc)
        {
            int pageCount;
            try { pageCount = doc.NumberOfPages; } catch (Exception e) when (e is not OperationCanceledException) { return Fail("ocr_unreadable", "The PDF could not be read."); }
            if (pageCount > options.MaxPdfPages) return Fail("ocr_too_many_pages", "The PDF has too many pages.");
            for (var number = 1; number <= pageCount; number++)
            {
                ct.ThrowIfCancellationRequested();
                byte[]? image = null;
                try
                {
                    var page = doc.GetPage(number);
                    var letters = page.Letters.Count(l => l.Value.Length > 0 && char.IsLetterOrDigit(l.Value[0]));
                    var share = 0d;
                    foreach (var im in page.GetImages()) share = Math.Max(share, im.BoundingBox.Width * im.BoundingBox.Height / (page.Width * page.Height));
                    if (Layout.IsDigital(letters, share, options))
                    {
                        lines.AddRange(Layout.Lines(page.GetWords().Select(w => (w.Text, (float)w.BoundingBox.Left, (float)(page.Height - w.BoundingBox.Top), (float)w.BoundingBox.Right, (float)(page.Height - w.BoundingBox.Bottom))), number));
                        continue;
                    }
                    image = LargestImage(page);
                }
                catch (Exception e) when (e is not OperationCanceledException) { return Fail("ocr_unreadable", "The PDF could not be read."); }
                if (image is null) continue;                          // a page with neither text nor a picture: nothing to read
                recognised = true;
                var (found, error) = await RecogniseLinesAsync(image, number, ct);
                if (error is not null) return Fail(error, Message(error));
                lines.AddRange(found!);
            }
            var engine = "pdf_text";
            if (recognised) engine = "ocr";
            return new OcrResult(lines, engine, pageCount);
        }
    }

    /// <summary>The largest picture of a page as bytes the picture decoder reads (png, or the jpeg as it is stored), null when there is none or it cannot be had.</summary>
    private byte[]? LargestImage(Page page)
    {
        IPdfImage? best = null;
        foreach (var im in page.GetImages())
            if (best is null || (long)im.WidthInSamples * im.HeightInSamples > (long)best.WidthInSamples * best.HeightInSamples) best = im;
        if (best is null) return null;
        // the same limit as for a picture file, checked on the sample count BEFORE the library turns it into a png
        if ((long)best.WidthInSamples * best.HeightInSamples > 40_000_000) throw new InvalidDataException("image too large");
        if (best.ImageDictionary.TryGet(NameToken.Filter, out var filter) && (filter.ToString() ?? "").Contains("DCT") && best.TryGetBytesAsMemory(out var raw) && raw.Length > 0) return raw.ToArray();
        return best.TryGetPng(out var png) && png is { Length: > 0 } ? png : null;
    }

    // ---- the engine ----

    private RapidOcr Engine()
    {
        if (_engine is not null) return _engine;
        var engine = new RapidOcr();
        engine.InitModels(numThread: 1);        // the models of the package (PP-OCRv5, latin), ONNX on one thread
        return _engine = engine;
    }

    private static Result<OcrResult> Fail(string code, string message) => new Error(ErrorKind.Invalid, code, message);

    private static string Message(string code) => code switch
    {
        "ocr_too_large" => "The picture is too large.",
        "ocr_too_many_pages" => "The PDF has too many pages.",
        "ocr_timeout" => "Reading took too long.",
        _ => "The file could not be read.",
    };

    public void Dispose()
    {
        _engine?.Dispose();
        _one.Dispose();
    }
}
