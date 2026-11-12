using System.Runtime.InteropServices;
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
    private const int DXGI_ERROR_DEVICE_REMOVED = unchecked((int)0x887A0005);
    private const int DXGI_ERROR_DEVICE_RESET = unchecked((int)0x887A0007);
    private const int D2DERR_RECREATE_TARGET = unchecked((int)0x8899000C);

    private readonly Compositor _compositor;
    private ID3D11Device* _d3d;
    private ID2D1Device* _d2d;
    private bool _recreating;

    public CompositionGraphicsDevice Graphics { get; }

    /// <summary>Paylaşılan IDWriteFactory (süreç boyunca yaşar).</summary>
    public IDWriteFactory* DWrite { get; }

    public DrawingDevice(Compositor compositor)
    {
        _compositor = compositor;
        CreateDevices(out _d3d, out _d2d);
        Graphics = ComInterop.CreateGraphicsDevice(compositor, (nint)_d2d);

        IDWriteFactory* dw;
        Guid iid = IDWriteFactory.IID_Guid;
        PInvoke.DWriteCreateFactory(DWRITE_FACTORY_TYPE.DWRITE_FACTORY_TYPE_SHARED, &iid, (void**)&dw).ThrowOnFailure();
        DWrite = dw;
    }

    public static bool IsDeviceLost(int hresult) =>
        hresult is DXGI_ERROR_DEVICE_REMOVED or DXGI_ERROR_DEVICE_RESET or D2DERR_RECREATE_TARGET;

    /// <summary>
    /// GPU cihazı kaybolduysa (TDR, sürücü güncellemesi, uykudan dönüş) yeni cihaz kurar.
    /// Ekran değişikliği ve uykudan dönüşte çağrılır; yüzeyler çizmeden kaybı fark eder.
    /// </summary>
    public void CheckDeviceLost()
    {
        try { _d3d->GetDeviceRemovedReason(); }
        catch (COMException) { HandleDeviceLost(); }
    }

    /// <summary>
    /// Yeni D3D/D2D cihazı kurar ve Composition'a verir; <see cref="CompositionGraphicsDevice.RenderingDeviceReplaced"/>
    /// tetiklenir ve metinler yeniden çizilir. Yeniden giriş korumalı: kurulum sırasında gelen
    /// ikinci kayıp bildirimi (aynı ya da başka metinden) yok sayılır.
    /// </summary>
    public void HandleDeviceLost()
    {
        if (_recreating) return;
        _recreating = true;
        try
        {
            CreateDevices(out var d3d, out var d2d);
            var oldD3d = _d3d;
            var oldD2d = _d2d;
            _d3d = d3d;
            _d2d = d2d;
            ComInterop.SetRenderingDevice(Graphics, (nint)d2d);
            oldD2d->Release();
            oldD3d->Release();
        }
        finally { _recreating = false; }
    }

    private static void CreateDevices(out ID3D11Device* d3dOut, out ID2D1Device* d2dOut)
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
                d3dOut = d3d;
                d2dOut = d2d;
            }
            finally { dxgi->Release(); }
        }
        catch
        {
            d3d->Release();
            throw;
        }
    }

    public void Dispose()
    {
        if (_d2d != null) { _d2d->Release(); _d2d = null; }
        if (_d3d != null) { _d3d->Release(); _d3d = null; }
        DWrite->Release();
    }
}
