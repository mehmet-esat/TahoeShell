using TahoeShell.Interop;
using Windows.UI.Composition;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.DirectWrite;
using Windows.Win32.Graphics.Dxgi;

namespace TahoeShell.Hosting;

/// <summary>
/// Metin çizimi için D3D11 → D2D cihazı, Composition grafik cihazı ve paylaşılan DirectWrite fabrikası.
/// </summary>
internal sealed unsafe class DrawingDevice : IDisposable
{
    private readonly Compositor _compositor;
    private ID2D1Device* _d2d;

    public CompositionGraphicsDevice Graphics { get; }

    /// <summary>Paylaşılan IDWriteFactory (süreç boyunca yaşar).</summary>
    public IDWriteFactory* DWrite { get; }

    public DrawingDevice(Compositor compositor)
    {
        _compositor = compositor;
        _d2d = CreateD2DDevice();
        Graphics = ComInterop.CreateGraphicsDevice(compositor, (nint)_d2d);

        IDWriteFactory* dw;
        Guid iid = IDWriteFactory.IID_Guid;
        PInvoke.DWriteCreateFactory(DWRITE_FACTORY_TYPE.DWRITE_FACTORY_TYPE_SHARED, &iid, (void**)&dw).ThrowOnFailure();
        DWrite = dw;
    }

    /// <summary>
    /// GPU cihazı kaybolunca (sürücü güncellemesi vb.) yeni D2D cihazı kurar; Composition
    /// <see cref="CompositionGraphicsDevice.RenderingDeviceReplaced"/> olayını tetikler.
    /// </summary>
    public void RecreateRenderingDevice()
    {
        var fresh = CreateD2DDevice();
        ComInterop.SetRenderingDevice(Graphics, (nint)fresh);
        _d2d->Release();
        _d2d = fresh;
    }

    private static ID2D1Device* CreateD2DDevice()
    {
        ID3D11Device* d3d;
        HRESULT hr = PInvoke.D3D11CreateDevice(null, D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_HARDWARE, HMODULE.Null,
            D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT, null, 0, PInvoke.D3D11_SDK_VERSION, &d3d, null, null);
        if (hr.Failed) // GPU yoksa/uzak masaüstü: yazılım rasterleştirici
            PInvoke.D3D11CreateDevice(null, D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_WARP, HMODULE.Null,
                D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT, null, 0, PInvoke.D3D11_SDK_VERSION, &d3d, null, null).ThrowOnFailure();
        try
        {
            IDXGIDevice* dxgi;
            Guid iid = IDXGIDevice.IID_Guid;
            d3d->QueryInterface(&iid, (void**)&dxgi).ThrowOnFailure();
            try
            {
                ID2D1Device* d2d;
                PInvoke.D2D1CreateDevice(dxgi, (D2D1_CREATION_PROPERTIES*)null, &d2d).ThrowOnFailure();
                return d2d;
            }
            finally { dxgi->Release(); }
        }
        finally { d3d->Release(); }
    }

    public void Dispose()
    {
        if (_d2d != null) { _d2d->Release(); _d2d = null; }
        DWrite->Release();
    }
}
