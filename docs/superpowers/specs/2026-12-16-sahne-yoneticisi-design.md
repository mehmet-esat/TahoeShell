# Sahne Yöneticisi (Stage Manager) — tasarım

Tarih: 2026-12-16. Onay: kullanıcı yaklaşımı ("Canlı, ekran dışında") ve küçük resim biçimini ("Düz, canlı") seçti;
tasarımın geri kalanı sohbette önerildi, itiraz gelmedi.

## Amaç
macOS Tahoe'daki Sahne Yöneticisi: her ekranda önde tek uygulama durur, son kullanılan diğer uygulamalar ekranın
solunda küçük canlı resimler olarak dizilir; birine tıklayınca yer değiştirirler. Kullanıcı "orijinal Mac'teki" gibi
istiyor; projede öncelik görünüm, sonra RAM.

## Hedefler
- Denetim merkezindeki Sahne Yöneticisi dairesi gerçek aç/kapa olur (şu an Mission Control'ü açıyor). Açık durum
  beyaz daire + mavi simge (diğer daireler gibi), ayarlarda (`config.json`) saklanır, açılışta geri gelir.
- Her monitör ayrı: o monitördeki öndeki uygulama sahnede, aynı monitördeki diğer uygulamaların pencereleri ekran
  dışına taşınır ve solda şeritte gösterilir.
- Şerit: en fazla 6 uygulama, en son kullanılan üstte; dikeyde ortalı. Her uygulama = en üstteki penceresinin canlı,
  düz DWM küçük resmi (yuvarlak köşe ve gölge), birden fazla penceresi varsa arkasında üst üste 1-2 kart; sol altta
  uygulamanın dock ikonu.
- Şeritte bir uygulamaya tıklayınca: o uygulama sahneye gelir, öndeki şeride gider. Geçiş animasyonlu (~280 ms):
  giden pencere yerinden şeritteki yuvasına küçülür, gelen yuvasından eski yerine büyür.
- Dock, Spotlight, Windows Alt+Tab, görev değiştirme ya da yeni açılan uygulama — öne gelen her uygulama aynı şekilde
  sahneye gelir (ön plan değişimine göre).
- Şerit macOS'taki gibi yer ayırmaz, ekran daralmaz (kullanıcı 2026-12-16; bir ara solda 238 DIP yer ayıran sürüm
  denendi, "ekranı küçültmemesi lazım" dedi). Şerit en üstte durur. Sahnedeki bir pencere küçük resimlere değmiyorsa
  açıktır; değiyorsa (ör. büyütülmüş pencere) sola kayarak gizlenir. Fare ekranın sol kenarında 150 ms bekleyince
  pencerenin üstünde açılır, fare şeritten ayrıldıktan 300 ms sonra yine gizlenir. Tam ekran uygulamada (oyun, tam
  ekran video) kapalıdır, sol kenar da açmaz.
- Kapatınca bütün pencereler eski yerlerine döner. Kabuk temiz kapanınca da.
- Kabuk çökerse bekçi süreç pencereleri eski yerlerine geri koyar (konumlar dosyada).

## Hedef dışı (ilk sürüm)
- Pencere gruplamak (şeritten sahneye sürükleyip bırakmak, Shift+tık).
- Eğik (3B) küçük resimler: DWM küçük resmi dönüştürülemiyor; ekran yakalama gerektirir (kullanıcı düzü seçti).
- "Duvar kağıdına tıklayınca masaüstünü göster".
- Simge durumundaki pencereler: dokunulmaz, şeritte görünmez (Mac'te de dock'a gider).

## Olmaması gerekenler (anti-hedef)
- Tam ekran oyun ya da video önde iken hiçbir şeye dokunmamak (kullanıcı oyun oynuyor).
- Geçici pencereler (bildirim, ekran alıntısı katmanı, menüler, sahipli iletişim kutuları, kabuğun kendi pencereleri,
  masaüstü) sahneyi değiştirmemeli.
- Pencere ekran dışındayken başka DPI'lı monitöre "en yakın" düşüp boyut değiştirmemeli (2. monitör 4K %150, 1.'nin
  üstünde): ekran dışı konum, en yakın monitörü pencerenin kendi monitörü olacak şekilde seçilir.
- Kabuk çökünce pencereler kaybolmamalı.

## Yaklaşımlar
1. **Ekran dışına taşıma + canlı DWM küçük resmi (seçilen).** Pencereler SetWindowPos ile görünen alanın dışına
   taşınır (boyut ve büyütülmüş durumu korunur), şerit DWM küçük resimleriyle canlı çizilir. Mac'e en yakın; bedeli
   çökmeye karşı konum kaydı ve bekçi.
2. Simge durumuna küçültme + sabit resim (PrintWindow). Basit ve çökmeye dayanıklı ama resimler donuk, Windows'un
   küçültme animasyonu görünür. Kullanıcı seçmedi.
3. Ekran yakalama (Windows.Graphics.Capture) ile eğik canlı resimler. Mac'e birebir ama çok daha fazla iş, ekran kartı
   belleği, bazı uygulamalarda siyah kalma riski. Kullanıcı düzü seçti.

## Davranış kuralları
- Uygulama kimliği ve "uygulama penceresi" tanımı dock'un `WindowTracker`'ıyla aynı (görev çubuğu kuralları, exe'ye
  göre grup). Bir uygulamanın pencereleri monitöre göre ayrılır: sahne/şerit kararı (uygulama, monitör) çifti için.
- Ön plan değişince (120 ms birleştirme): ön plan bir uygulama penceresiyse, tam ekran değilse ve kabuğun değilse,
  o uygulama kendi monitöründe sahneye gelir. Penceresi ekran dışındaysa geri getirilir. Önceki sahne uygulamasının o
  monitördeki görünür, küçültülmemiş pencereleri ekran dışına taşınır ve uygulama şeridin başına eklenir.
- Açılışta (Sahne Yöneticisi açılınca) her monitörde Z sırasında en üstteki uygulama sahnede kalır, diğerleri şeride.
- Pencereleri kapanan uygulama şeritten düşer; ekran dışındaki bir penceresi kapanırsa kaydı silinir.
- Şeritte 6'dan fazla uygulama varsa fazlası gizli kalır (dock ve Alt+Tab ile ulaşılır).
- Ekran dışı konum: pencere boyutu korunur; görünen tüm monitörlerin dışında, en yakın monitörü kendisi olan ilk
  aday (alt, üst, sol, sağ). Uygun aday yoksa pencereye dokunulmaz.
- Kapatırken / kabuk kapanırken: kayıtlı her pencere, hâlâ bizim koyduğumuz ekran dışı yerdeyse eski yerine döner.

## Çökme güvenliği
- Taşınan her pencere `%APPDATA%\TahoeShell\stage.json`'a yazılır (hwnd, eski sol/üst, ekran dışı sol/üst).
  Temiz kapanışta geri koyulup dosya silinir.
- Bekçi süreç ana süreç ölünce dosyayı okur, pencere hâlâ ekran dışı konumdaysa eski yerine taşır, dosyayı siler.
  Kabuk açılışta da aynı geri yüklemeyi yapar (bekçi de öldüyse).

## Görünüm ölçüleri (önerim, ekranda ayarlanacak)
- Yuva: genişlik 190 DIP, yükseklik en çok 130 DIP; soldan 18 DIP; yuvalar arası 26 DIP; menü çubuğu ile dock
  arasındaki alanda dikeyde ortalı. Resim yuvaya oranını koruyarak sığar.
- Arka kartlar: her biri 6 DIP sağa/yukarı kaymış, %92 boyutta, %70 opak (yalnızca 2. ve 3. pencere).
- İkon 34 DIP, yuvanın sol alt köşesinin 10 DIP dışına taşar.
- Gölge: yuva başına yumuşak gölge (24 DIP bulanık, %35), resmin altında.

## Bileşenler
- `TahoeShell.Core/Stage/StageModel.cs`: monitör başına sahne uygulaması + şerit sırası (saf mantık, testli).
- `TahoeShell.Core/Stage/StageGeometry.cs`: ekran dışı konum seçimi ve şerit yuva yerleşimi (saf, testli).
- `TahoeShell.Core/Stage/StageRecord.cs`: stage.json kayıtları (yaz, oku, sil; testli).
- `TahoeShell/Stage/StageManagerController.cs`: aç/kapa, ön plan izleme, pencere taşıma, kayıt.
- `TahoeShell/Stage/StageStripWindow.cs`: monitör başına şerit (en üstteki, odak almayan, kayarak açılıp kapanan pencere).
- `TahoeShell/Stage/StageTransition.cs`: geçiş animasyonu için kısa ömürlü, tıklama geçiren tam ekran katman.
- `SurfaceWindow`: en üstte olmayan pencere seçeneği.
- Denetim merkezi dairesi, `ShellConfig.StageManager`, komut `--stage` (14), bekçi geri yüklemesi.

## Benim kararlarım (yapıcı gözüyle okurken çıkanlar)
- Şerit penceresi Z sırasında masaüstü pencerelerinin (Progman / WorkerW; Wallpaper Engine de WorkerW kullanıyor)
  hemen üstüne konur; her ön plan değişiminde yeri yeniden doğrulanır. Odak almaz, tıklanınca öne çıkmaz.
- Şerit penceresi yalnızca yuvaları kapsayacak kadar yüksek (tam ekran sütun değil): sol kenardaki masaüstü
  simgelerinin çoğu tıklanabilir kalır. Yuvaların arkasındaki simgeler örtülür (Mac'te de Sahne Yöneticisi masaüstü
  öğelerini gizliyor).
- Şeritteki uygulamanın birden fazla penceresi varsa tıklayınca o monitördeki tüm pencereleri geri gelir, en üstteki
  öne getirilir.
- Mission Control, Sahne Yöneticisi'nin ekran dışına taşıdığı pencereleri göstermez.
- Monitör eklenir/çıkarsa: tüm pencereler eski yerine döner, 2 sn sonra dağıtım yeniden yapılır.
- Kullanıcı ekran dışındaki bir pencereyi başka yere taşıdıysa (Win+Shift+ok vb.) geri koyarken ona dokunulmaz.
- Arka planda açılıp öne gelmeyen yeni pencereler bir sonraki sahne değişimine kadar görünür kalır.
- Yuvalar yer değiştirirken şerit animasyonsuz yeniden dizilir (yalnızca sahne↔şerit geçişi animasyonlu).

## Builder'a bırakılanlar
- Animasyon eğrisi, birleştirme süreleri, sol kenar algılama gecikmesi (150 ms) ve kapanma gecikmesi (300 ms) ekranda ayarlanır.
