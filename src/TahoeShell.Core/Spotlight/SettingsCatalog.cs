namespace TahoeShell.Core.Spotlight;

/// <summary>Spotlight'ta aranabilen Windows ayar sayfaları (Türkçe ad, anahtar sözcükler, ms-settings adresi).</summary>
public sealed record SettingPage(string Title, string Uri, IReadOnlyList<string> Keywords);

public static class SettingsCatalog
{
    public static IReadOnlyList<SettingPage> All { get; } =
    [
        new("Wi‑Fi", "ms-settings:network-wifi", ["kablosuz", "internet", "ağ", "wifi"]),
        new("Ağ ve İnternet", "ms-settings:network", ["ethernet", "internet", "ağ"]),
        new("Bluetooth ve cihazlar", "ms-settings:bluetooth", ["kulaklık", "fare", "klavye", "eşleştir"]),
        new("Ses", "ms-settings:sound", ["hoparlör", "mikrofon", "çıkış", "giriş"]),
        new("Ekran", "ms-settings:display", ["çözünürlük", "parlaklık", "ölçek", "monitör", "hdr"]),
        new("Gece ışığı", "ms-settings:nightlight", ["mavi ışık", "göz"]),
        new("Kişiselleştirme", "ms-settings:personalization", ["tema", "renk"]),
        new("Arka plan", "ms-settings:personalization-background", ["duvar kağıdı", "masaüstü resmi"]),
        new("Renkler", "ms-settings:colors", ["karanlık mod", "koyu", "açık", "vurgu"]),
        new("Kilit ekranı", "ms-settings:lockscreen", []),
        new("Uygulamalar", "ms-settings:appsfeatures", ["kaldır", "program", "yüklü"]),
        new("Varsayılan uygulamalar", "ms-settings:defaultapps", ["tarayıcı"]),
        new("Başlangıç uygulamaları", "ms-settings:startupapps", ["açılış", "otomatik başlat"]),
        new("Hesaplar", "ms-settings:yourinfo", ["kullanıcı", "profil"]),
        new("Oturum açma seçenekleri", "ms-settings:signinoptions", ["parola", "pin", "windows hello"]),
        new("Tarih ve saat", "ms-settings:dateandtime", ["saat dilimi", "zaman"]),
        new("Dil ve bölge", "ms-settings:regionlanguage", ["klavye", "dil"]),
        new("Oyun modu", "ms-settings:gaming-gamemode", ["oyun"]),
        new("Erişilebilirlik", "ms-settings:easeofaccess", ["büyüteç", "okuyucu", "kontrast"]),
        new("Gizlilik ve güvenlik", "ms-settings:privacy", ["izin", "konum", "kamera"]),
        new("Windows Update", "ms-settings:windowsupdate", ["güncelleme", "güncelle"]),
        new("Güç ve pil", "ms-settings:powersleep", ["uyku", "enerji", "batarya"]),
        new("Depolama", "ms-settings:storagesense", ["disk", "alan", "temizle"]),
        new("Bildirimler", "ms-settings:notifications", ["rahatsız etme", "odak"]),
        new("Yazıcılar ve tarayıcılar", "ms-settings:printers", ["yazıcı"]),
        new("Fare", "ms-settings:mousetouchpad", ["imleç", "işaretçi", "touchpad"]),
        new("Hakkında", "ms-settings:about", ["sistem", "bilgisayar adı", "özellikler"]),
        new("VPN", "ms-settings:network-vpn", []),
        new("Proxy", "ms-settings:network-proxy", ["vekil"]),
        new("Görev çubuğu", "ms-settings:taskbar", []),
    ];
}
