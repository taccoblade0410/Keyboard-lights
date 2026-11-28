using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace Ambient.Desktop;

internal sealed class RegionCapture : IColorCapture
{
    private readonly ScreenRegion region;
    private readonly Bitmap bitmap;
    private readonly Graphics graphics;
    private readonly int width;
    private readonly int height;

    public RegionCapture(ScreenRegion region)
    {
        var desktop = Forms.SystemInformation.VirtualScreen;
        if (!region.Valid || !desktop.Contains(new Rectangle(region.X, region.Y, region.Width, region.Height)))
            throw new ArgumentException("Select a region inside the current desktop.");
        this.region = region;
        double scale = Math.Max(region.Width, region.Height) / 100d;
        width = Math.Max(1, (int)Math.Round(region.Width / Math.Max(1, scale)));
        height = Math.Max(1, (int)Math.Round(region.Height / Math.Max(1, scale)));
        bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        graphics = Graphics.FromImage(bitmap);
    }

    public unsafe Lab? Sample()
    {
        nint source = GetDC(0);
        if (source == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not access the desktop capture surface.");
        try
        {
            nint target = graphics.GetHdc();
            try
            {
                SetStretchBltMode(target, 4);
                SetBrushOrgEx(target, 0, 0, 0);
                if (!StretchBlt(target, 0, 0, width, height, source,
                    region.X, region.Y, region.Width, region.Height, 0x40CC0020))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not capture the selected desktop region.");
            }
            finally { graphics.ReleaseHdc(target); }
        }
        finally { ReleaseDC(0, source); }

        var bounds = new Rectangle(0, 0, width, height);
        BitmapData data = bitmap.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try
        {
            return DominantColor.Extract(new ReadOnlySpan<byte>((void*)data.Scan0, data.Stride * height),
                width, height, data.Stride);
        }
        finally { bitmap.UnlockBits(data); }
    }

    public void Dispose()
    {
        graphics.Dispose();
        bitmap.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(nint dc, int mode);
    [DllImport("gdi32.dll")] private static extern bool SetBrushOrgEx(nint dc, int x, int y, nint unused);
    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool StretchBlt(nint target, int x, int y, int width, int height,
        nint source, int sx, int sy, int sw, int sh, uint rasterOperation);
}
