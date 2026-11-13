using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace TahoeShell.Interop;

/// <summary>
/// Windows'un uçak modu (belgelenmemiş RadioManagementAPI; Windows'un kendi hızlı ayarı bunu kullanır).
/// <c>GetSystemRadioState</c>: enabled = 0 ise uçak modu açık. 1c spike'ta okuma bu bilgisayarda çalıştı.
/// </summary>
[GeneratedComInterface, Guid("DB3AFBFB-08E6-46C6-AA70-BF9A34C30AB7")]
internal partial interface IRadioManager
{
    [PreserveSig] int IsRMSupported(out uint state);
    [PreserveSig] int GetUIRadioInstances(out nint instances);
    [PreserveSig] int GetSystemRadioState(out int enabled, out int unknown, out int reason);
    [PreserveSig] int SetSystemRadioState(int enabled);
}

internal static class RadioManager
{
    private static readonly Guid Clsid = new("581333F6-28DB-41BE-BC7A-FF201F12F3F6");

    public static IRadioManager Create() => CoreAudio.Create<IRadioManager>(Clsid);
}
