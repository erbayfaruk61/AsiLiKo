# Değişiklik Günlüğü

Sürüm numarası `Directory.Build.props` dosyasından yönetilir.
Hata düzeltmelerinde son hane, yeni özelliklerde ortadaki hane artırılır.

## 1.3.1

### Düzeltilen
- Cihaz Tanılama ekranı bazı bilgisayarlarda "taranıyor" durumunda takılı kalıyordu: yanıt vermeyen HID cihazlarına yapılan istekler artık 0,5 saniyede iptal ediliyor ve tarama arayüzü kilitlemeden arka planda yapılıyor.
- Aynı sebeple pil taraması da asılı kalıp pil göstergesinin güncellenmesini durdurabiliyordu.
- HID cihaz bilgileri her taramada cihazlara yeniden sorulmuyor (daha az iş yükü).
- **Bluetooth sorgusu 30 saniyeden 0,1 saniyeye indi:** 1.2.0'da eklenen "bağlı Bluetooth cihazları" sorgusu Windows'ta Bluetooth taramasını tetikleyip her pil taramasında ~30 saniye sürüyordu. Bu, pil göstergesinin geç güncellenmesine ve Bluetooth cihazlarında takılmalara yol açabiliyordu. Artık doğrudan bağlı cihaz listesi kullanılıyor.
- Cihaz Tanılama'da aynı Bluetooth cihazı iki kez listelenmiyor; adı bildirilmeyen cihazlarda Windows'taki adı gösteriliyor; iCUE gibi sürücülerin sanal cihazları gizleniyor; özel okuyucusu olan markalar için açıklama eklendi.
- Ana pencere küçük veya yüksek ölçekli ekranlarda ekrana sığacak şekilde kısalıyor; hızlı erişim düğmeleri daha kompakt.

## 1.3.0

### Yeni
- **Açık tema:** Genel Ayarlar → Görünüm'den Koyu, Açık veya Sistem (Windows ayarını izler) seçilebiliyor. Tema yeniden başlatınca uygulanır; ayar ekranında "Şimdi yeniden başlat" düğmesi var.
- **Performans:** Pencere Yöneticisi'nin fare/klavye kancaları artık ayrı bir iş parçacığında çalışıyor. Önceden arayüz meşgulken (ör. gösterge güncellenirken) fare imleci sistem genelinde kısa süreli takılabiliyordu.
- **Klavyeyle tam kullanım:** Ana listedeki modül kartlarına Tab ile gelinip Enter/Boşluk ile açılabiliyor; odaklanan öğe çerçeveyle gösteriliyor, kartların ekran okuyucu adları var.

## 1.2.1

### Arayüz
- Görev çubuğu göstergelerindeki emoji simgeler Windows ikon yazı tipiyle değiştirildi (Sistem İzleyici ve Pil İzleyici); sıcaklıklar "CPU / GPU" etiketiyle gösteriliyor.
- Pil açıklamalarındaki emojiler kaldırıldı ("Şarj oluyor", "Tam dolu").
- Yeni sürüm varken tepsi simgesinde yeşil bir nokta ve "Yeni sürüm" açıklaması görünüyor.

## 1.2.0

### Yeni
- **Standart HID pil okuyucusu:** Özel desteği olmayan markaların (2.4 GHz alıcılı veya Bluetooth) klavye, fare ve kulaklıkları, HID standardındaki pil alanını bildiriyorsa artık okunuyor.
- **Cihaz Tanılama ekranı** (Pil İzleyici ayarları → "Cihaz Tanılama"): bağlı tüm Bluetooth ve HID cihazlarını, türünü, bağlantısını, VID/PID bilgisini ve pil bilgisi gönderip göndermediğini listeler. Rapor tek tuşla kopyalanabilir.
- Bağlı ama pil bilgisi göndermeyen Bluetooth klavye/fare/kulaklıklar listede "Pil bilgisi göndermiyor" olarak görünüyor (göstergede ve bildirimlerde yer almaz).
- İlk kurulumda masaüstü ve Başlat menüsü kısayolu oluşturuluyor; önceki sürümden güncelleyenlere bir kez ekleniyor. Genel Ayarlar'a "Masaüstüne kısayol oluştur" düğmesi eklendi.

## 1.1.0 — İlk yayın

AsiLiKo'nun ilk genel sürümü.

### Araçlar
- **Ring:** dosya sürüklerken açılan halka menüyle görsel, PDF, video/ses, belge ve arşiv dönüştürme
- **Ekran Yakalama:** tam ekran, bölge, aktif pencere ve OCR; dahili düzenleyici ve ekrana sabitleme
- **Sistem İzleyici:** görev çubuğunda CPU, RAM, ağ, ping ve sıcaklık göstergesi; uyarılar
- **Kablosuz Pil İzleyici:** Bluetooth/BLE/2.4 GHz cihazlar için pil göstergesi ve bildirimler
- **Pencere Yöneticisi:** Alt + sürükle ile boyutlandırma, saydamlık ve üstte sabitleme

### Uygulama
- İlk açılışta her aracı açıklayan kurulum sihirbazı; seçim tamamlanana kadar hiçbir araç çalışmaz
- Ana ekranda hızlı erişim: kurulum sihirbazı, klavye kısayolları listesi, güncelleme denetimi, ekran görüntüsü ve ayar klasörleri
- GitHub üzerinden otomatik güncelleme (indir, eski exe'nin yerine geç, yeniden aç)
- Bir kısayol başka uygulama tarafından kullanılıyorsa uyarı
- Erişilebilirlik: okunabilir metin kontrastı, klavye odak göstergesi, ekran okuyucu adları
