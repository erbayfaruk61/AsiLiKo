<p align="center">
  <img src="src/AsiLiKo.UI/Assets/logo.png" alt="AsiLiKo" width="112" height="112" />
</p>

<h1 align="center">AsiLiKo</h1>

<p align="center">
  <strong>Windows için tek tepsi uygulamasında toplanmış küçük ama her gün kullanılan araçlar.</strong><br>
  Sürükle-bırak dosya dönüştürme ve PDF düzenleme · ekran görüntüsü ve metin tanıma · renk seçici · sistem izleme · kablosuz cihaz pilleri · pencere yönetimi
</p>

<p align="center">
  <a href="https://github.com/erbayfaruk61/AsiLiKo/releases/latest"><img src="https://img.shields.io/github/v/release/erbayfaruk61/AsiLiKo?style=for-the-badge&logo=github&label=S%C3%BCr%C3%BCm&color=5E6AD2" alt="Son sürüm" /></a>
  <a href="https://github.com/erbayfaruk61/AsiLiKo/releases"><img src="https://img.shields.io/github/downloads/erbayfaruk61/AsiLiKo/total?style=for-the-badge&label=%C4%B0ndirme&color=10B981" alt="İndirme sayısı" /></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?style=for-the-badge&logo=windows&logoColor=white" alt="Windows 10 ve 11" />
  <img src="https://img.shields.io/badge/.NET-9-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 9" />
</p>

<p align="center">
  <a href="https://github.com/erbayfaruk61/AsiLiKo/releases/latest/download/AsiLiKo-win-x64.exe">
    <img src="https://img.shields.io/badge/%E2%AC%87%EF%B8%8F%20Hemen%20%C4%B0ndir-AsiLiKo--win--x64.exe-5E6AD2?style=for-the-badge&logo=windows&logoColor=white" height="44" alt="AsiLiKo'yu indir" />
  </a>
  &nbsp;
  <a href="https://github.com/erbayfaruk61/AsiLiKo/releases">
    <img src="https://img.shields.io/badge/T%C3%BCm%20S%C3%BCr%C3%BCmler-Releases-27272F?style=for-the-badge&logo=github&logoColor=white" height="44" alt="Tüm sürümler" />
  </a>
</p>

<p align="center">
  <sub>Kurulum gerekmez · Tek dosya · İnternetsiz çalışır · Kendini otomatik günceller</sub>
</p>

---

<table>
  <tr>
    <td width="42%" align="center" valign="top">
      <img src="docs/images/main-window.png" alt="AsiLiKo ana penceresi" width="330" /><br>
      <sub><b>Ana pencere</b> — modüller ve hızlı erişim</sub>
    </td>
    <td width="58%" align="center" valign="top">
      <img src="docs/images/ring-pdf.png" alt="PDF için Ring halkası" width="300" /><br>
      <sub><b>Ring</b> — sürüklediğiniz dosyanın türüne göre açılan halka</sub><br><br>
      <img src="docs/images/ring-image.png" alt="Görsel için Ring halkası" width="200" />
      <img src="docs/images/ring-progress.png" alt="Dönüştürme ilerlemesi" width="200" /><br>
      <sub>Görsel halkası · bıraktıktan sonra ilerleme göstergesi</sub>
    </td>
  </tr>
</table>

## 📥 Kurulum

1. **[AsiLiKo-win-x64.exe](https://github.com/erbayfaruk61/AsiLiKo/releases/latest/download/AsiLiKo-win-x64.exe)** dosyasını indirin.
2. Kalıcı bir klasöre koyup çalıştırın (ör. `D:\Araçlar\AsiLiKo.exe`).
3. Açılan **kurulum sihirbazında** her aracın ne işe yaradığını okuyup kullanacaklarınızı seçin. Sihirbaz masaüstüne ve Başlat menüsüne kısayol ekler.

AsiLiKo saatin yanındaki sistem tepsisinde çalışır; simgesine tıklayınca ana pencere açılır. Seçmediğiniz araçlar hiç çalışmaz.

> **Otomatik güncelleme:** AsiLiKo günde bir kez yeni sürüm olup olmadığına bakar. Yeni sürüm varsa ana pencerede bildirim çıkar; **Güncelle**'ye basınca indirilir, kendini değiştirir ve yeniden açılır.

---

## 🍩 Ring — Sürükle, bırak, dönüştür

Bir dosyayı sürüklerken **Shift**'e basın: imlecin etrafında bir halka açılır. Dosyayı istediğiniz biçimin üzerine bırakın; sonuç orijinal dosyanın yanına kaydedilir. Hiçbir dosya internete gönderilmez.

- Halka, sürüklenen dosyanın türüne göre değişir (PDF, görsel, video, ses, belge, arşiv).
- **Tab** veya **fare tekerleği** halkayı çevirir ve arka yüzdeki ek araçları gösterir.
- Halkanın ortasına bırakmak işlemi iptal eder.
- Bıraktıktan sonra halka bir ilerleme göstergesine dönüşür, işlem bitince onay işareti görünür.

<p align="center">
  <img src="docs/images/ring-pdf.png" alt="PDF halkası, ön yüz" width="300" />
  &nbsp;&nbsp;
  <img src="docs/images/ring-pdf-back.png" alt="PDF halkası, arka yüz" width="300" /><br>
  <sub>PDF halkası: ön yüz ve <b>Tab</b> ile açılan arka yüz</sub>
</p>

### 📄 PDF araçları

| Halkadaki dilim | Ne yapar? |
|---|---|
| **JPG / PNG** | Her sayfayı görsele çevirir (tek sayfa ise dosyanın yanına, çok sayfa ise bir klasöre) |
| **Düzenle** | Sayfa düzenleyiciyi açar (aşağıda) |
| **Ayır** | Her sayfayı ayrı bir PDF yapar |
| **Birleştir** | Bırakılan PDF'leri sırasıyla tek dosyada birleştirir |
| **Sayfa al** | `1-3, 5, 8-` gibi bir aralığı yeni PDF'e ya da JPG/PNG'ye çıkarır |
| **TXT** | PDF'teki metni sayfa sırasıyla metin dosyasına çıkarır |
| *Arka yüz:* **Sola / Sağa / 180°** | Tüm sayfaları döndürür |
| *Arka yüz:* **Uzun** | Bütün sayfaları alt alta tek bir uzun PNG yapar |
| *Arka yüz:* **Kapak** | İlk sayfayı JPG olarak kaydeder |

PDF dosyalarına Dosya Gezgini'nde **sağ tıklayınca** da "AsiLiKo" altında *Sayfa düzenleyicide aç*, *JPG'ye çevir* ve *Sayfalara ayır* çıkar (Windows 11'de "Diğer seçenekleri göster" altında).

Sayfa işlemleri kayıpsızdır: içerik yeniden sıkıştırılmaz, yazılar seçilebilir kalır. Görsele çevirme çözünürlüğü (96–300 DPI) ayarlardan seçilir.

<p align="center">
  <img src="docs/images/pdf-editor.png" alt="PDF sayfa düzenleyici" width="820" /><br>
  <sub><b>PDF Sayfa Düzenleyici</b> — sürükleyerek sıralayın, döndürün, silin, başka PDF'lerden sayfa ekleyin; seçili sayfaları ayrı PDF veya JPG olarak kaydedin</sub>
</p>

### 🖼️ Diğer dosya türleri

| Tür | Ön yüz | Arka yüz |
|---|---|---|
| **Görsel** | PNG, JPG, WEBP, PDF (çok görsel → tek PDF), ICO, ZIP | Sola/sağa döndür, gri tonlama, %50 küçült, BMP, TIFF, 2× / 4× büyütme |
| **Video** | MP4, MKV, GIF, MP3 (sesi çıkar), WAV, Düzenle (kes, birleştir, kırp, küçült), ZIP | 720p, 480p, WhatsApp (en çok 64 MB) |
| **Ses** | MP3, WAV, FLAC, OGG, AAC, ZIP | — |
| **Belge** | Markdown ↔ HTML ↔ TXT, ZIP | — |
| **Arşiv** | ZIP, 7Z, RAR, TAR, GZ, BZ2, XZ açma (şifreliyse şifre sorar); ZIP / TAR.GZ paketleme, AES-256 şifreli ZIP | — |

> VCD'lerdeki `.dat` videoları da tanınır. Sesi kayan videolarda **Düzenle** penceresinden sesi tıklayarak ileri geri kaydırıp dinleyerek ayarlayabilirsiniz.
>
> Video ve ses için FFmpeg gerekir; **Genel Ayarlar › Harici Araçlar**'dan tek tıkla indirilir.

---

## 🧰 Diğer araçlar

### 📸 Ekran Yakalama
| Kısayol | İşlem |
|---|---|
| `PrintScreen` | Tüm ekran |
| `Ctrl + PrintScreen` | Seçilen bölge |
| `Alt + PrintScreen` | Aktif pencere |
| `Shift + PrintScreen` | Seçilen bölgedeki metni okuyup panoya kopyalar (OCR) |

Görüntüler kalem, fosforlu kalem, çizgi, dikdörtgen, elips, ok, numara, metin, mozaik ve kırpma araçlarıyla düzenlenebilir (Ctrl+Z geri al, Ctrl+Y ileri al, Ctrl+C kopyala, Ctrl+S kaydet); düzenleyicideki **Metin Oku** ile yalnızca sürükleyerek seçtiğiniz alanın metni okunur ya da her zaman üstte duran bir pencere olarak ekrana sabitlenebilir. Kısayollar ayarlardan değiştirilebilir.

### 🎨 Renk Seçici
`Win + Shift + C` ile ekranda büyüteçli bir damlalık açılır; tıkladığınız noktanın rengi panoya kopyalanır.
- Kısayol başka bir programda kullanılıyorsa boş bir kısayola kendiliğinden geçer ve bildirir
- **Ok tuşları** imleci 1 piksel (Shift ile 10) kaydırır, **tekerlek** yakınlaştırır, **Esc** iptal eder
- Kopyalama biçimi: `#1E90FF`, `1E90FF`, `rgb(30, 144, 255)` veya `hsl(210, 100%, 56%)`
- Son 18 renk ayar sayfasında saklanır; tıklayınca tekrar kopyalanır

### 📊 Sistem İzleyici
Görev çubuğunda canlı CPU, RAM, ağ hızı, ping ve CPU/GPU sıcaklığı. Yüksek kullanım ve sıcaklık için uyarılar. Tam ekran oyun ve videolarda kendini gizler. Widget'ın hangi ekranların görev çubuğunda görüneceğini tek tek seçebilirsiniz.

> **CPU sıcaklığı:** Windows CPU sıcaklığını yalnızca yönetici yetkili bir sürücüyle okutur. Ayarlardaki **Etkinleştir** düğmesi bir kez yönetici onayı ister; imzalı [PawnIO](https://github.com/namazso/PawnIO) sürücüsünü kurar ve oturum açılınca çalışan küçük bir sensör yardımcısı ekler. Yardımcı yalnızca sensörleri okur ve AsiLiKo kapanınca kapanır.

### 🔋 Kablosuz Pil İzleyici
Bluetooth, BLE ve 2.4 GHz alıcılı fare, klavye, kulaklık ve kumandaların pil seviyesini görev çubuğunda gösterir; düşük pil ve şarj tamamlandı bildirimleri verir.
- **Marka desteği:** Logitech, Razer, Corsair, SteelSeries, HyperX, Xbox, PlayStation, **Huawei/Honor** (FreeBuds: sol, sağ ve kutu ayrı ayrı)
- **Standart HID:** Pil seviyesini HID standardıyla bildiren diğer markalar da otomatik okunur
- Widget'ın gösterileceği ekranlar ayarlardan seçilir
- **Cihaz Tanılama:** Bağlı cihazları ve pil bilgisi gönderip göndermediklerini listeler; rapor tek tuşla kopyalanır

> Bazı markasız 2.4 GHz cihazlar pil bilgisini bilgisayara hiç göndermez; bunları hiçbir yazılım okuyamaz.

### 🪟 Pencere Yöneticisi
| Kısayol | İşlem |
|---|---|
| `Alt + Sol Tık` ile sürükle | Pencereyi en yakın köşeden boyutlandırır |
| `Alt + Fare Tekerleği` | Pencere saydamlığı (ayarlardan açılır) |
| `Alt + Orta Tık` | Pencereyi her zaman üstte sabitler (ayarlardan açılır) |

İstemediğiniz uygulamalar istisnalara eklenebilir: **Pencere Bul**'a basıp 3 saniye içinde uygulamanın üzerine gelin; çıkan bildirime tıklarsanız istisnalara eklenir. Ring istisnalarında da aynısı geçerli.

### ⚙️ Ortak özellikler
- Ana ekrandan kurulum sihirbazı, kısayol listesi, güncelleme denetimi ve klasörlere hızlı erişim
- Tepsi menüsünden tüm araçları tek tıkla duraklatma
- Windows bildirimleri yerine AsiLiKo'nun kendi, temaya uyan bildirimleri
- Tam ekran oyun/filmde ve Uzak Masaüstü oturumunda göstergeleri otomatik gizleme
- Koyu, açık veya Windows'u izleyen tema; klavyeyle tam gezinme

Ayarlar ve günlükler `%APPDATA%\AsiLiKo` klasöründe tutulur.

---

## 🛠️ Geliştirme

Gereksinimler: Windows ve **.NET 9 SDK**.

```powershell
dotnet build AsiLiKo.sln                                  # derle
powershell -ExecutionPolicy Bypass -File publish.ps1      # dist\portable\AsiLiKo.exe üret
dist\portable\AsiLiKo.exe --readme-shots docs\images      # README görsellerini yeniden üret
```

| Komut satırı | İşlem |
|---|---|
| `--setup` | Kurulum sihirbazını açar |
| `--pdf-editor dosya.pdf [...]` | PDF sayfa düzenleyiciyi doğrudan açar |
| `--video-editor video.mp4` | Video düzenleyiciyi doğrudan açar |
| `--convert İŞLEM dosya [...]` | Bir Ring işlemini halkasız çalıştırır (ör. `PDF_JPG`, `PDF_SPLIT`, `PDF_MERGE`, `PNG`) |

**Yayın:** `Directory.Build.props` içindeki sürümü artırın, `RELEASE_NOTES.md`'ye bu sürümün öne çıkanlarını yazın, `v<sürüm>` etiketini gönderin. GitHub Actions exe'yi üretip yayınlar; etiket ile sürüm farklıysa yayın durur. Değişiklik geçmişi: [CHANGELOG.md](CHANGELOG.md).

## 🙏 Teşekkürler

- Ring'in halka tasarımı [Filee](https://github.com/KnifeLemon/Filee)'den (MIT) esinlenmiştir.
- [PDFsharp](https://github.com/empira/PDFsharp), [PdfPig](https://github.com/UglyToad/PdfPig), [Magick.NET](https://github.com/dlemstra/Magick.NET), [SharpCompress](https://github.com/adamhathcock/sharpcompress), [SharpHook](https://github.com/TolikPylypchuk/SharpHook), [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), [PawnIO](https://github.com/namazso/PawnIO) ve [FFmpeg](https://ffmpeg.org/).
- Resim büyütme [Upscayl](https://github.com/upscayl/upscayl-ncnn) motoruyla (AGPL-3.0) yapılır; uygulamayla dağıtılmaz, istenince indirilir.
- Metin tanıma penceresindeki Türkçe ↔ İngilizce çeviri [translateLocally](https://github.com/XapaJIaMnu/translateLocally) motoruyla (MIT) çevrimdışı yapılır; motor ve dil modelleri (Bergamot, CC-BY-SA-4.0; Mozilla Firefox çeviri modeli) istenince indirilir.
