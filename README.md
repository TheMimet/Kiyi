# Kıyı

Windows 10 (2004+) ve 11 için çentik, görev çubuğu, Başlat paneli ve bildirim özelleştirme uygulaması. PixelPerch ve Aya Notch'tan esinlenildi, kodları kullanılmadı.

## Kullanım
Klasörü istediğin yere çıkar ve içindeki `Kiyi.exe` dosyasını çalıştır (dosyalar bir arada kalmalı). İlk açılışta ayarlar gelir. Çentik açık, Kıyı çubuğu kapalı başlar.

| Kısayol | İş |
|---|---|
| Alt+Space | Başlat ve arama |
| Ctrl+Shift+Space | Çentiği aç/kapat |

Windows görev çubuğu bir nedenle gizli kalırsa: `Kiyi.exe --geri-al`

## Derleme
.NET 10 SDK gerekir.

    dotnet publish Kiyi.csproj -c Release -o publish
    cd tests && dotnet run

`Kiyi.exe --demo` örnek içerikle açar, `--demo --cek KLASÖR` ekran görüntüleri üretir.

## Kodun düzeni
- `App.cs`: açılış, ayarların uygulanması, kısayollar, tepsi simgesi, çıkış
- `Shell.cs`: pencere izleme, Windows görev çubuğunu gizleme/geri getirme, bildirim baloncuğunu taşıma
- `NoticeDb.cs`, `Notifications.cs`: Windows bildirimlerini salt okunur okuma
- `Media.cs`, `SystemServices.cs`, `Apps.cs`: müzik, ses, pil, ağ, uygulama listesi, simgeler
- `IslandWindow.cs`, `IslandPages.cs`, `DockWindow.cs`, `StartWindow.cs`, `SettingsWindow.cs`: arayüz
- `Feeds.cs`, `Online.cs`: hava durumu, şarkı sözü, duvar kağıdından renk
- `Planner.cs`, `Calendar.cs`: .ics okuma, hatırlatıcılar
- `Monitor.cs`, `FileSearch.cs`, `Tray.cs`, `Glass.cs`, `Widgets.cs`, `Updater.cs`: sistem ölçümü, dosya arama, tepsi, bulanık cam, masaüstü araçları, sürüm geçişi
- `Keyboard.cs`, `Hardware.cs`: Windows tuşu; Bluetooth, Wi-Fi, parlaklık ve olay baloncukları
- `Logic.cs`, `Settings.cs`: Windows'a bağlı olmayan, testli kısım

## Veriler
Her şey `%LOCALAPPDATA%\Kiyi` klasöründe. Pano geçmişi yalnızca bellekte. İnternete şu durumlarda çıkılır: "web'de ara" seçilince, duvar kağıdı seçkisi kullanılınca (Wallhaven, Bing), hava durumu için şehir seçilince (Open-Meteo) ve şarkı sözü açılınca (LRCLIB; şarkının adı ve sanatçısı gönderilir). Son ikisi kapalı başlar.

Yeni sürüm, çalışan klasörün yanına `Kiyi-X.Y.Z` adıyla kopyalanır; kopyalama bitince içine boş bir `hazir` dosyası konur. Kıyı bunu bir dakika içinde görür ve Ayarlar > Genel'de geçiş düğmesi gösterir. `Kiyi.exe --gec` açılıştan 3 saniye sonra kendiliğinden geçer.

Sistem tepsisi: [ManagedShell](https://github.com/cairoshell/ManagedShell), Apache 2.0. Simgeler: [Lucide](https://lucide.dev), ISC lisansı.

`Kiyi.exe --tani KLASÖR` bilgisayarda kendini sınayıp `rapor.txt` yazar; `--tani KLASÖR --dayan DAKİKA` rastgele işlemlerle uzun süre zorlar.

Duvar kağıtları Wallhaven (yalnızca SFW) ve Bing günün fotoğrafından gelir. Kategoriler ve sorgular `src/WallpaperFeeds.cs` içindedir.
