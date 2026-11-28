using System.Runtime.InteropServices;
using System.Text;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace Ambient.Desktop;

internal interface IColorCapture : IDisposable
{
    Lab? Sample();
}

internal sealed record CaptureWindow(nint Handle, string Title)
{
    public override string ToString() => Title;

    public static IReadOnlyList<CaptureWindow> List()
    {
        var windows = new List<CaptureWindow>();
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window) || IsIconic(window))
                return true;
            GetWindowThreadProcessId(window, out uint process);
            if (process == Environment.ProcessId)
                return true;
            DwmGetWindowAttribute(window, 14, out int cloaked, sizeof(int));
            if (cloaked != 0)
                return true;
            var title = new StringBuilder(512);
            if (GetWindowText(window, title, title.Capacity) > 0)
                windows.Add(new CaptureWindow(window, title.ToString()));
            return true;
        }, 0);
        return windows.OrderBy(window => window.Title, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    private delegate bool EnumCallback(nint handle, nint state);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumCallback callback, nint state);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int maximum);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
}

internal sealed class WindowCapture : IColorCapture
{
    private static readonly Guid FactoryId = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
    private static readonly Guid CaptureItemId = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    private static readonly Guid SurfaceAccessId = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");
    private static readonly Guid TextureId = new("6F15AAF2-D208-4E89-9AB4-489535D34F9C");
    private readonly GraphicsCaptureItem item;
    private ID3D11Device? device;
    private ID3D11DeviceContext? context;
    private IDirect3DDevice? graphicsDevice;
    private Direct3D11CaptureFramePool? pool;
    private GraphicsCaptureSession? session;
    private ID3D11Texture2D? mipTexture;
    private ID3D11ShaderResourceView? mipView;
    private ID3D11Texture2D? readback;
    private SizeInt32 sourceSize;
    private int mip;
    private int width;
    private int height;
    private volatile bool closed;

    public WindowCapture(CaptureWindow target)
    {
        if (!GraphicsCaptureSession.IsSupported())
            throw new InvalidOperationException("Windows Graphics Capture is unavailable on this system.");

        item = CreateItem(target.Handle);
        try
        {
            D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport,
                null!, out device, out _, out context).CheckError();
            using IDXGIDevice dxgi = device!.QueryInterface<IDXGIDevice>();
            Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer, out nint pointer));
            try { graphicsDevice = MarshalInterface<IDirect3DDevice>.FromAbi(pointer); }
            finally { Marshal.Release(pointer); }

            sourceSize = item.Size;
            pool = Direct3D11CaptureFramePool.CreateFreeThreaded(graphicsDevice,
                DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, sourceSize);
            session = pool.CreateCaptureSession(item);
            session.IsCursorCaptureEnabled = false;
            item.Closed += ItemClosed;
            session.StartCapture();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void ItemClosed(GraphicsCaptureItem sender, object args) => closed = true;

    public unsafe Lab? Sample()
    {
        if (closed)
            throw new InvalidOperationException("The captured application window closed.");

        Direct3D11CaptureFrame? frame = pool!.TryGetNextFrame();
        if (frame is null)
            return null;

        Direct3D11CaptureFrame? newer = pool.TryGetNextFrame();
        if (newer != null)
        {
            frame.Dispose();
            frame = newer;
        }

        SizeInt32 size = frame.ContentSize;
        if (size.Width <= 0 || size.Height <= 0)
        {
            frame.Dispose();
            return null;
        }
        if (size.Width != sourceSize.Width || size.Height != sourceSize.Height)
        {
            frame.Dispose();
            pool.Recreate(graphicsDevice, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, size);
            sourceSize = size;
            DisposeTextures();
            return null;
        }

        using (frame)
        {
            if (readback is null)
                CreateTextures();
            using ID3D11Texture2D texture = GetTexture(frame.Surface);
            var bounds = new Box(0, 0, 0, sourceSize.Width, sourceSize.Height, 1);
            if (mip == 0)
                context!.CopySubresourceRegion(readback!, 0, 0, 0, 0, texture, 0, bounds);
            else
            {
                context!.CopySubresourceRegion(mipTexture!, 0, 0, 0, 0, texture, 0, bounds);
                context.GenerateMips(mipView!);
                context.CopySubresourceRegion(readback!, 0, 0, 0, 0, mipTexture!, (uint)mip);
            }
        }

        context!.Map(readback!, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None, out MappedSubresource mapped).CheckError();
        try
        {
            int stride = (int)mapped.RowPitch;
            return DominantColor.Extract(new ReadOnlySpan<byte>((void*)mapped.DataPointer, stride * height),
                width, height, stride);
        }
        finally { context.Unmap(readback!, 0); }
    }

    private void CreateTextures()
    {
        mip = 0;
        width = sourceSize.Width;
        height = sourceSize.Height;
        while (Math.Max(width, height) > 112)
        {
            width = Math.Max(1, width / 2);
            height = Math.Max(1, height / 2);
            mip++;
        }

        const Format format = Format.B8G8R8A8_UNorm;
        if (mip > 0)
        {
            mipTexture = device!.CreateTexture2D(new Texture2DDescription(format,
                (uint)sourceSize.Width, (uint)sourceSize.Height, 1, (uint)(mip + 1),
                BindFlags.ShaderResource | BindFlags.RenderTarget, miscFlags: ResourceOptionFlags.GenerateMips));
            mipView = device.CreateShaderResourceView(mipTexture);
        }
        readback = device!.CreateTexture2D(new Texture2DDescription(format, (uint)width, (uint)height, 1, 1,
            BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
    }

    private void DisposeTextures()
    {
        readback?.Dispose();
        mipView?.Dispose();
        mipTexture?.Dispose();
        readback = null;
        mipView = null;
        mipTexture = null;
    }

    public void Dispose()
    {
        item.Closed -= ItemClosed;
        session?.Dispose();
        pool?.Dispose();
        DisposeTextures();
        (graphicsDevice as IDisposable)?.Dispose();
        context?.Dispose();
        device?.Dispose();
    }

    private static unsafe GraphicsCaptureItem CreateItem(nint hwnd)
    {
        const string name = "Windows.Graphics.Capture.GraphicsCaptureItem";
        Marshal.ThrowExceptionForHR(WindowsCreateString(name, name.Length, out nint hstring));
        try
        {
            Guid factoryId = FactoryId;
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(hstring, ref factoryId, out nint factory));
            try
            {
                var createForWindow = (delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)(*(nint**)factory)[3];
                Guid itemId = CaptureItemId;
                nint pointer;
                Marshal.ThrowExceptionForHR(createForWindow(factory, hwnd, &itemId, &pointer));
                try { return GraphicsCaptureItem.FromAbi(pointer); }
                finally { Marshal.Release(pointer); }
            }
            finally { Marshal.Release(factory); }
        }
        finally { WindowsDeleteString(hstring); }
    }

    private static unsafe ID3D11Texture2D GetTexture(IDirect3DSurface surface)
    {
        using var reference = MarshalInterface<IDirect3DSurface>.CreateMarshaler(surface);
        Guid accessId = SurfaceAccessId;
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(reference.ThisPtr, in accessId, out nint access));
        try
        {
            var getInterface = (delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)(*(nint**)access)[3];
            Guid textureId = TextureId;
            nint pointer;
            Marshal.ThrowExceptionForHR(getInterface(access, &textureId, &pointer));
            return new ID3D11Texture2D(pointer);
        }
        finally { Marshal.Release(access); }
    }

    [DllImport("combase.dll", CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string source, int length, out nint value);
    [DllImport("combase.dll")] private static extern int WindowsDeleteString(nint value);
    [DllImport("combase.dll")] private static extern int RoGetActivationFactory(nint name, ref Guid iid, out nint factory);
    [DllImport("d3d11.dll")] private static extern int CreateDirect3D11DeviceFromDXGIDevice(nint device, out nint result);
}
