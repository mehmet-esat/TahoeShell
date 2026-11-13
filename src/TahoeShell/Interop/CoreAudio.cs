using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace TahoeShell.Interop;

// Core Audio ve belgelenmemiş IPolicyConfig. Kaynak üretilen COM ([GeneratedComInterface]) AOT uyumludur ve
// geri çağrı arayüzlerinin (ses / cihaz bildirimleri) yönetilen kodda uygulanmasına izin verir; CsWin32
// marshaling'siz yapıları buna izin vermiyor.

internal enum EDataFlow { Render = 0, Capture = 1, All = 2 }
internal enum ERole { Console = 0, Multimedia = 1, Communications = 2 }

[StructLayout(LayoutKind.Sequential)]
internal struct PropertyKey(Guid fmtid, uint pid)
{
    public Guid FmtId = fmtid;
    public uint Pid = pid;

    public static readonly PropertyKey FriendlyName = new(new("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);
    public static readonly PropertyKey DeviceDesc = new(new("a45c254e-df1c-4efd-8020-67d146a850e0"), 2);
    public static readonly PropertyKey FormFactor = new(new("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 0);
}

/// <summary>PROPVARIANT (24 bayt). Yalnızca VT_LPWSTR ve VT_UI4 okunur; kullanımdan sonra <see cref="CoreAudio.Clear"/>.</summary>
[StructLayout(LayoutKind.Explicit, Size = 24)]
internal struct PropVariant
{
    [FieldOffset(0)] public ushort Vt;
    [FieldOffset(8)] public nint Pointer;
    [FieldOffset(8)] public uint UInt;
}

[GeneratedComInterface, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
internal partial interface IMMDeviceEnumerator
{
    void EnumAudioEndpoints(EDataFlow dataFlow, uint stateMask, out IMMDeviceCollection devices);
    void GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice device);
    void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    void RegisterEndpointNotificationCallback(IMMNotificationClient client);
    void UnregisterEndpointNotificationCallback(IMMNotificationClient client);
}

[GeneratedComInterface, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
internal partial interface IMMDeviceCollection
{
    void GetCount(out uint count);
    void Item(uint index, out IMMDevice device);
}

[GeneratedComInterface, Guid("D666063F-1587-4E43-81F1-B948E807363F")]
internal partial interface IMMDevice
{
    void Activate(in Guid iid, uint clsCtx, nint activationParams, out nint ppv);
    void OpenPropertyStore(uint access, out IPropertyStore store);
    void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    void GetState(out uint state);
}

[GeneratedComInterface, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
internal partial interface IPropertyStore
{
    void GetCount(out uint count);
    void GetAt(uint index, out PropertyKey key);
    void GetValue(in PropertyKey key, out PropVariant value);
}

[GeneratedComInterface, Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
internal partial interface IAudioEndpointVolume
{
    void RegisterControlChangeNotify(IAudioEndpointVolumeCallback notify);
    void UnregisterControlChangeNotify(IAudioEndpointVolumeCallback notify);
    void GetChannelCount(out uint count);
    void SetMasterVolumeLevel(float levelDb, in Guid context);
    void SetMasterVolumeLevelScalar(float level, in Guid context);
    void GetMasterVolumeLevel(out float levelDb);
    void GetMasterVolumeLevelScalar(out float level);
    void SetChannelVolumeLevel(uint channel, float levelDb, in Guid context);
    void SetChannelVolumeLevelScalar(uint channel, float level, in Guid context);
    void GetChannelVolumeLevel(uint channel, out float levelDb);
    void GetChannelVolumeLevelScalar(uint channel, out float level);
    void SetMute(int mute, in Guid context);
    void GetMute(out int mute);
}

[GeneratedComInterface, Guid("657804FA-D6AD-4496-8A60-352752AF4F89")]
internal partial interface IAudioEndpointVolumeCallback
{
    void OnNotify(nint notifyData);
}

[GeneratedComInterface, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0")]
internal partial interface IMMNotificationClient
{
    void OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, uint newState);
    void OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);
    void OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);
    void OnDefaultDeviceChanged(EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] string? id);
    void OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, PropertyKey key);
}

/// <summary>Belgelenmemiş; varsayılan ses cihazını değiştirmenin yaygın yolu (Windows 7+).</summary>
[GeneratedComInterface, Guid("F8679F50-850A-41CF-9C72-430F290290C8")]
internal partial interface IPolicyConfig
{
    void GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string id, out nint format);
    void GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int isDefault, out nint format);
    void ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id);
    void SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, nint endpointFormat, nint mixFormat);
    void GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, int isDefault, nint defaultPeriod, nint minPeriod);
    void SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, nint period);
    void GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, nint mode);
    void SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, nint mode);
    void GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, in PropertyKey key, nint value);
    void SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, in PropertyKey key, nint value);
    void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, ERole role);
    void SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id, int visible);
}

internal static partial class CoreAudio
{
    public const uint DeviceStateActive = 1;
    private const uint ClsctxAll = 0x17;
    private static readonly Guid ClsidEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid ClsidPolicyConfig = new("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9");
    public static readonly Guid IidEndpointVolume = new("5CDF2C82-841E-4546-9722-0CF74078229A");

    public static readonly StrategyBasedComWrappers Wrappers = new();

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid clsid, nint outer, uint clsCtx, in Guid iid, out nint ppv);

    [LibraryImport("ole32.dll")]
    private static partial int PropVariantClear(ref PropVariant pv);

    public static T Create<T>(Guid clsid) where T : class
    {
        Guid iid = typeof(T).GUID;
        Marshal.ThrowExceptionForHR(CoCreateInstance(clsid, 0, ClsctxAll, iid, out nint ppv));
        return Wrap<T>(ppv);
    }

    /// <summary>Ham arayüz işaretçisini sarmalar ve işaretçinin kendi referansını bırakır.</summary>
    public static T Wrap<T>(nint ppv) where T : class
    {
        try { return (T)Wrappers.GetOrCreateObjectForComInstance(ppv, CreateObjectFlags.UniqueInstance); }
        finally { Marshal.Release(ppv); }
    }

    public static IMMDeviceEnumerator CreateEnumerator() => Create<IMMDeviceEnumerator>(ClsidEnumerator);
    public static IPolicyConfig CreatePolicyConfig() => Create<IPolicyConfig>(ClsidPolicyConfig);

    public static IAudioEndpointVolume ActivateVolume(IMMDevice device)
    {
        device.Activate(IidEndpointVolume, ClsctxAll, 0, out nint ppv);
        return Wrap<IAudioEndpointVolume>(ppv);
    }

    public static string? ReadString(IPropertyStore store, PropertyKey key)
    {
        store.GetValue(key, out var pv);
        try { return pv.Vt == 31 /* VT_LPWSTR */ ? Marshal.PtrToStringUni(pv.Pointer) : null; }
        finally { PropVariantClear(ref pv); }
    }

    public static uint? ReadUInt(IPropertyStore store, PropertyKey key)
    {
        store.GetValue(key, out var pv);
        try { return pv.Vt == 19 /* VT_UI4 */ ? pv.UInt : null; }
        finally { PropVariantClear(ref pv); }
    }

    public static void Clear(ref PropVariant pv) => PropVariantClear(ref pv);
}
