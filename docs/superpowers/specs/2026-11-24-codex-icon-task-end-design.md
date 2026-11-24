# Codex ikonu ve görevi sonlandır — kısa tasarım

## Amaç

Dock'taki Codex öğesi doğru, Tahoe-uyumlu Codex simgesiyle görünsün; çalışan uygulamaların sağ tık menüsünde, yanıt vermeyen uygulamaları zorla kapatacak bir eylem bulunsun.

## Yaklaşım

- `DockIconNames`, `codex.exe` için kullanıcı tarafından sağlanmış PNG/ICO varsa önce onu, yoksa kabuğun yerleşik `codex.svg` simgesini seçecek. Böylece uygulamanın genel OpenAI/ChatGPT simgesine geri düşülmez.
- `DockController`, mevcut `Çıkış` eylemini değiştirmeyecek: bu eylem pencerelere `WM_CLOSE` gönderir. Yeni `Görevi sonlandır` eylemi, seçili uygulama grubunun pencere işlem kimliklerini tekilleştirip yalnızca bu işlemleri `Process.Kill()` ile sonlandıracak.

## Kapsam dışı

- Uygulamanın tüm çocuk süreçlerini veya pencere sahibi olmayan yardımcı süreçlerini topluca kapatmak.
- Genel Dock düzeni, menü sırası ya da diğer ikonları değiştirmek.

## Doğrulama

- Birim testleri, Codex ikon önceliğini ve aynı işleme ait birden fazla pencerenin tek kez sonlandırılmak üzere seçilmesini doğrular.
- Tüm test projesi ve Release build çalıştırılır.
