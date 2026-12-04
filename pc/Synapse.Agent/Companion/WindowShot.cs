using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Synapse.Agent.Companion;

/// <summary>
/// One small picture of one window, for the vision model, taken only when the user presses Look or
/// asks a question (never by the automatic looks). It is the window's own content (not whatever is
/// on top of it), shrunk to at most 1024 pixels on its longest side and sent as a JPEG; it is held
/// in memory for the one request and never written anywhere. Callers must already have passed
/// <see cref="WindowReader.Allowed"/> and found no password field.
/// </summary>
public static class WindowShot
{
    public const int MaxSide = 1024;
    private const int PwRenderFullContent = 2;

    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect r);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, int flags);

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int L, T, R, B; }

    /// <summary>The picture as base64 JPEG, or null when the window can't be captured (minimised, blank, error).</summary>
    public static string? Capture(IntPtr hwnd)
    {
        try
        {
            if (hwnd == IntPtr.Zero || IsIconic(hwnd) || !GetWindowRect(hwnd, out var r)) return null;
            int w = r.R - r.L, h = r.B - r.T;
            if (w < 80 || h < 60) return null;

            using var full = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(full))
            {
                var hdc = g.GetHdc();
                try { if (!PrintWindow(hwnd, hdc, PwRenderFullContent)) return null; }
                finally { g.ReleaseHdc(hdc); }
            }
            if (Blank(full)) return null;

            var k = Math.Min(1.0, (double)MaxSide / Math.Max(w, h));
            int tw = Math.Max(1, (int)(w * k)), th = Math.Max(1, (int)(h * k));
            using var small = new Bitmap(tw, th, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(small))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(full, 0, 0, tw, th);
            }
            var jpeg = ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg");
            using var ep = new EncoderParameters(1);
            ep.Param[0] = new EncoderParameter(Encoder.Quality, 70L);
            using var ms = new MemoryStream();
            small.Save(ms, jpeg, ep);
            return Convert.ToBase64String(ms.ToArray());
        }
        catch (Exception e) when (e is ExternalException or ArgumentException or InvalidOperationException or OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>Some GPU-drawn windows come back as a flat black or white page: not worth sending.</summary>
    private static bool Blank(Bitmap b)
    {
        int first = -1, varied = 0;
        for (var y = 4; y < b.Height; y += Math.Max(1, b.Height / 12))
            for (var x = 4; x < b.Width; x += Math.Max(1, b.Width / 12))
            {
                var p = b.GetPixel(x, y);
                var v = p.R + p.G + p.B;
                if (first < 0) first = v;
                else if (Math.Abs(v - first) > 24) varied++;
            }
        return varied == 0;
    }
}
