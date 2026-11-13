using System.Runtime.InteropServices;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;

namespace TahoeShell.Interop;

/// <summary>
/// Composition'ın klasik COM birlikte çalışma arayüzleri. AOT uyumlu olsun diye
/// ham vtable işlev işaretçileriyle çağrılır (ComWrappers/yansıma yok).
/// </summary>
internal static unsafe class ComInterop
{
    private static readonly Guid IID_ICompositorDesktopInterop = new("29E691FA-4567-4DCA-B319-D0F207EB6807");
    private static readonly Guid IID_ICompositorInterop = new("25297D5C-3AD4-4C9C-B5CF-E36A38512330");
    private static readonly Guid IID_ICompositionDrawingSurfaceInterop = new("FD04E6E3-FE0C-4C3C-AB19-A07601A576EE");

    /// <summary>WinRT nesnesinin ham işaretçisinden istenen COM arayüzünü alır (AddRef'li; çağıran Release eder).</summary>
    public static nint QueryInterface(object winrtObject, in Guid iid)
    {
        nint unk = ((IWinRTObject)winrtObject).NativeObject.ThisPtr;
        int hr = Marshal.QueryInterface(unk, in iid, out nint result);
        GC.KeepAlive(winrtObject); // ham işaretçi kullanılırken sarmalayıcı sonlandırılmasın
        Marshal.ThrowExceptionForHR(hr);
        return result;
    }

    private static void** VTable(nint p) => *(void***)p;

    // ---- DispatcherQueue ----

    [StructLayout(LayoutKind.Sequential)]
    private struct DispatcherQueueOptions
    {
        public int dwSize;
        public int threadType;    // DQTYPE_THREAD_CURRENT = 2
        public int apartmentType; // DQTAT_COM_STA = 2
    }

    [DllImport("CoreMessaging.dll")]
    private static extern int CreateDispatcherQueueController(DispatcherQueueOptions options, out nint controller);

    /// <summary>Geçerli iş parçacığında DispatcherQueue oluşturur. Dönen işaretçi süreç boyunca tutulur.</summary>
    public static nint CreateDispatcherQueueForCurrentThread()
    {
        var opts = new DispatcherQueueOptions { dwSize = sizeof(DispatcherQueueOptions), threadType = 2, apartmentType = 2 };
        Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(opts, out nint controller));
        return controller;
    }

    // ---- ICompositorDesktopInterop ----

    public static DesktopWindowTarget CreateDesktopWindowTarget(Compositor compositor, nint hwnd, bool isTopmost)
    {
        nint interop = QueryInterface(compositor, IID_ICompositorDesktopInterop);
        try
        {
            var fn = (delegate* unmanaged[Stdcall]<nint, nint, int, nint*, int>)VTable(interop)[3];
            nint target;
            Marshal.ThrowExceptionForHR(fn(interop, hwnd, isTopmost ? 1 : 0, &target));
            try { return DesktopWindowTarget.FromAbi(target); }
            finally { Marshal.Release(target); }
        }
        finally { Marshal.Release(interop); }
    }

    // ---- ICompositorInterop ----

    public static CompositionGraphicsDevice CreateGraphicsDevice(Compositor compositor, nint renderingDevice)
    {
        nint interop = QueryInterface(compositor, IID_ICompositorInterop);
        try
        {
            var fn = (delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)VTable(interop)[5];
            nint device;
            Marshal.ThrowExceptionForHR(fn(interop, renderingDevice, &device));
            try { return CompositionGraphicsDevice.FromAbi(device); }
            finally { Marshal.Release(device); }
        }
        finally { Marshal.Release(interop); }
    }

    // ---- ICompositionGraphicsDeviceInterop ----

    private static readonly Guid IID_ICompositionGraphicsDeviceInterop = new("A116FF71-F8BF-4C8A-9C98-70779A32A9C8");

    public static void SetRenderingDevice(CompositionGraphicsDevice device, nint renderingDevice)
    {
        nint interop = QueryInterface(device, IID_ICompositionGraphicsDeviceInterop);
        try
        {
            var fn = (delegate* unmanaged[Stdcall]<nint, nint, int>)VTable(interop)[4];
            Marshal.ThrowExceptionForHR(fn(interop, renderingDevice));
        }
        finally { Marshal.Release(interop); }
    }

    // ---- ICompositionDrawingSurfaceInterop ----

    /// <summary>
    /// Yüzeye çizim başlatır; <paramref name="iid"/> arayüzünde (ör. ID2D1DeviceContext) bir işaretçi
    /// ve piksel cinsinden ofset döner. Mutlaka <see cref="EndDraw"/> ile kapatılmalı.
    /// </summary>
    public static nint BeginDraw(CompositionDrawingSurface surface, in Guid iid, out int offsetX, out int offsetY)
    {
        nint interop = QueryInterface(surface, IID_ICompositionDrawingSurfaceInterop);
        try
        {
            var fn = (delegate* unmanaged[Stdcall]<nint, void*, Guid*, nint*, System.Drawing.Point*, int>)VTable(interop)[3];
            nint obj;
            System.Drawing.Point offset;
            Guid g = iid;
            Marshal.ThrowExceptionForHR(fn(interop, null, &g, &obj, &offset));
            offsetX = offset.X;
            offsetY = offset.Y;
            return obj;
        }
        finally { Marshal.Release(interop); }
    }

    public static void EndDraw(CompositionDrawingSurface surface)
    {
        nint interop = QueryInterface(surface, IID_ICompositionDrawingSurfaceInterop);
        try
        {
            var fn = (delegate* unmanaged[Stdcall]<nint, int>)VTable(interop)[4];
            Marshal.ThrowExceptionForHR(fn(interop));
        }
        finally { Marshal.Release(interop); }
    }
}
