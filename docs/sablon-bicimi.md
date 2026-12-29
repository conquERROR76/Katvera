# Katvera Şablon Biçimi

Katvera ortam şablonları `templates/<id>.json` konumunda UTF-8 (BOM olmadan) JSON dosyaları olarak saklanır. Alan adları ve enum değerleri `camelCase` yazılır; bilinmeyen alanlar reddedilir.

> **Güvenlik uyarısı:** Şablon dosyalarına parola, erişim belirteci, API anahtarı veya oturum anahtarı eklemeyin. Şablonlar paylaşılabilir ve düz metin olarak saklanır.

## `EnvironmentTemplate` Alanları

| Alan | Tür | Varsayılan | Açıklama | Windows Sandbox |
| --- | --- | --- | --- | --- |
| `schemaVersion` | `int` | `1` | Şablon şema sürümü. | Meta veri |
| `id` | `string` | *(zorunlu)* | Dosya adıyla aynı benzersiz şablon kimliği. | Meta veri |
| `name` | `LocalizedText` | *(zorunlu)* | Arayüzde görünen ad (`{"tr": "...", "en": "..."}`). Diğer diller İngilizce metni gösterir. | Meta veri |
| `description` | `LocalizedText` | `{"tr": "", "en": ""}` | Şablonun kısa açıklaması. | Meta veri |
| `version` | `string` | `"1.0.0"` | Şablon sürüm etiketi. | Meta veri |
| `method` | `IsolationMethod` | `"windowsSandbox"` | Çalışma yöntemi: `"lightProfile"`, `"isolatedClone"` veya `"windowsSandbox"`. | Uygular (`"windowsSandbox"`) |
| `apps` | `TemplateApp[]` | `[]` | Ortamda sessiz çalıştırılacak kurulumlar (`name`, `installerPath`, `arguments`). | Uygular |
| `dependencies` | `string[]` | `[]` | Kurulacak çalışma zamanı bağımlılık kimlikleri. | Uygular (her başlangıçta önbellekten kurulur, dosyalar 30 günde bir yenilenir) |
| `windowsFeatures` | `string[]` | `[]` | İstenen isteğe bağlı Windows özellikleri. | **Uygulamaz** |
| `theme` | `AppTheme` | `"system"` | Ortam teması: `"system"`, `"dark"` veya `"light"`. | Uygular (ana sisteme dokunmaz) |
| `language` | `string \| null` | `null` | BCP-47 dil kodu (ör. `"tr-TR"`) veya değiştirilmemesi için `null`. | **Uygulamaz** (bu sürümde) |
| `memoryInMB` | `int \| null` | `null` | Bellek sınırı (MB). `null` ise ayarlardaki genel bellek kullanılır. | Uygular (`2048` altı `2048` MB'a yükseltilir) |
| `cpuCount` | `int \| null` | `null` | İstenen işlemci çekirdeği sayısı. | **Uygulamaz** |
| `networking` | `bool` | `false` | Ağ erişimini açar veya kapatır. | Uygular |
| `clipboard` | `bool` | `false` | Ana sistemle pano paylaşımını açar veya kapatır. | Uygular |
| `camera` | `bool` | `false` | Kamera erişimini açar veya kapatır. | Uygular |
| `microphone` | `bool` | `false` | Mikrofon erişimini açar veya kapatır. | Uygular |
| `virtualGpu` | `bool` | `false` | Sanal GPU paylaşımını (vGPU) açar veya kapatır. | Uygular |
| `sharedFolders` | `SharedFolder[]` | `[]` | Ortak klasörler (`hostPath`, `readOnly` varsayılan `true`). | Uygular |
| `persistent` | `bool` | `false` | Kapanışta oturum ve dosyaların korunması tercihi. | **Uygulamaz** (kapanışta sıfırlanır) |

### Windows Sandbox Notları
- `persistent` ve `cpuCount` Windows Sandbox tarafından desteklenmez. `windowsFeatures` ve `language` bu sürümde uygulanmaz. Katvera bunları sessizce yok saymak yerine kullanıcıya gerekçesiyle gösterir.
- `apps` için yükleyicinin bulunduğu klasörün tamamı salt okunur paylaşılır. Yükleyiciyi ayrı bir klasörde tutun.
- `dependencies` veya `apps` doluysa sandbox içindeki Akıllı Uygulama Denetimi o oturum için kapatılır ve ilerleme penceresi açılır. Ana sistem etkilenmez.
- `memoryInMB` için `2048` altındaki değerler Windows Sandbox başlatılırken otomatik olarak `2048` MB'a yükseltilir.

## Bilinen Bağımlılık Kimlikleri (`dependencies`)

| Kimlik | Açıklama |
| --- | --- |
| `dotnet-desktop-8` | .NET 8 Desktop Runtime |
| `dotnet-desktop-10` | .NET 10 Desktop Runtime |
| `webview2` | Microsoft Edge WebView2 Runtime |
| `vcredist-x64` | Microsoft Visual C++ Redistributable (x64) |
| `vcredist-x86` | Microsoft Visual C++ Redistributable (x86) |
| `app-chrome` | Google Chrome |
| `app-firefox` | Mozilla Firefox |
| `app-whatsapp` | WhatsApp Web, Edge uygulama penceresinde |
| `app-telegram` | Telegram Desktop |
| `app-vlc` | VLC |
| `app-klite` | K-Lite Codec Pack (MPC-HC) |
| `app-notepadpp` | Notepad++ |
| `app-irfanview` | IrfanView |
| `app-libreoffice` | LibreOffice |
| `app-pdfxchange` | PDF-XChange Editor |
| `app-7zip` | 7-Zip |
| `app-procexp`, `app-autoruns`, `app-tcpview`, `app-procmon` | Sysinternals araçları |
| `app-vscode` | Visual Studio Code |

## Yerleşik Modlar

| Kimlik | Ad | Fark |
| --- | --- | --- |
| `minimal-windows` | Tam izole | Ağ, pano ve paylaşım kapalı, korumalı istemci açık |
| `normal` | Normal sandbox | Ağ ve pano açık |
| `paylasimli` | Klasör paylaşımlı sandbox | Normal gibi. Ayarlardaki ortak klasörleri de ekler |

## Örnek Şablon

```json
{
  "schemaVersion": 1,
  "id": "gelistirici",
  "name": {
    "tr": "Geliştirici Ortamı",
    "en": "Developer Environment"
  },
  "description": {
    "tr": "Ağ, pano ve sanal GPU açık Windows Sandbox geliştirici ortamı. Sandbox kapandığında sıfırlandığı için bağımlılıklar her başlangıçta önbellekten yeniden kurulur.",
    "en": "Windows Sandbox developer environment with networking, clipboard, and virtual GPU enabled. Because the sandbox resets on close, dependencies are installed again from the cache on every start."
  },
  "version": "1.0.0",
  "method": "windowsSandbox",
  "apps": [],
  "dependencies": [
    "dotnet-desktop-10",
    "webview2",
    "vcredist-x64"
  ],
  "windowsFeatures": [],
  "theme": "dark",
  "language": null,
  "memoryInMB": 8192,
  "cpuCount": null,
  "networking": true,
  "clipboard": true,
  "camera": false,
  "microphone": false,
  "virtualGpu": true,
  "sharedFolders": [],
  "persistent": false
}
```
