# AsiLiKo

**AsiLiKo**, Windows 10/11 için küçük ama sık kullanılan araçları tek bir hafif tepsi uygulamasında toplar: dosya dönüştürme, ekran görüntüsü ve metin tanıma (OCR), sistem izleme, kablosuz cihaz pil takibi ve pencere yönetimi.

Her araç ayrı bir modüldür. İlk açılışta hangi araçları kullanacağınızı siz seçersiniz; seçmedikleriniz hiç çalışmaz.

---

## İndirme ve kurulum

Kurulum gerekmez, tek dosyalık taşınabilir bir `.exe` olarak çalışır.

1. [Releases](../../releases/latest) sayfasından `AsiLiKo-<sürüm>-win-x64.exe` dosyasını indirin.
2. Dosyayı kalıcı bir klasöre koyup çalıştırın (ör. `D:\Araçlar\AsiLiKo.exe`).
3. Açılan **kurulum sihirbazında** her aracın ne işe yaradığını okuyup kullanacaklarınızı seçin. Sihirbaz masaüstüne ve Başlat menüsüne kısayol da ekler.

AsiLiKo saatin yanındaki sistem tepsisinde çalışır. Simgesine tıklayınca ana pencere açılır.

### Otomatik güncelleme

AsiLiKo günde bir kez GitHub'da yeni sürüm olup olmadığını denetler. Yeni sürüm varsa ana pencerenin üstünde bildirim çıkar; **Güncelle** düğmesine basınca yeni sürüm indirilir, eski exe'nin yerine geçer ve uygulama yeniden açılır. Ana ekrandaki **Güncellemeleri Denetle** ile hemen de denetleyebilirsiniz.

---

## Araçlar

### Ring — Sürükle ve dönüştür
Bir dosyayı sürüklerken **Shift**'e bastığınızda imlecin etrafında bir halka menü açılır; dosyayı bırakmak istediğiniz biçimin üzerine getirmeniz yeterli. İnternet gerekmez.
- **Görseller:** PNG, JPG, WEBP, ICO, PDF; birden fazla görseli tek PDF'te birleştirme
- **PDF:** birleştirme ve sayfalara bölme
- **Video ve ses:** MP4, MKV, GIF, MP3, WAV, FLAC, OGG, AAC (FFmpeg gerekir; Ayarlar > Ring'den tek tıkla kurulur)
- **Belgeler:** Markdown ↔ HTML ↔ TXT
- **Arşivler:** ZIP, 7Z, RAR, TAR, GZ, BZ2, XZ açma; ZIP / TAR.GZ paketleme
- İstediğiniz uygulamalarda devre dışı bırakılabilir

### Ekran Yakalama
| Kısayol | İşlem |
|---|---|
| `PrintScreen` | Tüm ekran |
| `Ctrl + PrintScreen` | Seçilen bölge |
| `Alt + PrintScreen` | Aktif pencere |
| `Shift + PrintScreen` | Seçilen bölgedeki metni okuyup panoya kopyalar (OCR) |

Kısayollar ayarlardan değiştirilebilir. Yakalanan görüntü kalem, şekil, mozaik ve kırpma araçlarıyla düzenlenebilir veya her zaman üstte duran bir pencere olarak ekrana sabitlenebilir.

> Ekran Yakalama açıkken PrintScreen tuşunu Windows Ekran Alıntısı Aracı yerine AsiLiKo kullanır.

### Sistem İzleyici
Görev çubuğunda canlı CPU, RAM, ağ hızı, ping ve CPU/GPU sıcaklığı göstergesi. Yüksek kullanım ve sıcaklık için ayarlanabilir uyarılar. Tam ekran oyun ve videolarda kendini gizler.

### Kablosuz Pil İzleyici
Bluetooth, BLE ve 2.4 GHz alıcılı fare, klavye, kulaklık ve oyun kumandalarının pil seviyesini görev çubuğunda gösterir; düşük pil ve şarj tamamlandı bildirimleri verir.
- **Marka desteği:** Logitech, Razer, Corsair, SteelSeries, HyperX, Xbox, PlayStation
- **Standart HID:** Diğer markalar, pil seviyesini HID standardıyla bildiriyorsa otomatik okunur
- **Cihaz Tanılama:** Ayarlar'daki "Cihaz Tanılama" bağlı tüm cihazları ve pil bilgisi gönderip göndermediklerini listeler; rapor tek tuşla kopyalanabilir

> Bazı (özellikle markasız 2.4 GHz alıcılı) cihazlar pil bilgisini bilgisayara hiç göndermez. Bu cihazlar listede "Pil bilgisi göndermiyor" olarak görünür; hiçbir yazılım bunları okuyamaz.

### Pencere Yöneticisi
| Kısayol | İşlem |
|---|---|
| `Alt + Sol Tık` ile sürükle | Pencereyi en yakın köşeden boyutlandırır |
| `Alt + Fare Tekerleği` | Pencere saydamlığı (ayarlardan açılır) |
| `Alt + Orta Tık` | Pencereyi her zaman üstte sabitler (ayarlardan açılır) |

Tetik tuşu Alt, Ctrl veya Win olarak değiştirilebilir; istenen uygulama ve pencerelerde devre dışı bırakılabilir.

### Ortak özellikler
- **Hızlı erişim:** Ana ekrandan kurulum sihirbazı, klavye kısayolları listesi, güncelleme denetimi, ekran görüntüsü ve ayar klasörleri
- **Duraklat:** Tepsi menüsünden tüm araçları ve kısayolları tek tıkla durdurma
- Tam ekran oyun/film sırasında ve Uzak Masaüstü (RDP) oturumunda göstergeleri ve bildirimleri otomatik gizleme
- Tıklanabilir, sesli (kapatılabilir) bildirimler
- Koyu, açık veya Windows'u izleyen tema; klavyeyle tam gezinme

Ayarlar ve günlükler `%APPDATA%\AsiLiKo` klasöründe tutulur.

---

## Geliştirme

Gereksinimler: Windows, **.NET 9 SDK**

```powershell
# Derle
dotnet build AsiLiKo.sln

# Tek dosyalık taşınabilir exe üret (dist\portable\AsiLiKo.exe)
powershell -ExecutionPolicy Bypass -File publish.ps1
```

Kurulum sihirbazını yeniden açmak için uygulamayı `--setup` parametresiyle başlatın veya ana ekrandaki **Kurulum Sihirbazı** düğmesini kullanın.

### Proje yapısı
| Klasör | İçerik |
|---|---|
| `src/AsiLiKo.Contracts` | Modüllerin uyduğu ortak arayüzler (`IAsilikoModule`, kısayol ve bildirim tipleri) |
| `src/AsiLiKo.Core` | Modül yükleyici, ayarlar, global kısayollar, güncelleme servisi |
| `src/AsiLiKo.UI` | Tepsi uygulaması, ana pencere, kurulum sihirbazı, stiller |
| `src/Modules/*` | Her araç için ayrı modül projesi |

### Sürüm ve yayın

Sürüm numarası yalnızca `Directory.Build.props` dosyasındaki `<Version>` alanından yönetilir:
- Hata düzeltmesi → son hane (1.1.0 → 1.1.1)
- Yeni özellik → ortadaki hane (1.1.1 → 1.2.0)

Yayın adımları:
1. `Directory.Build.props` içindeki sürümü artırın ve `CHANGELOG.md`'ye değişiklikleri yazın.
2. Commit'leyip aynı numarayla etiket gönderin:
   ```powershell
   git tag v1.1.1
   git push origin master v1.1.1
   ```
3. GitHub Actions `AsiLiKo-<sürüm>-win-x64.exe` dosyasını üretip yayınlar. Etiket ile `Directory.Build.props` sürümü farklıysa yayın durdurulur.
4. Kullanıcıların uygulaması yeni sürümü en geç 24 saat içinde görür.

Değişiklik geçmişi için [CHANGELOG.md](CHANGELOG.md) dosyasına bakın.
