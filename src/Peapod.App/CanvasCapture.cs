using AwAUI;
using AwAUI.Graphics;
using AwAUI.Imaging;
using Peapod.Core;

namespace Peapod;

/// <summary>自由画布整图截图：按页面布局拼接每页快照，失败页绘制带名称的占位图。</summary>
public static class CanvasCapture
{
    private const int HeaderH = 40;
    private const int MaxDimension = 8192;
    private const double MaxPixels = 16_000_000;

    public static async Task<string?> CaptureCanvasAsync(PeapodEngine engine, string lang)
    {
        try
        {
            var pages = engine.PagesSnapshot().Where(p => !p.Closed).ToList();
            if (pages.Count == 0)
            {
                engine.SetNotice(I18n.Tr(lang, "err.canvasShot", I18n.Tr(lang, "err.noPages")));
                return null;
            }
            var shots = await Task.WhenAll(pages.Select(async p =>
            {
                var (_, png, _) = await engine.CapturePNGAsync(p.Id, PeapodEngine.CaptureTimeout).ConfigureAwait(false);
                return png;
            })).ConfigureAwait(false);
            var pngMap = new Dictionary<string, byte[]?>(StringComparer.Ordinal);
            for (var i = 0; i < pages.Count; i++)
            {
                pngMap[pages[i].Id] = shots[i];
            }
            var bytes = Compose(pages, pngMap);
            var baseName = string.IsNullOrWhiteSpace(engine.ShotName) ? "canvas" : engine.ShotName.Trim();
            var dir = Artifacts.ScreenshotDir(baseName);
            var path = Path.Combine(dir, "canvas.png");
            await File.WriteAllBytesAsync(path, bytes).ConfigureAwait(false);
            engine.SetNotice(I18n.Tr(lang, "notice.canvasShot", path));
            return path;
        }
        catch (Exception ex)
        {
            engine.SetNotice(I18n.Tr(lang, "err.canvasShot", ex.Message));
            return null;
        }
    }

    private static byte[] Compose(List<PageRecord> pages, Dictionary<string, byte[]?> shots)
    {
        double maxX = 0, maxY = 0;
        foreach (var p in pages)
        {
            var h = p.CanvasW * p.ResH / Math.Max(1, p.ResW) + HeaderH;
            maxX = Math.Max(maxX, p.CanvasX + p.CanvasW);
            maxY = Math.Max(maxY, p.CanvasY + h);
        }
        var rawW = Math.Ceiling(Math.Max(1, maxX) + 16);
        var rawH = Math.Ceiling(Math.Max(1, maxY) + 16);
        var scale = 1.0;
        if (rawW > MaxDimension)
        {
            scale = Math.Min(scale, MaxDimension / rawW);
        }
        if (rawH > MaxDimension)
        {
            scale = Math.Min(scale, MaxDimension / rawH);
        }
        if (rawW * rawH > MaxPixels)
        {
            scale = Math.Min(scale, Math.Sqrt(MaxPixels / (rawW * rawH)));
        }
        scale = Math.Max(scale, 0.05);
        var outW = Math.Max(1, (int)Math.Floor(rawW * scale));
        var outH = Math.Max(1, (int)Math.Floor(rawH * scale));
        if ((long)outW * outH > MaxPixels)
        {
            var shrink = Math.Sqrt(MaxPixels / ((double)outW * outH));
            outW = Math.Max(1, (int)(outW * shrink));
            outH = Math.Max(1, (int)(outH * shrink));
        }
        var dst = new byte[outW * outH * 4];
        FillRect(dst, outW, outH, 0, 0, outW, outH, 20, 20, 20, 255);
        var headerH = Math.Max(1, (int)Math.Round(HeaderH * scale));
        foreach (var p in pages)
        {
            var x = (int)Math.Round(p.CanvasX * scale);
            var y = (int)Math.Round(p.CanvasY * scale);
            var w = Math.Max(1, (int)Math.Round(p.CanvasW * scale));
            var bodyH = Math.Max(1, (int)Math.Round(p.CanvasW * scale * p.ResH / Math.Max(1, p.ResW)));
            FillRect(dst, outW, outH, x, y, w, bodyH + headerH, 36, 36, 40, 255);
            FillRect(dst, outW, outH, x, y, w, headerH, 52, 52, 60, 255);
            if (headerH >= 14)
            {
                DrawText(dst, outW, outH, x + 10, y + Math.Max(2, (headerH - 7) / 2), Truncate(p.Name, 40), 235, 235, 240);
            }
            byte[]? png = shots.GetValueOrDefault(p.Id);
            if (png is not null && png.Length > 0)
            {
                try
                {
                    using var bmp = PngCodec.Decode(png);
                    var src = bmp.ToRgbaUnpremultiplied();
                    BlitScaled(dst, outW, outH, x, y + headerH, w, bodyH, src, bmp.Width, bmp.Height);
                    continue;
                }
                catch
                {
                    // fall through to placeholder
                }
            }
            FillRect(dst, outW, outH, x + 1, y + headerH, w - 2, bodyH - 2, 48, 48, 54, 255);
            var msg = "NO SCREENSHOT";
            var tw = msg.Length * 6;
            DrawText(dst, outW, outH, x + Math.Max(8, (w - tw) / 2), y + headerH + Math.Max(8, bodyH / 2 - 4), msg, 180, 180, 190);
        }
        using var result = Bitmap.FromRgbaUnpremultiplied(dst, new PixelSize(outW, outH));
        return PngCodec.Encode(result);
    }

    private static void FillRect(byte[] dst, int dw, int dh, int x, int y, int w, int h, byte r, byte g, byte b, byte a)
    {
        var x0 = Math.Max(0, x);
        var y0 = Math.Max(0, y);
        var x1 = Math.Min(dw, x + w);
        var y1 = Math.Min(dh, y + h);
        for (var yy = y0; yy < y1; yy++)
        {
            var row = yy * dw * 4;
            for (var xx = x0; xx < x1; xx++)
            {
                var i = row + xx * 4;
                dst[i] = r;
                dst[i + 1] = g;
                dst[i + 2] = b;
                dst[i + 3] = a;
            }
        }
    }

    private static void BlitScaled(byte[] dst, int dw, int dh, int dx, int dy, int destW, int destH,
        byte[] src, int sw, int sh)
    {
        if (sw <= 0 || sh <= 0 || destW <= 0 || destH <= 0)
        {
            return;
        }
        for (var y = 0; y < destH; y++)
        {
            var ty = dy + y;
            if (ty < 0 || ty >= dh)
            {
                continue;
            }
            var fy = (y + 0.5) * sh / destH - 0.5;
            var y0 = Math.Clamp((int)Math.Floor(fy), 0, sh - 1);
            var y1 = Math.Clamp(y0 + 1, 0, sh - 1);
            var wy = Math.Clamp(fy - Math.Floor(fy), 0, 1);
            for (var x = 0; x < destW; x++)
            {
                var tx = dx + x;
                if (tx < 0 || tx >= dw)
                {
                    continue;
                }
                var fx = (x + 0.5) * sw / destW - 0.5;
                var x0 = Math.Clamp((int)Math.Floor(fx), 0, sw - 1);
                var x1 = Math.Clamp(x0 + 1, 0, sw - 1);
                var wx = Math.Clamp(fx - Math.Floor(fx), 0, 1);
                var i00 = (y0 * sw + x0) * 4;
                var i10 = (y0 * sw + x1) * 4;
                var i01 = (y1 * sw + x0) * 4;
                var i11 = (y1 * sw + x1) * 4;
                var o = (ty * dw + tx) * 4;
                for (var c = 0; c < 4; c++)
                {
                    var top = src[i00 + c] * (1 - wx) + src[i10 + c] * wx;
                    var bottom = src[i01 + c] * (1 - wx) + src[i11 + c] * wx;
                    dst[o + c] = (byte)Math.Clamp(top * (1 - wy) + bottom * wy, 0, 255);
                }
                dst[o + 3] = 255;
            }
        }
    }

    private static string Truncate(string? s, int max)
    {
        s ??= "";
        return s.Length <= max ? s : s[..max];
    }

    private static void DrawText(byte[] dst, int dw, int dh, int x, int y, string text, byte r, byte g, byte b)
    {
        var cx = x;
        foreach (var ch in text)
        {
            var glyph = Glyph(ch);
            if (glyph is null)
            {
                cx += 6;
                continue;
            }
            for (var row = 0; row < 7; row++)
            {
                for (var col = 0; col < 5; col++)
                {
                    if (glyph[row][col] == '1')
                    {
                        FillRect(dst, dw, dh, cx + col, y + row, 1, 1, r, g, b, 255);
                    }
                }
            }
            cx += 6;
        }
    }

    private static readonly Dictionary<char, string[]> Font = new()
    {
        [' '] = ["00000","00000","00000","00000","00000","00000","00000"],
        ['-'] = ["00000","00000","00000","11111","00000","00000","00000"],
        ['_'] = ["00000","00000","00000","00000","00000","00000","11111"],
        ['.'] = ["00000","00000","00000","00000","00000","01100","01100"],
        [':'] = ["00000","01100","01100","00000","01100","01100","00000"],
        ['/'] = ["00001","00010","00100","01000","10000","00000","00000"],
        ['?'] = ["01110","10001","00001","00010","00100","00000","00100"],
        ['0'] = ["01110","10001","10011","10101","11001","10001","01110"],
        ['1'] = ["00100","01100","00100","00100","00100","00100","01110"],
        ['2'] = ["01110","10001","00001","00010","00100","01000","11111"],
        ['3'] = ["11110","00001","00001","01110","00001","00001","11110"],
        ['4'] = ["00010","00110","01010","10010","11111","00010","00010"],
        ['5'] = ["11111","10000","10000","11110","00001","00001","11110"],
        ['6'] = ["01110","10000","10000","11110","10001","10001","01110"],
        ['7'] = ["11111","00001","00010","00100","01000","01000","01000"],
        ['8'] = ["01110","10001","10001","01110","10001","10001","01110"],
        ['9'] = ["01110","10001","10001","01111","00001","00001","01110"],
        ['A'] = ["01110","10001","10001","11111","10001","10001","10001"],
        ['B'] = ["11110","10001","10001","11110","10001","10001","11110"],
        ['C'] = ["01110","10001","10000","10000","10000","10001","01110"],
        ['D'] = ["11110","10001","10001","10001","10001","10001","11110"],
        ['E'] = ["11111","10000","10000","11110","10000","10000","11111"],
        ['F'] = ["11111","10000","10000","11110","10000","10000","10000"],
        ['G'] = ["01110","10001","10000","10111","10001","10001","01111"],
        ['H'] = ["10001","10001","10001","11111","10001","10001","10001"],
        ['I'] = ["01110","00100","00100","00100","00100","00100","01110"],
        ['J'] = ["00111","00010","00010","00010","00010","10010","01100"],
        ['K'] = ["10001","10010","10100","11000","10100","10010","10001"],
        ['L'] = ["10000","10000","10000","10000","10000","10000","11111"],
        ['M'] = ["10001","11011","10101","10101","10001","10001","10001"],
        ['N'] = ["10001","11001","10101","10011","10001","10001","10001"],
        ['O'] = ["01110","10001","10001","10001","10001","10001","01110"],
        ['P'] = ["11110","10001","10001","11110","10000","10000","10000"],
        ['Q'] = ["01110","10001","10001","10001","10101","10010","01101"],
        ['R'] = ["11110","10001","10001","11110","10100","10010","10001"],
        ['S'] = ["01111","10000","10000","01110","00001","00001","11110"],
        ['T'] = ["11111","00100","00100","00100","00100","00100","00100"],
        ['U'] = ["10001","10001","10001","10001","10001","10001","01110"],
        ['V'] = ["10001","10001","10001","10001","10001","01010","00100"],
        ['W'] = ["10001","10001","10001","10101","10101","11011","10001"],
        ['X'] = ["10001","10001","01010","00100","01010","10001","10001"],
        ['Y'] = ["10001","10001","01010","00100","00100","00100","00100"],
        ['Z'] = ["11111","00001","00010","00100","01000","10000","11111"],
    };

    private static string[]? Glyph(char ch)
    {
        if (char.IsAsciiLetterLower(ch))
        {
            ch = char.ToUpperInvariant(ch);
        }
        return Font.GetValueOrDefault(ch) ?? Font['?'];
    }
}
