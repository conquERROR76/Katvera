<div align="center">

<img src="docs/images/banner.svg" alt="Katvera Banner" width="100%" />

# Katvera.

**Windows Uygulamaları için Bağımsız Profil ve Tekrar Kullanılabilir Sandbox Yöneticisi**
<br />
*Independent Profile & Reusable Windows Sandbox Manager for Windows 11*

[![Release](https://img.shields.io/badge/Release-v0.1.0-FFDD00?style=for-the-badge&labelColor=0D0D0F)](https://github.com/conquERROR76/Katvera)
[![bykyo](https://img.shields.io/badge/bykyo-Brand%20Theme-18181D?style=for-the-badge&labelColor=0D0D0F)](UI_DESIGN_GUIDE.md)
[![Language](https://img.shields.io/badge/Language-TR%20%7C%20EN-FFDD00?style=for-the-badge&labelColor=0D0D0F)](#özellikler)
[![License](https://img.shields.io/badge/License-Private-18181D?style=for-the-badge&labelColor=0D0D0F)](PROJECT_SPEC.md)

[![Windows](https://img.shields.io/badge/Windows-11%20WPF-18181D?style=for-the-badge&logo=windows&logoColor=FFDD00&labelColor=0D0D0F)](#kurulum-ve-derleme)
[![.NET 10](https://img.shields.io/badge/.NET-10%20Desktop-18181D?style=for-the-badge&logo=dotnet&logoColor=FFDD00&labelColor=0D0D0F)](#mimari)
[![Windows Sandbox](https://img.shields.io/badge/Sandbox-WSB%20Templates-18181D?style=for-the-badge&logo=microsoft&logoColor=FFDD00&labelColor=0D0D0F)](docs/sablon-bicimi.md)

[![Buy Me a Coffee](https://img.shields.io/badge/Buy%20Me%20a%20Coffee-Destek%20Ol%20%2F%20Support-FFDD00?style=for-the-badge&logo=buy-me-a-coffee&logoColor=FFDD00&labelColor=18181D)](https://buymeacoffee.com/bykyo)
[![Öneri / Geri Bildirim](https://img.shields.io/badge/GitHub-%C3%96neri%20%2F%20Feedback-0D0D0F?style=for-the-badge&logo=github&logoColor=FFDD00&labelColor=18181D)](https://github.com/conquERROR76/Katvera/issues)

[Özellikler](#özellikler) · [Ekran Görüntüleri](#ekran-görüntüleri) · [Mimari](#mimari) · [Kurulum ve Derleme](#kurulum-ve-derleme) · [Yol Haritası](ROADMAP.md)

</div>

---

## Özellikler

| Modül | Açıklama ve v0.1.0 Durumu |
|---|---|
| **Hafif Klon Profilleri** | Destekleyen uygulamaları ayrı veri klasörüyle yan yana açar; renkli rozet ve özel profil adıyla ayırır. Güvenlik sınırı sağlamaz. Silinen profil verileri kalıcı silinmez, **Geri Dönüşüm Kutusu**'na taşınır. |
| **Tam Sandbox (Windows Sandbox)** | Seçilen şablondan `.wsb` yapılandırması ve başlangıç kurulum betiği üretir. Ağ, pano, kamera, mikrofon, sanal GPU, bellek sınırı ve ortak klasör kurallarını denetler. Kapatıldığında ortam sıfırlanır. |
| **Ortam Tasarımcısı** | Yerleşik (**Minimal Windows**, **Geliştirici Ortamı**) ve kullanıcı şablonlarını düzenleme, doğrulama, önizlemeli içe/dışa aktarma ve varsayılan şablon belirleme. |
| **Yerel Uyumluluk Kaydı** | Yeni klon sihirbazında uygulama için uygun yöntemi, gerekçeyi ve bilinen kısıtları yerel uyumluluk kayıtlarından gösterir. Kullanıcı tam sandbox seçtiğinde daha düşük izolasyona sessizce geçilmez. |
| **Çift Dil (TR \| EN) & bykyo Teması** | Varsayılan Türkçe ve eksiksiz İngilizce dil desteği (yeniden başlatmadan anında geçiş). `#0D0D0F` zemin ve `#FFDD00` vurguyla tutarlı koyu arayüz. |

### v0.1.0 Geliştirme Sürümü Notları

- **Doğrulananlar:** 104 birim testi geçiyor; iki ayrı Microsoft Edge profili farklı veri klasörleriyle yan yana çalıştırıldı; profil silmede Geri Dönüşüm Kutusu'na taşıma doğrulandı.
- **Henüz doğrulanmayanlar:** Gerçek Windows Sandbox açılışı henüz canlı ortamda test edilmedi; uyumluluk kaydındaki uygulamalarda iki hesapla oturum ayrımı henüz ölçülmedi.
- **Bilinen kısıtlar:** Antigravity oturumları profil klasörünün dışında tutulduğu için hafif klon hesapları ayırmaz. **İzole klon** yöntemi (altyapısı henüz seçilmediği için) ve **isteğe bağlı yapay zekâ önerisi** bu sürümde kapalıdır.

---

## Ekran Görüntüleri

> Tüm ekran görüntüleri gerçek çalışan **Katvera v0.1.0** Windows masaüstü uygulamasından alınmıştır.

<table>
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
</table>

---

## Mimari

```mermaid
flowchart LR
    subgraph UI["Masaüstü Arayüzü (app/)"]
        WPF["WPF + MVVM (TR | EN)<br/>Klonlar · Yeni Klon · Tasarımcı · Ayarlar"]
    end

    subgraph CORE["Çekirdek Servisler (core/)"]
        PROF["ProfileStore & ProfileLauncher<br/>Ayrı Profil Klasörü · Geri Dönüşüm Kutusu"]
        ADV["MethodAdvisor & CompatibilityCatalog<br/>Yerel Uyumluluk Kaydı & Yöntem Önerisi"]
        SBX["TemplateStore & SandboxService<br/>Şablon Doğrulama · .wsb & Kurulum Betiği"]
    end

    subgraph DATA["Yerel Veri & Şablonlar"]
        TPL["templates/<br/>minimal-windows.json · gelistirici.json"]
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

- **Masaüstü Arayüzü (`app/`):** .NET 10 WPF + MVVM mimarisi, `Strings.tr.xaml` / `Strings.en.xaml` dinamik dil sözlükleri ve bykyo koyu tema kaynakları (`Resources/Theme.xaml`).
- **Profil Yönetimi (`core/profiles/`):** Profil kayıt deposu, çalışan profil algılama, ayrı veri diziniyle başlatma ve silinen profil verilerini Geri Dönüşüm Kutusu'na güvenli taşıma.
- **Uyumluluk ve Öneri (`core/compatibility/`, `core/isolation/`, `compatibility/`):** Uygulama çalıştırılabilir dosyalarını yerel uyumluluk kayıtlarıyla eşleştirme, paylaşılan oturum uyarıları ve yöntem önerisi.
- **Sandbox ve Şablon Motoru (`core/sandbox/`, `core/templates/`, `templates/`):** Şablon doğrulama, sistem klasörü paylaşım koruması, `.wsb` üretimi ve sandbox içi başlangıç kurulum betiği oluşturma.
- **Doğrulama (`tests/`):** Profil başlatma, uyumluluk/öneri, şablon saklama, sandbox doğrulama ve Geri Dönüşüm Kutusu davranışlarını kapsayan 104 birim testi.

---

## Kurulum ve Derleme

**Gereksinimler:** Windows 11 (Tam sandbox için **Windows Korumalı Alanı / Windows Sandbox** özelliği açık olmalıdır) ve **.NET SDK 10** veya üzeri.

```powershell
# Uygulamayı kaynaktan çalıştır
dotnet run --project app

# Tüm birim testlerini çalıştır (104 test)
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
