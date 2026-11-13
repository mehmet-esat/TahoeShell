using System.Runtime.InteropServices;
using Windows.UI.Composition;
using WinRT;

namespace TahoeShell.Glass;

/// <summary>
/// Win2D olmadan Composition efekt grafiği: D2D ColorMatrix efekti, kaynağı tek bir
/// <see cref="CompositionEffectSourceParameter"/>. IGraphicsEffect, IGraphicsEffectSource ve
/// IGraphicsEffectD2D1Interop elle yazılmış COM vtable'larıyla sunulur (AOT uyumlu, yansıma yok).
/// Taslaktaki <c>saturate(190%) brightness(1.08)</c> için kullanılır.
/// </summary>
internal static unsafe class ColorMatrixEffect
{
    private static readonly Guid CLSID_D2D1ColorMatrix = new("921F03D6-641C-47DF-852D-B4BB6153AE11");
    private static readonly Guid IID_IUnknown = new("00000000-0000-0000-C000-000000000046");
    private static readonly Guid IID_IInspectable = new("AF86E2E0-B12D-4C6A-9C5A-D7AA65101E90");
    private static readonly Guid IID_IGraphicsEffect = new("CB51C0CE-8FE6-4636-B202-861FAA07D8F3");
    private static readonly Guid IID_IGraphicsEffectSource = new("2D8F9DDC-4339-4EB9-9216-F9DEB75658A2");
    private static readonly Guid IID_IGraphicsEffectD2D1Interop = new("2FC57384-A068-44D7-A331-30982FCF7177");
    private static readonly Guid IID_IPropertyValue = new("4BD682DD-7554-40E9-9A9B-82654EDE7E62");

    private const int S_OK = 0, E_NOINTERFACE = unchecked((int)0x80004002), E_INVALIDARG = unchecked((int)0x80070057);

    [StructLayout(LayoutKind.Sequential)]
    private struct Obj
    {
        public void** VtblEffect;   // ofset 0
        public void** VtblSource;   // ofset 8
        public void** VtblInterop;  // ofset 16
        public int Ref;
        public nint Source;         // IGraphicsEffectSource (kaynak parametresi)
        public nint Prop0, Prop1, Prop2; // IPropertyValue: matris, alfa modu, kırpma
    }

    private static void** _vEffect, _vSource, _vInterop;

    /// <summary>Doygunluk ve parlaklığı birleştiren 5×4 matris (CSS filtre katsayıları).</summary>
    public static float[] SaturationBrightness(float saturation, float brightness)
    {
        float s = saturation, lr = 0.2126f, lg = 0.7152f, lb = 0.0722f;
        // D2D satır vektörü × matris: M[giriş, çıkış]
        float[,] m =
        {
            { lr + (1 - lr) * s, lr - lr * s,       lr - lr * s,       0 },
            { lg - lg * s,       lg + (1 - lg) * s, lg - lg * s,       0 },
            { lb - lb * s,       lb - lb * s,       lb + (1 - lb) * s, 0 },
            { 0, 0, 0, 1 },
            { 0, 0, 0, 0 },
        };
        var r = new float[20];
        for (int i = 0; i < 5; i++)
            for (int j = 0; j < 4; j++)
                r[i * 4 + j] = j < 3 ? m[i, j] * brightness : m[i, j];
        return r;
    }

    /// <summary>
    /// Efekt fabrikası oluşturur. Fırça üzerinde <paramref name="sourceName"/> parametresine
    /// kaynak (ör. host backdrop) <c>SetSourceParameter</c> ile verilir.
    /// </summary>
    public static CompositionEffectFactory CreateFactory(Compositor compositor, string sourceName, float[] matrix5x4)
    {
        EnsureVtables();
        var param = new CompositionEffectSourceParameter(sourceName);

        var o = (Obj*)NativeMemory.AllocZeroed((nuint)sizeof(Obj));
        o->VtblEffect = _vEffect;
        o->VtblSource = _vSource;
        o->VtblInterop = _vInterop;
        o->Ref = 1;
        o->Source = QueryNative(param, IID_IGraphicsEffectSource);
        o->Prop0 = BoxProperty(matrix5x4);
        o->Prop1 = BoxProperty(1u);    // D2D1_COLORMATRIX_ALPHA_MODE_PREMULTIPLIED
        o->Prop2 = BoxProperty(false); // ClampOutput

        try
        {
            var effect = MarshalInterface<Windows.Graphics.Effects.IGraphicsEffect>.FromAbi((nint)(&o->VtblEffect));
            return compositor.CreateEffectFactory(effect);
        }
        finally
        {
            Release((void*)&o->VtblEffect);
        }
    }

    private static nint QueryNative(object winrt, in Guid iid)
    {
        nint unk = ((IWinRTObject)winrt).NativeObject.ThisPtr;
        int hr = Marshal.QueryInterface(unk, in iid, out nint p);
        GC.KeepAlive(winrt); // ham işaretçi kullanılırken sarmalayıcı sonlandırılmasın
        Marshal.ThrowExceptionForHR(hr);
        return p;
    }

    private static nint BoxProperty(object value)
    {
        nint insp = MarshalInspectable<object>.FromManaged(value);
        try
        {
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(insp, in IID_IPropertyValue, out nint pv));
            return pv;
        }
        finally { Marshal.Release(insp); }
    }

    // ---- vtable kurulumu ----

    private static void EnsureVtables()
    {
        if (_vEffect != null) return;

        _vEffect = (void**)NativeMemory.Alloc(8, (nuint)sizeof(void*));
        _vEffect[0] = (delegate* unmanaged<void*, Guid*, void**, int>)&QI_Effect;
        _vEffect[1] = (delegate* unmanaged<void*, uint>)&AddRef_Effect;
        _vEffect[2] = (delegate* unmanaged<void*, uint>)&Release_Effect;
        _vEffect[3] = (delegate* unmanaged<void*, uint*, Guid**, int>)&GetIids;
        _vEffect[4] = (delegate* unmanaged<void*, nint*, int>)&GetRuntimeClassName;
        _vEffect[5] = (delegate* unmanaged<void*, int*, int>)&GetTrustLevel;
        _vEffect[6] = (delegate* unmanaged<void*, nint*, int>)&GetName;
        _vEffect[7] = (delegate* unmanaged<void*, nint, int>)&PutName;

        _vSource = (void**)NativeMemory.Alloc(6, (nuint)sizeof(void*));
        _vSource[0] = (delegate* unmanaged<void*, Guid*, void**, int>)&QI_Source;
        _vSource[1] = (delegate* unmanaged<void*, uint>)&AddRef_Source;
        _vSource[2] = (delegate* unmanaged<void*, uint>)&Release_Source;
        _vSource[3] = (delegate* unmanaged<void*, uint*, Guid**, int>)&GetIids;
        _vSource[4] = (delegate* unmanaged<void*, nint*, int>)&GetRuntimeClassName;
        _vSource[5] = (delegate* unmanaged<void*, int*, int>)&GetTrustLevel;

        _vInterop = (void**)NativeMemory.Alloc(9, (nuint)sizeof(void*));
        _vInterop[0] = (delegate* unmanaged<void*, Guid*, void**, int>)&QI_Interop;
        _vInterop[1] = (delegate* unmanaged<void*, uint>)&AddRef_Interop;
        _vInterop[2] = (delegate* unmanaged<void*, uint>)&Release_Interop;
        _vInterop[3] = (delegate* unmanaged<void*, Guid*, int>)&GetEffectId;
        _vInterop[4] = (delegate* unmanaged<void*, char*, uint*, int*, int>)&GetNamedPropertyMapping;
        _vInterop[5] = (delegate* unmanaged<void*, uint*, int>)&GetPropertyCount;
        _vInterop[6] = (delegate* unmanaged<void*, uint, nint*, int>)&GetProperty;
        _vInterop[7] = (delegate* unmanaged<void*, uint, nint*, int>)&GetSource;
        _vInterop[8] = (delegate* unmanaged<void*, uint*, int>)&GetSourceCount;
    }

    private static Obj* Base(void* p, int slot) => (Obj*)((byte*)p - slot * sizeof(void*));

    private static int QueryCore(Obj* o, Guid* riid, void** ppv)
    {
        Guid g = *riid;
        void* r = null;
        if (g == IID_IUnknown || g == IID_IInspectable || g == IID_IGraphicsEffect) r = &o->VtblEffect;
        else if (g == IID_IGraphicsEffectSource) r = &o->VtblSource;
        else if (g == IID_IGraphicsEffectD2D1Interop) r = &o->VtblInterop;
        if (r == null) { *ppv = null; return E_NOINTERFACE; }
        Interlocked.Increment(ref o->Ref);
        *ppv = r;
        return S_OK;
    }

    private static uint ReleaseCore(Obj* o)
    {
        int n = Interlocked.Decrement(ref o->Ref);
        if (n == 0)
        {
            Marshal.Release(o->Source);
            Marshal.Release(o->Prop0);
            Marshal.Release(o->Prop1);
            Marshal.Release(o->Prop2);
            NativeMemory.Free(o);
        }
        return (uint)n;
    }

    private static void Release(void* p) => ReleaseCore(Base(p, 0));

    [UnmanagedCallersOnly] private static int QI_Effect(void* p, Guid* r, void** v) => QueryCore(Base(p, 0), r, v);
    [UnmanagedCallersOnly] private static int QI_Source(void* p, Guid* r, void** v) => QueryCore(Base(p, 1), r, v);
    [UnmanagedCallersOnly] private static int QI_Interop(void* p, Guid* r, void** v) => QueryCore(Base(p, 2), r, v);
    [UnmanagedCallersOnly] private static uint AddRef_Effect(void* p) => (uint)Interlocked.Increment(ref Base(p, 0)->Ref);
    [UnmanagedCallersOnly] private static uint AddRef_Source(void* p) => (uint)Interlocked.Increment(ref Base(p, 1)->Ref);
    [UnmanagedCallersOnly] private static uint AddRef_Interop(void* p) => (uint)Interlocked.Increment(ref Base(p, 2)->Ref);
    [UnmanagedCallersOnly] private static uint Release_Effect(void* p) => ReleaseCore(Base(p, 0));
    [UnmanagedCallersOnly] private static uint Release_Source(void* p) => ReleaseCore(Base(p, 1));
    [UnmanagedCallersOnly] private static uint Release_Interop(void* p) => ReleaseCore(Base(p, 2));

    [UnmanagedCallersOnly] private static int GetIids(void* p, uint* count, Guid** iids) { *count = 0; *iids = null; return S_OK; }
    [UnmanagedCallersOnly] private static int GetRuntimeClassName(void* p, nint* name) { *name = 0; return S_OK; }
    [UnmanagedCallersOnly] private static int GetTrustLevel(void* p, int* level) { *level = 0; return S_OK; }

    [DllImport("combase.dll")]
    private static extern int WindowsCreateString(char* src, uint length, nint* hstring);

    [UnmanagedCallersOnly]
    private static int GetName(void* p, nint* name)
    {
        fixed (char* s = "ColorMatrix") return WindowsCreateString(s, 11, name);
    }

    [UnmanagedCallersOnly] private static int PutName(void* p, nint name) => S_OK;

    [UnmanagedCallersOnly] private static int GetEffectId(void* p, Guid* id) { *id = CLSID_D2D1ColorMatrix; return S_OK; }
    [UnmanagedCallersOnly] private static int GetNamedPropertyMapping(void* p, char* name, uint* index, int* mapping) => E_INVALIDARG;
    [UnmanagedCallersOnly] private static int GetPropertyCount(void* p, uint* count) { *count = 3; return S_OK; }

    [UnmanagedCallersOnly]
    private static int GetProperty(void* p, uint index, nint* value)
    {
        Obj* o = Base(p, 2);
        nint v = index switch { 0 => o->Prop0, 1 => o->Prop1, 2 => o->Prop2, _ => 0 };
        if (v == 0) { *value = 0; return E_INVALIDARG; }
        Marshal.AddRef(v);
        *value = v;
        return S_OK;
    }

    [UnmanagedCallersOnly]
    private static int GetSource(void* p, uint index, nint* source)
    {
        Obj* o = Base(p, 2);
        if (index != 0) { *source = 0; return E_INVALIDARG; }
        Marshal.AddRef(o->Source);
        *source = o->Source;
        return S_OK;
    }

    [UnmanagedCallersOnly] private static int GetSourceCount(void* p, uint* count) { *count = 1; return S_OK; }
}
