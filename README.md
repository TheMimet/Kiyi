<div align="center">

# Kıyı

**Windows'un kenarlarını kendine göre düzenle.**

Ekranın üstünde canlı bir çentik, altında yeni bir görev çubuğu, hızlı bir Başlat paneli ve kendiliğinden değişen duvar kağıtları.

[**Son sürümü indir**](https://github.com/TheMimet/Kiyi/releases/latest) · Windows 10 (2004+) ve 11, 64 bit · Hesap istemez, veri toplamaz

![Kıyı'nın masaüstündeki görünümü](docs/masaustu.jpg)

</div>

## Çentik

Boşken saati gösterir, müzik çalınca parçaya dönüşür, bildirim gelince büyüyüp haber verir. İmleci üstüne götürünce açılır.

| Takvim ve hatırlatıcılar | Hava durumu |
|---|---|
| ![Takvim sayfası](docs/centik-takvim.jpg) | ![Hava durumu sayfası](docs/centik-hava.jpg) |
| "Yarın 9:30 diş hekimi" yazman yeter. Google, Outlook ve iCloud takvimlerini .ics adresiyle okur. | Şehrini seç; saatlik ve altı günlük tahmin gelsin. |

| Bildirimler | Hızlı denetimler |
|---|---|
| ![Bildirimler sayfası](docs/centik-bildirim.jpg) | ![Denetimler sayfası](docs/centik-kontrol.jpg) |
| Windows bildirimleri tek listede. Bir uygulamayı oradan susturabilirsin. | Bluetooth, koyu mod, mikrofon, parlaklık ve uygulama başına ses. |

| Sistem | Zamanlayıcı |
|---|---|
| ![Sistem sayfası](docs/centik-sistem.jpg) | ![Zamanlayıcı sayfası](docs/centik-sayac.jpg) |
| İşlemci, bellek, ekran kartı, disk ve ağ, son dakikanın grafiğiyle. | Odaklanma ve mola süreleri; kalan süre kapalı çentikte de görünür. |

| Notlar ve yapılacaklar | Pano geçmişi |
|---|---|
| ![Notlar sayfası](docs/centik-notlar.jpg) | ![Pano sayfası](docs/centik-pano.jpg) |
| Aklına geleni yaz, kendiliğinden kaydedilir. | Son kopyaladıkların. Yalnızca bellekte tutulur, diske yazılmaz. |

Müzik sayfasında parçayı denetleyip eşzamanlı sözleri izleyebilir, dosya rafına bıraktığın dosyaları başka bir uygulamaya sürükleyebilirsin.

## Görev çubuğu

![Yüzen ve ekran boyu görev çubuğu](docs/cubuk.jpg)

- Dört kenardan birine koy; yüzen ya da ekran boyu kullan
- Üstüne gelince pencerelerin canlı önizlemesini gör
- Okunmamış sayıları, sistem tepsisi, birden çok ekran
- Otomatik gizleme; oyun ve videoda kendiliğinden kaybolma

Windows'un kendi çubuğu değiştirilmez, yalnızca gizlenir. Kıyı kapanınca, çökse bile, geri gelir.

## Başlat

![Başlat paneli](docs/baslat.jpg)

<kbd>Alt</kbd> + <kbd>Space</kbd> ile açılır. Uygulama ve dosya arar, `12*3` gibi işlemleri hesaplar. İstersen Windows tuşuna da bağlanır.

## Duvar kağıdı

![Duvar kağıdı seçkisi](docs/duvar-kagidi.jpg)

Şehir manzarasından uzaya 15 hazır kategori. 15 dakikada bir, saatte bir ya da her gün kendiliğinden değişir; çoğunun hangi kategoriden geleceğini sen seçersin. Çubuğun ve çentiğin renkleri duvar kağıdına uyabilir.

## Masaüstü araçları

![Saat, hava, müzik ve not araçları](docs/araclar.jpg)

Saat, hava, müzik ve not. Pencerelerinin altında durur, istediğin yere sürüklenir.

## Temalar

![Altı farklı tema](docs/temalar.jpg)

Yedi hazır tema var. Renkleri, saydamlığı, köşeleri, yazı tipini ve boyutları ayrı ayrı da değiştirebilirsin.

## Kurulum

1. [Son sürümü](https://github.com/TheMimet/Kiyi/releases/latest) indir ve klasörü kalıcı bir yere çıkar. Dosyalar bir arada kalmalı.
2. `Kiyi.exe` dosyasını çalıştır. Uygulama imzalı olmadığı için Windows uyarı gösterebilir.
3. İlk açılışta ayarlar gelir. Çentik açık, görev çubuğu kapalı başlar; istediklerini oradan aç.

| Ne için | Nasıl |
|---|---|
| Başlat ve arama | <kbd>Alt</kbd> + <kbd>Space</kbd> |
| Çentiği aç ya da kapat | <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>Space</kbd> |
| Windows'un Başlat menüsüne ekle | `Kiyi.exe --kur` |
| Windows çubuğu gizli kaldıysa | `Kiyi.exe --geri-al` |
| Kaldır | Kıyı'dan çık, `Kiyi.exe --kaldir` çalıştır, klasörü sil |

## Gizlilik

Ayarların ve notların bilgisayarında, `%LOCALAPPDATA%\Kiyi` klasöründe kalır. Kıyı internete yalnızca kullandığın özellikler için çıkar:

| Özellik | Bağlandığı yer |
|---|---|
| Duvar kağıdı | Wallhaven (yalnızca herkese uygun içerik), Bing |
| Hava durumu (şehir seçersen) | Open-Meteo |
| Şarkı sözü (açarsan) | LRCLIB; parça ve sanatçı adı gönderilir |
| Takvim (eklersen) | Verdiğin .ics adresi |
| Web'de ara (seçersen) | Varsayılan tarayıcın |

Windows tuşu seçeneği açıksa Kıyı klavyeyi dinler, ama yalnızca Windows tuşuna ve onunla basılan rakamlara bakar; hiçbir tuşu kaydetmez.

## Geliştirme

C#, .NET 10 ve WPF. Derlemek için .NET 10 SDK gerekir:

```
dotnet publish Kiyi.csproj -c Release -o publish
cd tests && dotnet run
```

<details>
<summary>Kodun düzeni ve tanılama</summary>

- `App.cs`: açılış, ayarların uygulanması, kısayollar, çıkış
- `Shell.cs`: pencere izleme, Windows çubuğunu gizleme ve geri getirme, bildirim baloncuğunu taşıma
- `NoticeDb.cs`, `Notifications.cs`: Windows bildirimlerini salt okunur okuma
- `Media.cs`, `SystemServices.cs`, `Hardware.cs`, `Apps.cs`: müzik, ses, pil, ağ, Bluetooth, uygulama listesi
- `IslandWindow.cs`, `IslandPages.cs`, `DockWindow.cs`, `StartWindow.cs`, `SettingsWindow.cs`, `Widgets.cs`: arayüz
- `Feeds.cs`, `Online.cs`, `WallpaperFeeds.cs`, `Wallpapers.cs`: hava, söz, duvar kağıdı
- `Planner.cs`, `Calendar.cs`: .ics okuma, hatırlatıcılar
- `Monitor.cs`, `FileSearch.cs`, `Tray.cs`, `Glass.cs`, `Keyboard.cs`: sistem ölçümü, dosya arama, tepsi, bulanık cam, Windows tuşu
- `Updater.cs`: yanındaki `Kiyi-X.Y.Z` klasörüne konan yeni sürüme geçiş (`hazir` dosyası kopyalamanın bittiğini gösterir)
- `Logic.cs`, `Settings.cs`: Windows'a bağlı olmayan, testli kısım

`Kiyi.exe --tani KLASÖR` bilgisayarda kendini sınar ve `rapor.txt` yazar; `--dayan DAKİKA` eklenirse uzun süre zorlar. `--demo` örnek içerikle açar, `--demo --cek KLASÖR` ekran görüntüleri üretir.

</details>

## Teşekkür

[PixelPerch](https://github.com/Rover1218/PixelPerch) ve [Aya Notch](https://ayasa.id/notch/)'tan esinlenildi; kodları kullanılmadı. Simgeler [Lucide](https://lucide.dev) (ISC), sistem tepsisi [ManagedShell](https://github.com/cairoshell/ManagedShell) (Apache 2.0), hava verisi [Open-Meteo](https://open-meteo.com) (CC BY 4.0). Bileşenlerin lisansları [assets/LISANSLAR.txt](assets/LISANSLAR.txt) dosyasında.

Bu sayfadaki görüntüler Kıyı'nın kendi ekranlarından, örnek içerikle hazırlandı; masaüstü sahneleri birleştirilmiş, şehir çizimleri bu sayfa için yapılmıştır.
