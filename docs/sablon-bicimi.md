# Katvera Şablon Biçimi

Katvera ortam şablonları `templates/<id>.json` konumunda UTF-8 (BOM olmadan) JSON dosyaları olarak saklanır. Alan adları ve enum değerleri `camelCase` yazılır; bilinmeyen alanlar reddedilir.

> **Güvenlik uyarısı:** Şablon dosyalarına parola, erişim belirteci, API anahtarı veya oturum anahtarı eklemeyin. Şablonlar paylaşılabilir ve düz metin olarak saklanır.

## `EnvironmentTemplate` Alanları

| Alan | Tür | Varsayılan | Açıklama | Windows Sandbox |
| --- | --- | --- | --- | --- |
| `schemaVersion` | `int` | `1` | Şablon şema sürümü. | Meta veri |
| `id` | `string` | *(zorunlu)* | Dosya adıyla aynı benzersiz şablon kimliği. | Meta veri |
| `name` | `LocalizedText` | *(zorunlu)* | Arayüzde görünen ad (`{"tr": "...", "en": "..."}`). | Meta veri |
| `description` | `LocalizedText` | `{"tr": "", "en": ""}` | Şablonun kısa açıklaması. | Meta veri |
| `version` | `string` | `"1.0.0"` | Şablon sürüm etiketi. | Meta veri |
| `method` | `IsolationMethod` | `"windowsSandbox"` | Çalışma yöntemi: `"lightProfile"`, `"isolatedClone"` veya `"windowsSandbox"`. | Uygular (`"windowsSandbox"`) |
| `apps` | `TemplateApp[]` | `[]` | Ortamda sessiz çalıştırılacak kurulumlar (`name`, `installerPath`, `arguments`). | Uygular |
| `dependencies` | `string[]` | `[]` | Kurulacak çalışma zamanı bağımlılık kimlikleri. | Uygular (her başlangıçta yeniden indirilir) |
| `windowsFeatures` | `string[]` | `[]` | İstenen isteğe bağlı Windows özellikleri. | **Uygulamaz** |
| `theme` | `AppTheme` | `"system"` | Ortam teması: `"system"`, `"dark"` veya `"light"`. | Uygular (ana sisteme dokunmaz) |
| `language` | `string \| null` | `null` | BCP-47 dil kodu (ör. `"tr-TR"`) veya değiştirilmemesi için `null`. | **Uygulamaz** (bu sürümde) |
| `memoryInMB` | `int \| null` | `null` | Bellek sınırı (MB). | Uygular (`2048` altı `2048` MB'a yükseltilir) |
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
- `memoryInMB` için `2048` altındaki değerler Windows Sandbox başlatılırken otomatik olarak `2048` MB'a yükseltilir.

## Bilinen Bağımlılık Kimlikleri (`dependencies`)

| Kimlik | Açıklama |
| --- | --- |
| `dotnet-desktop-8` | .NET 8 Desktop Runtime |
| `dotnet-desktop-10` | .NET 10 Desktop Runtime |
| `webview2` | Microsoft Edge WebView2 Runtime |
| `vcredist-x64` | Microsoft Visual C++ Redistributable (x64) |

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
    "tr": "Ağ, pano ve sanal GPU açık Windows Sandbox geliştirici ortamı. Sandbox kapandığında sıfırlandığı için bağımlılıklar her başlangıçta yeniden indirilir.",
    "en": "Windows Sandbox developer environment with networking, clipboard, and virtual GPU enabled. Because the sandbox resets on close, dependencies are downloaded again on every start."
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
