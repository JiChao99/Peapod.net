using System.Runtime.InteropServices;
using AwAUI;
using AwAUI.Graphics;
using AwAUI.Imaging;
using AwAUI.UI;
using Peapod.Core;

namespace Peapod;

/// <summary>
/// 页面截图兜底服务：AwAUI 0.2.16+ 的 WebViewController.CaptureSnapshotAsync 是首选实现（见 WebViewPageHost），
/// 这里仅在原生快照不可用或失败时抓取屏幕上的原生窗口区域再裁剪（Linux: X11 XGetImage；Windows: GDI BitBlt）。
/// macOS 没有屏幕抓取兜底，直接依赖原生快照。详见 docs/BLOCKERS.md。
/// </summary>
public static class PlatformCapture
{
    public static Window? Window { get; set; }

    public static Task<byte[]?> CapturePageAsync(PageRecord page) => Task.Run(() => Capture(page));

    private static byte[]? Capture(PageRecord page)
    {
        if (page.Host is not WebViewPageHost host)
        {
            return null;
        }
        var handle = host.Controller.CurrentHandle.Handle;
        try
        {
            if (OperatingSystem.IsLinux())
            {
                return X11Capture.Capture(handle) ?? X11Capture.CaptureWindow(Window);
            }
            if (OperatingSystem.IsWindows())
            {
                return Win32Capture.Capture(handle) ?? Win32Capture.CaptureWindow(Window);
            }
        }
        catch
        {
            return null;
        }
        return null;
    }
}

/// <summary>X11 屏幕区域抓取：按原生子窗口（或主窗口）的绝对坐标取根窗口图像并编码 PNG。</summary>
internal static class X11Capture
{
    private const int ZPixmap = 2;
    private static readonly ulong AllPlanes = ulong.MaxValue;

    [DllImport("libX11.so.6", EntryPoint = "XOpenDisplay")]
    private static extern IntPtr XOpenDisplay(IntPtr displayName);

    [DllImport("libX11.so.6", EntryPoint = "XCloseDisplay")]
    private static extern int XCloseDisplay(IntPtr display);

    [DllImport("libX11.so.6", EntryPoint = "XDefaultRootWindow")]
    private static extern ulong XDefaultRootWindow(IntPtr display);

    [DllImport("libX11.so.6", EntryPoint = "XTranslateCoordinates")]
    private static extern int XTranslateCoordinates(IntPtr display, ulong srcWindow, ulong destWindow,
        int srcX, int srcY, out int destX, out int destY, out ulong child);

    [DllImport("libX11.so.6", EntryPoint = "XGetWindowAttributes")]
    private static extern int XGetWindowAttributes(IntPtr display, ulong window, IntPtr attributes);

    [DllImport("libX11.so.6", EntryPoint = "XGetImage")]
    private static extern IntPtr XGetImage(IntPtr display, ulong drawable, int x, int y,
        ulong width, ulong height, ulong planeMask, int format);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DestroyImageDelegate(IntPtr ximage);

    public static byte[]? Capture(IntPtr nativeHandle)
    {
        if (nativeHandle == IntPtr.Zero)
        {
            return null;
        }
        var display = XOpenDisplay(IntPtr.Zero);
        if (display == IntPtr.Zero)
        {
            return null;
        }
        try
        {
            var root = XDefaultRootWindow(display);
            var window = (ulong)nativeHandle;
            if (XTranslateCoordinates(display, window, root, 0, 0, out var x, out var y, out _) == 0)
            {
                return null;
            }
            if (!TryReadSize(display, window, out var width, out var height))
            {
                return null;
            }
            return Grab(display, root, x, y, width, height);
        }
        finally
        {
            XCloseDisplay(display);
        }
    }

    /// <summary>兜底：抓主窗口的客户区（所有页面都摆在窗口内时，整窗截图仍可用）。</summary>
    public static byte[]? CaptureWindow(Window? window)
    {
        if (window is null)
        {
            return null;
        }
        var display = XOpenDisplay(IntPtr.Zero);
        if (display == IntPtr.Zero)
        {
            return null;
        }
        try
        {
            var root = XDefaultRootWindow(display);
            var pos = window.Position;
            var size = window.ClientSize;
            var x = (int)Math.Round(pos.X);
            var y = (int)Math.Round(pos.Y);
            var w = (int)Math.Round(size.Width);
            var h = (int)Math.Round(size.Height);
            if (w <= 0 || h <= 0)
            {
                return null;
            }
            return Grab(display, root, x, y, w, h);
        }
        finally
        {
            XCloseDisplay(display);
        }
    }

    private static bool TryReadSize(IntPtr display, ulong window, out int width, out int height)
    {
        width = 0;
        height = 0;
        // XWindowAttributes：width @8、height @12（64 位布局，见 Xlib.h）。
        var attrs = Marshal.AllocHGlobal(160);
        try
        {
            if (XGetWindowAttributes(display, window, attrs) == 0)
            {
                return false;
            }
            width = Marshal.ReadInt32(attrs, 8);
            height = Marshal.ReadInt32(attrs, 12);
            return width > 0 && height > 0;
        }
        finally
        {
            Marshal.FreeHGlobal(attrs);
        }
    }

    private static unsafe byte[]? Grab(IntPtr display, ulong drawable, int x, int y, int width, int height)
    {
        var image = XGetImage(display, drawable, x, y, (ulong)width, (ulong)height, AllPlanes, ZPixmap);
        if (image == IntPtr.Zero)
        {
            return null;
        }
        try
        {
            var data = (byte*)Marshal.ReadIntPtr(image, 16);
            if (data == null)
            {
                return null;
            }
            var bytesPerLine = Marshal.ReadInt32(image, 44);
            var bitsPerPixel = Marshal.ReadInt32(image, 48);
            var byteOrder = Marshal.ReadInt32(image, 24);
            var redMask = (ulong)Marshal.ReadInt64(image, 56);
            var greenMask = (ulong)Marshal.ReadInt64(image, 64);
            var blueMask = (ulong)Marshal.ReadInt64(image, 72);
            var bpp = bitsPerPixel / 8;
            if (bpp < 2 || bytesPerLine <= 0)
            {
                return null;
            }
            var rgba = new byte[width * height * 4];
            var (rShift, rMax) = MaskInfo(redMask);
            var (gShift, gMax) = MaskInfo(greenMask);
            var (bShift, bMax) = MaskInfo(blueMask);
            for (var row = 0; row < height; row++)
            {
                var src = data + row * bytesPerLine;
                var dst = row * width * 4;
                for (var col = 0; col < width; col++)
                {
                    ulong pixel = 0;
                    var p = src + col * bpp;
                    if (bpp >= 4)
                    {
                        pixel = byteOrder == 0
                            ? (ulong)(p[0] | (p[1] << 8) | (p[2] << 16) | (p[3] << 24))
                            : (ulong)((p[0] << 24) | (p[1] << 16) | (p[2] << 8) | p[3]);
                    }
                    else if (bpp == 2)
                    {
                        pixel = byteOrder == 0
                            ? (ulong)(p[0] | (p[1] << 8))
                            : (ulong)((p[0] << 8) | p[1]);
                    }
                    rgba[dst] = Scale((pixel & redMask) >> rShift, rMax);
                    rgba[dst + 1] = Scale((pixel & greenMask) >> gShift, gMax);
                    rgba[dst + 2] = Scale((pixel & blueMask) >> bShift, bMax);
                    rgba[dst + 3] = 255;
                    dst += 4;
                }
            }
            using var bitmap = Bitmap.FromRgbaUnpremultiplied(rgba, new PixelSize(width, height));
            return PngCodec.Encode(bitmap);
        }
        finally
        {
            // XDestroyImage 是宏：直接调用 XImage 自带的 destroy 函数指针，避免泄漏 data。
            var destroy = Marshal.ReadIntPtr(image, 96);
            if (destroy != IntPtr.Zero)
            {
                Marshal.GetDelegateForFunctionPointer<DestroyImageDelegate>(destroy)(image);
            }
            else
            {
                XFree(image);
            }
        }
    }

    [DllImport("libX11.so.6", EntryPoint = "XFree")]
    private static extern int XFree(IntPtr data);

    private static (int Shift, ulong Max) MaskInfo(ulong mask)
    {
        if (mask == 0)
        {
            return (0, 0);
        }
        var shift = 0;
        var m = mask;
        while ((m & 1) == 0)
        {
            m >>= 1;
            shift++;
        }
        return (shift, m);
    }

    private static byte Scale(ulong value, ulong max) =>
        max == 0 ? (byte)0 : (byte)Math.Clamp(value * 255 / max, 0, 255);
}

/// <summary>Windows 屏幕区域抓取：GDI BitBlt 到 DIB，再按 BGRA→RGBA 转换编码 PNG。</summary>
internal static class Win32Capture
{
    private const int SRCCOPY = 0x00CC0020;
    private const int BI_RGB = 0;
    private const int DIB_RGB_COLORS = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ClrUsed;
        public int ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public BitmapInfoHeader Header;
        public uint Colors;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetWindowRect(IntPtr hWnd, out Rect rect);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int w, int h);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr hdcDest, int x, int y, int w, int h,
        IntPtr hdcSrc, int sx, int sy, int rop);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr hdc, IntPtr bmp, uint start, uint lines,
        byte[] bits, ref BitmapInfo info, uint usage);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);

    public static byte[]? Capture(IntPtr nativeHandle)
    {
        if (nativeHandle == IntPtr.Zero || GetWindowRect(nativeHandle, out var rect) == IntPtr.Zero)
        {
            return null;
        }
        var w = rect.Right - rect.Left;
        var h = rect.Bottom - rect.Top;
        if (w <= 0 || h <= 0)
        {
            return null;
        }
        return Grab(rect.Left, rect.Top, w, h);
    }

    public static byte[]? CaptureWindow(Window? window)
    {
        if (window is null)
        {
            return null;
        }
        var pos = window.Position;
        var size = window.ClientSize;
        var w = (int)Math.Round(size.Width);
        var h = (int)Math.Round(size.Height);
        if (w <= 0 || h <= 0)
        {
            return null;
        }
        return Grab((int)Math.Round(pos.X), (int)Math.Round(pos.Y), w, h);
    }

    private static byte[]? Grab(int x, int y, int width, int height)
    {
        var screenDc = GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero)
        {
            return null;
        }
        var memDc = CreateCompatibleDC(screenDc);
        var bitmap = CreateCompatibleBitmap(screenDc, width, height);
        var previous = SelectObject(memDc, bitmap);
        try
        {
            if (!BitBlt(memDc, 0, 0, width, height, screenDc, x, y, SRCCOPY))
            {
                return null;
            }
            var info = new BitmapInfo
            {
                Header = new BitmapInfoHeader
                {
                    Size = Marshal.SizeOf<BitmapInfoHeader>(),
                    Width = width,
                    Height = -height, // 自上而下
                    Planes = 1,
                    BitCount = 32,
                    Compression = BI_RGB,
                },
            };
            var bgra = new byte[width * height * 4];
            if (GetDIBits(memDc, bitmap, 0, (uint)height, bgra, ref info, DIB_RGB_COLORS) == 0)
            {
                return null;
            }
            var rgba = new byte[bgra.Length];
            for (var i = 0; i < bgra.Length; i += 4)
            {
                rgba[i] = bgra[i + 2];
                rgba[i + 1] = bgra[i + 1];
                rgba[i + 2] = bgra[i];
                rgba[i + 3] = 255;
            }
            using var bmp = AwAUI.Graphics.Bitmap.FromRgbaUnpremultiplied(rgba, new PixelSize(width, height));
            return PngCodec.Encode(bmp);
        }
        finally
        {
            SelectObject(memDc, previous);
            DeleteObject(bitmap);
            DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }
}
