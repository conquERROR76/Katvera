<div align="center">

<img src="docs/images/banner.svg" alt="Katvera Banner" width="100%" />

# Katvera.

**Windows Uygulamaları için Bağımsız Profil ve Tekrar Kullanılabilir Sandbox Yöneticisi**
<br />
*Independent Profile & Reusable Windows Sandbox Manager for Windows 11*

[![Release](https://img.shields.io/badge/Release-v0.0.2-FFDD00?style=for-the-badge&labelColor=0D0D0F)](https://github.com/conquERROR76/Katvera/releases/tag/v0.0.2)
[![bykyo](https://img.shields.io/badge/bykyo-Brand%20Theme-18181D?style=for-the-badge&labelColor=0D0D0F)](UI_DESIGN_GUIDE.md)
[![Language](https://img.shields.io/badge/Language-12%20Dil%20(TR%20%7C%20EN%20%7C%20ES%20%7C%20FR%20%7C%20ZH%20%7C%20HI...)-FFDD00?style=for-the-badge&labelColor=0D0D0F)](#özellikler)
[![License](https://img.shields.io/badge/License-GPL--3.0-18181D?style=for-the-badge&labelColor=0D0D0F)](LICENSE)

[![Windows](https://img.shields.io/badge/Windows-11%20WPF-18181D?style=for-the-badge&logo=windows&logoColor=FFDD00&labelColor=0D0D0F)](#kurulum-ve-derleme)
[![.NET 10](https://img.shields.io/badge/.NET-10%20Desktop-18181D?style=for-the-badge&logo=dotnet&logoColor=FFDD00&labelColor=0D0D0F)](#mimari)
[![Windows Sandbox](https://img.shields.io/badge/Sandbox-WSB%20Templates-18181D?style=for-the-badge&logo=microsoft&logoColor=FFDD00&labelColor=0D0D0F)](docs/sablon-bicimi.md)

[![Buy Me a Coffee](https://img.shields.io/badge/Buy%20Me%20a%20Coffee-Destek%20Ol%20%2F%20Support-FFDD00?style=for-the-badge&logo=buy-me-a-coffee&logoColor=FFDD00&labelColor=18181D)](https://buymeacoffee.com/bykyo)
[![Öneri / Geri Bildirim](https://img.shields.io/badge/GitHub-%C3%96neri%20%2F%20Feedback-0D0D0F?style=for-the-badge&logo=github&logoColor=FFDD00&labelColor=18181D)](https://github.com/conquERROR76/Katvera/issues)

[Özellikler](#özellikler) · [Ekran Görüntüleri](#ekran-görüntüleri) · [Mimari](#mimari) · [Kurulum ve Derleme](#kurulum-ve-derleme) · [Yol Haritası](ROADMAP.md)

</div>

---

## Özellikler

| Modül | Açıklama ve v0.0.2 Durumu |
|---|---|
| **Hafif Klon Profilleri** | Destekleyen uygulamaları ayrı veri klasörüyle yan yana açar; renkli rozet ve özel profil adıyla ayırır. Güvenlik sınırı sağlamaz. Silinen profil verileri kalıcı silinmez, **Geri Dönüşüm Kutusu**'na taşınır. |
| **Tam Sandbox (Windows Sandbox)** | Seçilen şablondan `.wsb` yapılandırması ve başlangıç kurulum betiği üretir. Ağ, pano, kamera, mikrofon, sanal GPU, bellek sınırı ve ortak klasör kurallarını denetler. Kapatıldığında ortam sıfırlanır. |
| **Hazır Uygulamalar** | Chrome, Firefox, WhatsApp Web, Telegram, VLC, K-Lite, LibreOffice, PDF-XChange Editor, Notepad++, IrfanView, 7-Zip, .NET Desktop 10, Visual C++ ve Sysinternals araçları her sandbox'ta kurulum beklemeden gelir. Kurulum sırasında gizli bir sandbox'ta bir kez hazırlanır, ana sisteme kurulmaz. Yaklaşık 1,3 GB indirme ve 4 GB disk ister. |
| **Sandbox Modları** | **Tam izole** (ağ, pano ve paylaşım kapalı), **Normal** ve **Klasör paylaşımlı**. Mod, bellek ve "Katvera uygulamalarıyla mı, bomboş mu" seçimi her açılışta sorulur veya ayarlardan sabitlenir. Dosya uzantıları görünür, klavye ana sistemdekiyle aynıdır, çift tıklanan dosya doğru uygulamada açılır. |
| **Kalıcı Sandbox Klonu** | Uygulama sandbox'ta çalışır, ayarları ve dosyaları kapanınca silinmez. |
| **Çıktılar Klasörü** | İsteğe bağlıdır. Sandbox masaüstündeki bu klasöre kaydedilenler kapanınca `Belgeler\Katvera` altında kalır. |
| **Sağ Tık Menüsü** | *Katvera ortamında aç* dosyanın, arşivin veya klasörün kopyasını sandbox'ta açar, `.exe` ise kendiliğinden başlatır. *Katvera ile klonla* bir uygulama, kısayol veya klasörden klon oluşturur. Windows 11'de *Daha fazla seçenek göster* altındadır. |
| **Kalıcı Sanal Makine (Hyper-V)** | Kapatınca her şeyi koruyan ayrı Windows. Anlık görüntü alır ve geri döner. Windows kurulum dosyası, lisans ve her işlemde yönetici onayı gerekir. |
| **Gruplar ve Hızlı Açma** | Gruptaki profilleri tek tıkla açar. Bildirim alanı simgesi ve `Ctrl+Alt+K` hızlı açma menüsünü gösterir. |
| **Yedek ve Klon Kısayolu** | Profili AES-256 ile şifreli tek dosyaya yedekler. Masaüstü kısayolu uygulamanın kendi simgesini, sol alt köşesinde küçük Katvera logosuyla gösterir. |
| **Ortam Tasarımcısı** | Yerleşik modları ve kullanıcı şablonlarını düzenleme, doğrulama, önizlemeli içe/dışa aktarma ve varsayılan şablon belirleme. |
| **Yerel Uyumluluk Kaydı** | Yeni klon sihirbazında uygulama için uygun yöntemi, gerekçeyi ve bilinen kısıtları yerel uyumluluk kayıtlarından gösterir. Kullanıcı tam sandbox seçtiğinde daha düşük izolasyona sessizce geçilmez. |
| **Çevrimdışı Yardım & Sorun Giderme** | Tamamen uygulamanın içine gömülü, internetsiz, arama çubuklu ve kategori filtreli 24 maddelik kapsamlı rehber. Hem Katvera hem de Windows (BIOS/VT-x, Hyper-V, Sandbox hata kodları, ağ/VPN, DPAPI, SmartScreen, sağ tık menüsü vb.) sorunları için sonuçlar, olası nedenler, birden fazla çözüm yolu ve tek tıkla kopyalanabilir komutlar içerir. |
| **12 Dil & bykyo Teması** | Türkçe (varsayılan), İngilizce, Arapça (sağdan sola), Rusça, Almanca, Slovence, İspanyolca, Çince (Basitleştirilmiş), Portekizce, Brezilya Portekizcesi, Fransızca ve Hintçe. Arayüz, çekirdek iletileri ve yardım rehberi yeniden başlatmadan anında değişir. `#0D0D0F` zemin ve `#FFDD00` vurguyla tutarlı koyu arayüz. |

### v0.0.2 Sürüm Notları

- **Yenilikler:** Tamamen çevrimdışı, arama çubuklu, kategori filtreli ve tek tıkla komut kopyalamalı **Yardım ve Sorun Giderme** sekmesi (24 kapsamlı uygulama + Windows sorunu, her biri için çoklu çözüm) eklendi. **7 yeni dil** (Slovence, İspanyolca, Çince, Portekizce, Brezilya Portekizcesi, Fransızca, Hintçe) arayüz, çekirdek mesajları, kurulum sihirbazı ve yardım rehberi dahil toplam **12 dil** olarak eksiksiz entegre edildi.
- **Doğrulananlar:** 187 birim testi geçiyor (12 dilin tüm XAML anahtarları, yer tutucuları, çekirdek JSON çevirileri ve 24 maddelik yardım rehberi testlerle doğrulandı). Gerçek Windows Sandbox'ta denendi: hazır uygulamalar ve dosya türü eşleşmeleri, imzasız bir `.exe`'nin sağ tık komutuyla kendiliğinden açılması, klasör açma, iki oturum arasında kayıt defteri, belge ve Firefox profilini koruyan kalıcı klon, Store'dan kurulan Electron tabanlı bir uygulamanın hafif klonu. Kurulum paketi sandbox'ta kuruldu, sağ tık menüsünü yazdı, kısayoldan klon oluşturdu ve kaldırılınca kendi kayıtlarını sildi.
- **Henüz doğrulanmayanlar:** Kalıcı sanal makine gerçek bir Windows kurulum dosyasıyla denenmedi. Uyumluluk kaydındaki uygulamalarda iki hesapla oturum ayrımı ölçülmedi. Brave, Opera ve Obsidian hiç denenmedi. Yeni eklenen diller ana dili konuşan biri tarafından henüz okunmadı.
- **Bilinen kısıtlar:** Windows aynı anda tek sandbox açılmasına izin verir. Oturumunu Windows'un şifreleme anahtarıyla (DPAPI) saklayan uygulamalar kalıcı sandbox klonunda her açılışta yeniden giriş ister, çünkü sandbox kullanıcısının anahtarı her seferinde değişir. Bu yüzden Electron ve Chromium uygulamalarında hafif klon önerilir. Tarayıcıdan geri dönerek giriş yapan uygulamalar klon yerine asıl uygulamaya dönebilir. Program açılan veya kurulum yapılan sandbox'larda içerideki Akıllı Uygulama Denetimi kapatılır, ana sistemdeki ayar değişmez. Antigravity oturumları profil klasörünün dışında tutulduğu için hafif klon hesapları ayırmaz. Tarayıcı yedekleri başka bilgisayarda yeniden giriş isteyebilir. Kurulum dosyası imzasızdır. İsteğe bağlı yapay zekâ önerisi bu sürümde yoktur.

---

## Ekran Görüntüleri

> Tüm ekran görüntüleri gerçek çalışan **Katvera v0.0.2** Windows masaüstü uygulamasından alınmıştır.

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/images/screen-help.png" alt="Katvera Çevrimdışı Yardım ve Sorun Giderme (TR)" width="100%" /><br />
      <sub><b>Yardım ve Sorun Giderme (TR)</b> — İnternetsiz, arama çubuklu ve çoklu çözümlü rehber</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/images/screen-help-zh.png" alt="Katvera Çevrimdışı Yardım (Çince)" width="100%" /><br />
      <sub><b>12 Dil Desteği (简体中文)</b> — Arayüz ve yardım rehberi yeniden başlatmadan değişir</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/images/screen-clones.png" alt="Katvera Klonlar Ekranı" width="100%" /><br />
      <sub><b>Klonlar</b> — Hafif klon ve tam sandbox profillerini tek ekrandan yönetme</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/images/screen-designer.png" alt="Katvera Ortam Tasarımcısı (TR)" width="100%" /><br />
      <sub><b>Ortam Tasarımcısı (TR)</b> — Tekrar kullanılabilir Windows Sandbox şablonları</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/images/screen-designer-en.png" alt="Katvera Environment Designer (EN)" width="100%" /><br />
      <sub><b>Environment Designer (EN)</b> — Yeniden başlatmadan anında İngilizce arayüz</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/images/screen-about.png" alt="Katvera Hakkında Ekranı" width="100%" /><br />
      <sub><b>Hakkında</b> — Sürüm bilgisi, Buy Me a Coffee ve GitHub Issues bağlantıları</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/images/screen-sandbox.png" alt="Katvera Sandbox Penceresi" width="100%" /><br />
      <sub><b>Sandbox aç</b> — Mod, bellek ve uygulama seçimi</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/images/screen-clone.png" alt="Katvera Klonlama Penceresi" width="100%" /><br />
      <sub><b>Sağ tıkla klonla</b> — Yöntem, ad ve masaüstü kısayolu</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/images/screen-clones-ar.png" alt="Katvera Arapça Arayüz" width="100%" /><br />
      <sub><b>Arapça</b> — Sağdan sola düzen</sub>
    </td>
  </tr>
</table>

---

## Mimari

```mermaid
flowchart LR
    subgraph UI["Masaüstü Arayüzü (app/)"]
        WPF["WPF + MVVM (12 Dil)<br/>Klonlar · Yeni Klon · Tasarımcı · Ayarlar · Yardım"]
    end

    subgraph CORE["Çekirdek Servisler (core/)"]
        PROF["ProfileStore & ProfileLauncher<br/>Ayrı Profil Klasörü · Geri Dönüşüm Kutusu"]
        ADV["MethodAdvisor & CompatibilityCatalog<br/>Yerel Uyumluluk Kaydı & Yöntem Önerisi"]
        SBX["TemplateStore & SandboxService<br/>Şablon Doğrulama · .wsb & Kurulum Betiği"]
    end

    subgraph DATA["Yerel Veri & Şablonlar"]
        TPL["templates/<br/>minimal-windows · normal · paylasimli · gelistirici"]
        CMP["compatibility/<br/>Uyumluluk Kayıtları (JSON)"]
        USR[("%LOCALAPPDATA%\\Katvera<br/>Profiller · Ayarlar · Kullanıcı Şablonları")]
    end

    subgraph WIN["Windows Çalışma Ortamı"]
        APPPROC["Bağımsız Uygulama Süreci<br/>(--user-data-dir / profil argümanları)"]
        WSB["Windows Sandbox (.wsb)<br/>İzole Geçici Windows Ortamı"]
    end

    WPF --> PROF
    WPF --> ADV
    WPF --> SBX
    ADV --> CMP
    SBX --> TPL
    PROF --> USR
    SBX --> USR
    PROF --> APPPROC
    SBX --> WSB
```

### Katman Özeti

- **Masaüstü Arayüzü (`app/`):** .NET 10 WPF + MVVM mimarisi, 12 dil için `Strings.<dil>.xaml` sözlükleri, çekirdek iletileri için `translations/`, çevrimdışı sorun giderme rehberi için `help/` ve bykyo koyu tema kaynakları (`Resources/Theme.xaml`).
- **Profil Yönetimi (`core/profiles/`):** Profil kayıt deposu, çalışan profil algılama, ayrı veri diziniyle başlatma ve silinen profil verilerini Geri Dönüşüm Kutusu'na güvenli taşıma.
- **Uyumluluk ve Öneri (`core/compatibility/`, `core/isolation/`, `compatibility/`):** Uygulama çalıştırılabilir dosyalarını yerel uyumluluk kayıtlarıyla eşleştirme, paylaşılan oturum uyarıları ve yöntem önerisi.
- **Sandbox ve Şablon Motoru (`core/sandbox/`, `core/templates/`, `templates/`):** Şablon doğrulama, sistem klasörü paylaşım koruması, `.wsb` üretimi ve sandbox içi başlangıç kurulum betiği oluşturma.
- **Doğrulama (`tests/`):** Profil başlatma, uyumluluk/öneri, şablon saklama, sandbox doğrulama, çevrimdışı yardım rehberi, 12 dil çeviri tutarlılığı ve Geri Dönüşüm Kutusu davranışlarını kapsayan 187 birim testi.

---

## Kurulum ve Derleme

**Gereksinimler:** Windows 11 (Tam sandbox için **Windows Korumalı Alanı / Windows Sandbox** özelliği açık olmalıdır) ve **.NET SDK 10** veya üzeri.

```powershell
# Uygulamayı kaynaktan çalıştır
dotnet run --project app

# Kurulum dosyasını üret (Inno Setup 6 gerekir)
powershell -ExecutionPolicy Bypass -File installer\build.ps1

# Tüm birim testlerini çalıştır (187 test)
dotnet test tests

# Geri Dönüşüm Kutusu testini atlayarak çalıştır
dotnet test tests --filter "Category!=RecycleBin"
```

> Testler `Cursor.exe` adlı zararsız bir yardımcı program başlatıp kapatır ve Geri Dönüşüm Kutusu'na küçük bir deneme klasörü taşır.

---

## Dokümanlar

- [PROJECT_SPEC.md](PROJECT_SPEC.md) — Ürün kapsamı ve çalışma yöntemleri
- [UI_DESIGN_GUIDE.md](UI_DESIGN_GUIDE.md) — Arayüz ve bykyo tema ilkeleri
- [ROADMAP.md](ROADMAP.md) — Sonraki doğrulama ve geliştirme adımları
- [docs/sablon-bicimi.md](docs/sablon-bicimi.md) — Ortam şablonu JSON biçimi

---

<div align="center">

**Katvera** — **bykyo** tarafından geliştirildi.

[![Buy Me a Coffee](https://img.shields.io/badge/Buy%20Me%20a%20Coffee-bykyo-FFDD00?style=for-the-badge&logo=buy-me-a-coffee&logoColor=FFDD00&labelColor=0D0D0F)](https://buymeacoffee.com/bykyo)

</div>

---

## Marka ve Logo Hakları

**`Katvera`** ve **`bykyo.`** marka adları, logoları, resmi uygulama ikonları ve görsel kimlik varlıkları yazılım lisanslarından bağımsızdır ve tüm hakları saklıdır (bykyo.). Değiştirilmiş dağıtımlarda resmi marka varlıkları kullanılmamalıdır. Ayrıntılar için [BRAND_NOTICE.md](BRAND_NOTICE.md) ve [TRADEMARKS.md](TRADEMARKS.md) dosyalarına bakın.


---

## Sorumluluk Reddi / Disclaimer

> [!WARNING]
> **TR — Sorumluluk Reddi:** Bu yazılım [MIT Lisansı](LICENSE) kapsamında **"OLDUĞU GİBİ" (AS IS)**, açık veya zımni herhangi bir garanti verilmeksizin sunulur. Kurulum, yapılandırma ve kullanım tamamen kullanıcının kendi sorumluluğundadır; geliştirici olası donanım/yazılım sorunları, sistem değişiklikleri, veri kaybı veya diğer zararlardan sorumlu tutulamaz.
>
> **EN — Disclaimer:** This software is provided **"AS IS"**, without warranty of any kind, express or implied, under the [MIT License](LICENSE). Use at your own risk; the author assumes no liability for any hardware/software issues, system changes, data loss, or damages arising from its use.
