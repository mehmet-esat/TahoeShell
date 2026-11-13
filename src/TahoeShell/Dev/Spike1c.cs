using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using TahoeShell.Interop;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Devices.WiFi;
using Windows.Media.Control;

namespace TahoeShell.Dev;

/// <summary>
/// 1c spike (atılabilir): riskli sistem API'lerinin bu bilgisayarda çalışıp çalışmadığını dener.
/// <c>TahoeShell.exe --spike1c &lt;kip&gt;</c>; sonuç %APPDATA%\TahoeShell\spike1c.txt dosyasına eklenir.
/// Kipler: winrt, audio, policyconfig, ddc, ddcset, focus.
/// </summary>
internal static partial class Spike1c
{
    public static int Run(string mode, string dataDir)
    {
        var sb = new StringBuilder();
        void W(string s) => sb.AppendLine(s);
        var t = new Thread(() =>
        {
            try { RunCore(mode, W).GetAwaiter().GetResult(); }
            catch (Exception e) { W("HATA: " + e); }
        });
        t.SetApartmentState(ApartmentState.MTA);
        t.Start();
        t.Join();
        Directory.CreateDirectory(dataDir);
        File.AppendAllText(Path.Combine(dataDir, "spike1c.txt"), $"=== {mode} {DateTime.Now:HH:mm:ss}\n{sb}\n");
        return 0;
    }

    private static async Task RunCore(string mode, Action<string> w)
    {
        switch (mode)
        {
            case "winrt": await WinRt(w); break;
            case "audio": Audio(w, switchDefault: false); break;
            case "policyconfig": Audio(w, switchDefault: true); break;
            case "ddc": Ddc(w, write: false); break;
            case "ddcset": Ddc(w, write: true); break;
            case "focus": await Focus(w); break;
            case "focusset": FocusSet(w); break;
            case "airplane": Airplane(w); break;
            case "airplaneset": AirplaneSet(w); break;
            default: w("bilinmeyen kip"); break;
        }
    }

    private static async Task WinRt(Action<string> w)
    {
        w($"Radio erişimi: {await Radio.RequestAccessAsync()}");
        foreach (var r in await Radio.GetRadiosAsync()) w($"  radyo: {r.Kind} '{r.Name}' {r.State}");

        w($"WiFi erişimi: {await WiFiAdapter.RequestAccessAsync()}");
        var adapters = await WiFiAdapter.FindAllAdaptersAsync();
        w($"WiFi bağdaştırıcı: {adapters.Count}");
        if (adapters.Count > 0)
        {
            var a = adapters[0];
            try
            {
                await a.ScanAsync();
                var nets = a.NetworkReport.AvailableNetworks;
                w($"  ağ sayısı: {nets.Count}");
                foreach (var n in nets.Take(10))
                    w($"   '{n.Ssid}' bars={n.SignalBars} auth={n.SecuritySettings.NetworkAuthenticationType}");
            }
            catch (Exception e) { w("  tarama hatası: " + e.Message); }
            try
            {
                var p = await a.NetworkAdapter.GetConnectedProfileAsync();
                w($"  bağlı profil: {p?.ProfileName ?? "(yok)"}");
            }
            catch (Exception e) { w("  profil hatası: " + e.Message); }
        }

        try
        {
            var mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var s = mgr.GetCurrentSession();
            w($"Medya oturumu: {s?.SourceAppUserModelId ?? "(yok)"}");
            if (s is not null)
            {
                var p = await s.TryGetMediaPropertiesAsync();
                w($"  '{p.Title}' / '{p.Artist}' kapak={(p.Thumbnail is not null)} durum={s.GetPlaybackInfo().PlaybackStatus}");
            }
        }
        catch (Exception e) { w("Medya hatası: " + e.Message); }

        foreach (var (label, selector) in new[]
        {
            ("klasik", BluetoothDevice.GetDeviceSelectorFromPairingState(true)),
            ("LE", BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)),
        })
        {
            var list = await DeviceInformation.FindAllAsync(selector);
            w($"Bluetooth {label} eşleşmiş: {list.Count}");
            foreach (var d in list)
            {
                object? c = null;
                string kind = "";
                try
                {
                    if (label == "klasik")
                    {
                        using var dev = await BluetoothDevice.FromIdAsync(d.Id);
                        kind = $"cod=0x{dev?.ClassOfDevice.RawValue:X6}"; c = dev?.ConnectionStatus;
                    }
                    else
                    {
                        using var dev = await BluetoothLEDevice.FromIdAsync(d.Id);
                        kind = $"app=0x{dev?.Appearance.RawValue:X4}"; c = dev?.ConnectionStatus;
                    }
                }
                catch (Exception e) { kind = "tür hatası " + e.Message; }
                w($"  '{d.Name}' bağlı={c} {kind}");
            }
        }
    }

    private static void Audio(Action<string> w, bool switchDefault)
    {
        var e = CoreAudio.CreateEnumerator();
        e.GetDefaultAudioEndpoint(EDataFlow.Render, ERole.Console, out var def);
        def.GetId(out string defId);
        e.EnumAudioEndpoints(EDataFlow.Render, CoreAudio.DeviceStateActive, out var col);
        col.GetCount(out uint n);
        var ids = new List<string>();
        for (uint i = 0; i < n; i++)
        {
            col.Item(i, out var d);
            d.GetId(out string id);
            d.OpenPropertyStore(0, out var store);
            ids.Add(id);
            w($"  {(id == defId ? "*" : " ")} '{CoreAudio.ReadString(store, PropertyKey.DeviceDesc)}' | '{CoreAudio.ReadString(store, PropertyKey.FriendlyName)}' ff={CoreAudio.ReadUInt(store, PropertyKey.FormFactor)}");
        }
        var vol = CoreAudio.ActivateVolume(def);
        vol.GetMasterVolumeLevelScalar(out float level);
        vol.GetMute(out int mute);
        w($"Ses: {level:0.00} sessiz={mute}");

        if (!switchDefault) return;
        string? other = ids.FirstOrDefault(i => i != defId);
        if (other is null) { w("ikinci cihaz yok"); return; }
        var pc = CoreAudio.CreatePolicyConfig();
        pc.SetDefaultEndpoint(other, ERole.Console);
        pc.SetDefaultEndpoint(other, ERole.Multimedia);
        e.GetDefaultAudioEndpoint(EDataFlow.Render, ERole.Console, out var now);
        now.GetId(out string nowId);
        w($"Değiştirildi: {(nowId == other ? "EVET" : "HAYIR")}");
        Thread.Sleep(3000);
        pc.SetDefaultEndpoint(defId, ERole.Console);
        pc.SetDefaultEndpoint(defId, ERole.Multimedia);
        e.GetDefaultAudioEndpoint(EDataFlow.Render, ERole.Console, out var back);
        back.GetId(out string backId);
        w($"Geri alındı: {(backId == defId ? "EVET" : "HAYIR")}");
    }

    // ---- DDC/CI ----
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private unsafe struct PhysicalMonitor
    {
        public nint Handle;
        public fixed char Description[128];
    }

    [LibraryImport("dxva2.dll")] private static partial int GetNumberOfPhysicalMonitorsFromHMONITOR(nint hmon, out uint count);
    [LibraryImport("dxva2.dll")] private static unsafe partial int GetPhysicalMonitorsFromHMONITOR(nint hmon, uint count, PhysicalMonitor* arr);
    [LibraryImport("dxva2.dll", SetLastError = true)] private static partial int GetMonitorBrightness(nint h, out uint min, out uint cur, out uint max);
    [LibraryImport("dxva2.dll")] private static partial int SetMonitorBrightness(nint h, uint value);
    [LibraryImport("dxva2.dll")] private static unsafe partial int DestroyPhysicalMonitors(uint count, PhysicalMonitor* arr);
    [LibraryImport("user32.dll")] private static unsafe partial int EnumDisplayMonitors(nint hdc, nint clip, delegate* unmanaged<nint, nint, nint, nint, int> proc, nint data);

    [ThreadStatic] private static List<nint>? _monitors;

    [UnmanagedCallersOnly]
    private static int OnMonitor(nint hmon, nint hdc, nint rect, nint data)
    {
        _monitors!.Add(hmon);
        return 1;
    }

    private static unsafe void Ddc(Action<string> w, bool write)
    {
        _monitors = [];
        var arr = stackalloc PhysicalMonitor[8];
        EnumDisplayMonitors(0, 0, &OnMonitor, 0);
        foreach (var hmon in _monitors)
        {
            GetNumberOfPhysicalMonitorsFromHMONITOR(hmon, out uint count);
            if (count == 0 || count > 8 || GetPhysicalMonitorsFromHMONITOR(hmon, count, arr) == 0)
            {
                w($"HMONITOR {hmon}: fiziksel monitör yok (hata {Marshal.GetLastWin32Error()})");
                continue;
            }
            for (int i = 0; i < count; i++)
            {
                string desc = new string(arr[i].Description);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                bool ok = false; uint min = 0, cur = 0, max = 0; int tries = 0;
                while (!ok && tries++ < 3)
                {
                    ok = GetMonitorBrightness(arr[i].Handle, out min, out cur, out max) != 0;
                    if (!ok) { w($"  deneme {tries}: hata {Marshal.GetLastWin32Error()}"); Thread.Sleep(200); }
                }
                w($"'{desc.TrimEnd('\0')}': okuma={ok} min={min} şimdi={cur} max={max} ({sw.ElapsedMilliseconds} ms)");
                if (ok && write)
                {
                    uint target = cur >= min + 10 ? cur - 10 : cur + 10;
                    sw.Restart();
                    bool set = SetMonitorBrightness(arr[i].Handle, target) != 0;
                    w($"  yazma {target}: {set} ({sw.ElapsedMilliseconds} ms)");
                    Thread.Sleep(2000);
                    SetMonitorBrightness(arr[i].Handle, cur);
                    w("  geri alındı");
                }
            }
            DestroyPhysicalMonitors(count, arr);
        }
    }

    // ---- Odak ----
    [LibraryImport("ntdll.dll")]
    private static unsafe partial int NtQueryWnfStateData(in ulong stateName, nint typeId, nint explicitScope, out uint changeStamp, byte* buffer, ref uint size);

    private static unsafe void ReadWnf(Action<string> w)
    {
        // Rahatsız Etme / sessiz saat profili (Windows 10/11): 0 = kapalı, 1 = yalnızca öncelikli, 2 = yalnızca alarmlar.
        byte* buf = stackalloc byte[64];
        foreach (var (name, id) in new[] { ("QUIETHOURS_ACTIVE_PROFILE_CHANGED", 0x0D83063EA3BF5075UL) })
        {
            uint size = 64;
            int st = NtQueryWnfStateData(id, 0, 0, out uint stamp, buf, ref size);
            w($"WNF {name}: durum=0x{st:X8} boyut={size} değer={(size >= 4 ? *(int*)buf : -1)} damga={stamp}");
        }
    }

    private static void FocusSet(Action<string> w)
    {
        var m = Windows.UI.Shell.FocusSessionManager.GetDefault();
        w($"önce: {m.IsFocusActive}");
        m.TryStartFocusSession();
        Thread.Sleep(1500);
        w($"başlatınca: {m.IsFocusActive} bildirim={Toasts()}");
        Thread.Sleep(3000);
        m.DeactivateFocus();
        Thread.Sleep(1000);
        w($"bitirince: {m.IsFocusActive} bildirim={Toasts()}");
    }

    private static string Toasts() =>
        Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Notifications\Settings", "NOC_GLOBAL_SETTING_TOASTS_ENABLED", "yok")?.ToString() ?? "null";

    private static async Task Focus(Action<string> w)
    {
        ReadWnf(w);
        try
        {
            bool supported = Windows.UI.Shell.FocusSessionManager.IsSupported;
            w($"FocusSessionManager.IsSupported: {supported}");
            if (supported)
            {
                var m = Windows.UI.Shell.FocusSessionManager.GetDefault();
                w($"  IsFocusActive: {m.IsFocusActive}");
            }
        }
        catch (Exception e) { w("FocusSessionManager hatası: " + e.Message); }
        await Task.CompletedTask;
    }

    private static void Airplane(Action<string> w)
    {
        var rm = RadioManager.Create();
        int hr = rm.GetSystemRadioState(out int enabled, out int u, out int reason);
        w($"GetSystemRadioState hr=0x{hr:X8} enabled={enabled} ({(enabled == 0 ? "uçak modu AÇIK" : "uçak modu KAPALI")}) u={u} reason={reason}");
        w("kayıt SystemRadioState=" + Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\RadioManagement\SystemRadioState", "", "yok"));
    }

    private static void AirplaneSet(Action<string> w)
    {
        var rm = RadioManager.Create();
        int hr = rm.SetSystemRadioState(0);
        Thread.Sleep(1500);
        rm.GetSystemRadioState(out int enabled, out _, out _);
        w($"SetSystemRadioState(0) hr=0x{hr:X8} → enabled={enabled}");
        hr = rm.SetSystemRadioState(1);
        Thread.Sleep(1500);
        rm.GetSystemRadioState(out enabled, out _, out _);
        w($"SetSystemRadioState(1) hr=0x{hr:X8} → enabled={enabled}");
    }
}
