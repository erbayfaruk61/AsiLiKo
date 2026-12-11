# AsiLiKo

**AsiLiKo**, Windows 10/11 için geliştirilmiş; dosya dönüştürme, ekran yakalama/OCR, donanım izleme, kablosuz cihaz pil takibi ve AltSnap tarzı pencere yönetimini tek bir hafif tepsi uygulamasında birleştiren modüler masaüstü yardımcı aracıdır.

---

## ✨ Modüller ve Özellikler

### 1. 🔘 Ring — Halka Hızlı Dönüştürücü
Dosyaları sürüklerken tetikleme tuşuna (`Shift` / `Ctrl` / `Alt`) basılı tutarak imleçte açılan radyal menü üzerinden çevrimdışı dönüşüm yapın:
- **Görseller:** `PNG`, `JPG`, `WEBP`, `PDF`, `ICO`, `ZIP` (çoklu görselleri tek PDF'te birleştirme).
- **PDF İşlemleri:** Çoklu PDF birleştirme (`BİRLEŞTİR`), sayfalara bölme (`AYIR`), görsel+PDF birleştirme.
- **Video & Ses:** `MP4`, `MKV`, `GIF`, `MP3`, `WAV`, `FLAC`, `OGG`, `AAC` (eksikse **Ayarlar > Ring** üzerinden tek tıkla otomatik **FFmpeg** kurulumu).
- **Belgeler:** `Markdown (.md)` ↔ `HTML` ↔ `TXT` dönüşümleri.
- **Arşivler:** `.zip`, `.7z`, `.rar`, `.tar`, `.tar.gz`, `.bz2`, `.xz` çıkarma ve `ZIP` / `TAR.GZ` paketleme.
- **Uygulama İstisnaları:** Belirli `.exe` uygulamalarında Ring'in açılmasını engelleme (**🎯 Uygulama Bul** destekli).

### 2. 📸 Ekran Yakalama (ScreenCapture)
- **Kısayollar:** Bölgesel (`Ctrl + PrintScreen`), Tam Ekran (`PrintScreen`), Aktif Pencere (`Alt + PrintScreen`), OCR Metin Tanıma (`Shift + PrintScreen`).
- **Dahili Görsel Düzenleyici:** Çizim, şekil, kırpma, yakınlaştırma, panoya kopyalama ve kaydetme.
- **Ekran Pini (Sabitle):** Yakalanan görseli her zaman üstte, sürüklenebilir ve fare tekerleğiyle ölçeklenebilir referans penceresi olarak sabitleme.

### 3. 📊 Sistem İzleyici (SystemMonitor)
- Görev çubuğunda canlı **CPU / RAM / Swap / Ağ Hızı / Ping / CPU & GPU Sıcaklığı** widget'ı.
- Özelleştirilebilir CPU kullanım (`%80+`–`%95+`) ve sıcaklık (`75°C+`–`95°C+`) uyarı eşikleri + bildirim gecikmesi (cooldown).
- Tam ekran oyun/video ve kilit ekranında otomatik gizlenme.

### 4. 🔋 Kablosuz Pil İzleyici (BatteryMonitor)
- Bluetooth, BLE GATT ve 2.4GHz kablosuz fare, klavye, kulaklık ve gamepad'ler (Logitech, Razer, Corsair, SteelSeries, HyperX, Xbox, PlayStation vb.) için görev çubuğu pil widget'ı ve düşük/tam pil bildirimleri.

### 5. 🪟 Pencere Yöneticisi (WindowManager)
- **Alt + Sol Tık:** Pencereyi kenarlarından tutmadan en yakın köşeden boyutlandırma.
- **Alt + Fare Tekerleği:** Pencere saydamlığını (opaklık) ayarlama.
- **Alt + Orta Tık:** Pencereyi her zaman üstte sabitleme.
- **İstisnalar & Pencere Bul:** Seçilen process (`.exe`) ve pencerelerde (`Başlık|Sınıf`) devre dışı bırakma.

### 🛡️ Genel Özellikler
- **Modern WPF Toast Bildirimleri:** Tıklanabilir, uygulama ikonlu, sesli (açılıp kapatılabilir) bildirimler.
- **Uzak Masaüstü (RDP) & Tam Ekran Koruması:** Tam ekran oyun/film izlerken veya RDP oturumundayken widget/modül/bildirimleri otomatik devre dışı bırakma.

---

## 📥 Kurulum / İndirme

Kurulum gerektirmez — tek dosya taşınabilir `.exe` olarak çalışır:
1. [Releases](../../releases) sayfasından güncel `AsiLiKo-*-win-x64.exe` dosyasını indirin.
2. İndirdiğiniz `.exe` dosyasını çalıştırın (sistem tepsisinde çalışır).

---

## 🛠️ Kaynak Koddan Derleme

Gereksinimler: **.NET 9 SDK** (Windows)

```powershell
# Projeyi derle
dotnet build AsiLiKo.sln

# Tek dosya taşınabilir .exe oluştur (dist\portable\AsiLiKo.exe)
powershell -ExecutionPolicy Bypass -File publish.ps1
```

GitHub Actions (`.github/workflows/release.yml`), `v*.*.*` biçiminde bir tag pushlandığında otomatik olarak tek dosya `AsiLiKo-{VERSION}-win-x64.exe` üretip **GitHub Release** olarak yayınlar.
