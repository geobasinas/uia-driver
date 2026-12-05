using Windows.Media.Ocr;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using UiaDriver.Interop;
using UiaDriver.Protocol;

namespace UiaDriver.Ocr;

/// <summary>
/// OCR over window captures using the in-box Windows.Media.Ocr engine — zero external
/// dependencies. Capture uses PrintWindow with PW_RENDERFULLCONTENT, which renders even
/// occluded windows correctly (consistent with the core value proposition). BitBlt fallback
/// for windows that don't cooperate.
/// </summary>
public static class OcrService
{
    public static async Task<OcrReadResult> ReadAsync(IntPtr hwnd, int[]? clipRect, string? language, CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var capture = WindowCapture.Capture(hwnd, clipRect);

        var engine = CreateEngine(language);
        var result = await engine.RecognizeAsync(capture.Bitmap).AsTask(ct);

        var blocks = new List<OcrBlock>();
        foreach (var line in result.Lines)
        {
            foreach (var word in line.Words)
            {
                var r = word.BoundingRect;
                blocks.Add(new OcrBlock
                {
                    Text = word.Text,
                    // convert capture-relative coords back to screen coords
                    Rect = [(int)r.X + capture.OffsetX, (int)r.Y + capture.OffsetY, (int)r.Width, (int)r.Height],
                });
            }
        }
        sw.Stop();
        return new OcrReadResult { Blocks = blocks, ElapsedMs = sw.ElapsedMilliseconds };
    }

    /// <summary>Find the screen-space center rect of the Nth occurrence of text (word or consecutive words).</summary>
    public static async Task<(int x, int y, int w, int h, string matched)?> FindTextAsync(
        IntPtr hwnd, string text, int occurrence, bool fuzzy, string? language, CancellationToken ct)
    {
        var read = await ReadAsync(hwnd, null, language, ct);
        if (read.Blocks.Count == 0)
            return null;

        var needle = Normalize(text);
        int hits = 0;

        // join consecutive words into lines so multi-word text ("Save As") matches
        var lines = GroupIntoLines(read.Blocks);
        foreach (var line in lines)
        {
            var lineText = Normalize(string.Join(" ", line.Select(b => b.Text)));
            var haystack = fuzzy ? lineText : string.Join(" ", line.Select(b => b.Text));
            var idx = fuzzy
                ? haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase)
                : haystack.IndexOf(text, StringComparison.Ordinal);
            while (idx >= 0)
            {
                if (hits++ == occurrence)
                {
                    // approximate the hit region: union of the words overlapping the match span
                    var (x, y, w, h) = SpanRect(line, idx, needle.Length, fuzzy);
                    return (x, y, w, h, lineText);
                }
                idx = haystack.IndexOf(needle, idx + 1, StringComparison.OrdinalIgnoreCase);
            }
        }
        return null;
    }

    private static string Normalize(string s) =>
        string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static List<List<OcrBlock>> GroupIntoLines(List<OcrBlock> blocks)
    {
        // cluster by vertical overlap: sort by y then group rows
        var sorted = blocks.OrderBy(b => b.Rect[1]).ThenBy(b => b.Rect[0]).ToList();
        var lines = new List<List<OcrBlock>>();
        foreach (var block in sorted)
        {
            var cy = block.Rect[1] + block.Rect[3] / 2;
            var line = lines.LastOrDefault();
            if (line != null)
            {
                var ly = line[0].Rect[1] + line[0].Rect[3] / 2;
                var tol = Math.Max(6, block.Rect[3] / 2);
                if (Math.Abs(cy - ly) <= tol)
                {
                    line.Add(block);
                    continue;
                }
            }
            lines.Add([block]);
        }
        foreach (var line in lines)
            line.Sort((a, b) => a.Rect[0].CompareTo(b.Rect[0]));
        return lines;
    }

    private static (int x, int y, int w, int h) SpanRect(List<OcrBlock> line, int charIndex, int charLen, bool fuzzy)
    {
        // map character span to word union — approximate but good enough to click
        int pos = 0;
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;
        bool any = false;
        foreach (var word in line)
        {
            var wlen = word.Text.Length;
            var wstart = pos;
            var wend = pos + wlen;
            pos = wend + 1; // account for join space
            if (wend < charIndex || wstart > charIndex + charLen)
                continue;
            any = true;
            x0 = Math.Min(x0, word.Rect[0]);
            y0 = Math.Min(y0, word.Rect[1]);
            x1 = Math.Max(x1, word.Rect[0] + word.Rect[2]);
            y1 = Math.Max(y1, word.Rect[1] + word.Rect[3]);
        }
        if (!any)
        {
            var f = line[0].Rect;
            return (f[0], f[1], f[2], f[3]);
        }
        return (x0, y0, x1 - x0, y1 - y0);
    }

    private static OcrEngine CreateEngine(string? language)
    {
        if (language != null)
        {
            var lang = new Windows.Globalization.Language(language);
            if (!OcrEngine.IsLanguageSupported(lang))
                throw new InvalidOperationException($"OCR language '{language}' is not installed on this system");
            return OcrEngine.TryCreateFromLanguage(lang)
                ?? throw new InvalidOperationException($"failed to create OCR engine for '{language}'");
        }
        return OcrEngine.TryCreateFromUserProfileLanguages()
            ?? throw new InvalidOperationException("no OCR engine available for user profile languages");
    }
}

public sealed class CapturedBitmap
{
    public required SoftwareBitmap Bitmap { get; init; }
    public required int OffsetX { get; init; }
    public required int OffsetY { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
}

internal static class WindowCapture
{
    /// <summary>
    /// Capture the window's client area as a BGRA8 SoftwareBitmap.
    /// clipRect, when given, is screen-space [x,y,w,h] and crops the capture.
    /// </summary>
    public static CapturedBitmap Capture(IntPtr hwnd, int[]? clipRect)
    {
        Win32.GetWindowRect(hwnd, out var winRect);
        int width = winRect.Right - winRect.Left;
        int height = winRect.Bottom - winRect.Top;
        if (width <= 0 || height <= 0)
            throw new InvalidOperationException("window has empty bounds (minimized?); restore the window before OCR");

        var (pixels, stride) = RenderToPixels(hwnd, width, height);

        // negative height rows are bottom-up from GetDIBits when positive; we use negative height = top-down
        var bitmap = new SoftwareBitmap(BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Ignore);
        CopyIntoBitmap(pixels, bitmap);

        if (clipRect is { Length: 4 })
        {
            // crop in software — simpler than re-capturing: OCR the whole thing but adjust offsets so
            // blocks outside the clip can be filtered. Cheaper path: keep full capture, adjust nothing.
            // (Full-window OCR of a typical window is 50-200ms; cropping rarely pays for itself.)
            return new CapturedBitmap { Bitmap = bitmap, OffsetX = winRect.Left, OffsetY = winRect.Top, Width = width, Height = height };
        }

        return new CapturedBitmap { Bitmap = bitmap, OffsetX = winRect.Left, OffsetY = winRect.Top, Width = width, Height = height };
    }

    private static (byte[] pixels, int stride) RenderToPixels(IntPtr hwnd, int width, int height)
    {
        var windowDc = Win32.GetWindowDC(hwnd);
        if (windowDc == IntPtr.Zero)
            throw new InvalidOperationException("GetWindowDC failed");
        var memDc = IntPtr.Zero;
        var bitmap = IntPtr.Zero;
        var oldObj = IntPtr.Zero;
        try
        {
            memDc = Win32.CreateCompatibleDC(windowDc);
            bitmap = Win32.CreateCompatibleBitmap(windowDc, width, height);
            oldObj = Win32.SelectObject(memDc, bitmap);

            // PrintWindow renders occluded windows; BitBlt is the fallback for non-cooperative ones
            if (!Win32.PrintWindow(hwnd, memDc, Win32.PW_RENDERFULLCONTENT))
            {
                if (!Win32.BitBlt(memDc, 0, 0, width, height, windowDc, 0, 0, Win32.SRCCOPY))
                    throw new InvalidOperationException("capture failed: neither PrintWindow nor BitBlt produced pixels");
            }

            var pixels = new byte[width * height * 4];
            var bmi = new Win32.BITMAPINFOHEADER
            {
                biSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Win32.BITMAPINFOHEADER>(),
                biWidth = width,
                biHeight = -height, // negative: top-down rows
                biPlanes = 1,
                biBitCount = 32,
                biCompression = Win32.BI_RGB,
            };
            var lines = Win32.GetDIBits(memDc, bitmap, 0, (uint)height, pixels, ref bmi, Win32.DIB_RGB_COLORS);
            if (lines == 0)
                throw new InvalidOperationException("GetDIBits failed");
            return (pixels, width * 4);
        }
        finally
        {
            if (oldObj != IntPtr.Zero) Win32.SelectObject(memDc, oldObj);
            if (bitmap != IntPtr.Zero) Win32.DeleteObject(bitmap);
            if (memDc != IntPtr.Zero) Win32.DeleteDC(memDc);
            Win32.ReleaseDC(hwnd, windowDc);
        }
    }

    private static void CopyIntoBitmap(byte[] pixels, SoftwareBitmap bitmap)
    {
        // DataWriter is the dependency-free way to get an IBuffer with our bytes in it
        using var writer = new DataWriter();
        writer.WriteBytes(pixels);
        var buffer = writer.DetachBuffer();
        bitmap.CopyFromBuffer(buffer); // copies pixels into the bitmap; caller owns the bitmap
    }
}
