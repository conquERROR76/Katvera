# Katvera · PROJECT_SPEC

Windows uygulamalarını bağımsız profillerle yan yana açmayı ve tekrar kullanılabilir ortamlar kurmayı kolaylaştırır.

## Çalışma yöntemleri
1. Hafif klon uygulamanın desteklediği ayrı profil dizinlerini kullanır. Güvenlik sınırı sağlamaz.
2. Kalıcı sandbox klonu uygulamayı Windows Sandbox'ta çalıştırır. AppData, Belgeler, İndirilenler ve uygulamanın kayıt defteri ayarları profil klasöründe kalır. Oturumunu DPAPI ile saklayan uygulamalar her açılışta yeniden giriş ister, bu yüzden Electron ve Chromium uygulamalarında hafif klon önerilir.
3. Tam sandbox için Windows Sandbox yapılandırması kullanılır. Üç mod vardır: tam izole, normal ve klasör paylaşımlı. Mod, bellek ve hazır uygulama seçimi her açılışta sorulur, ayarlardan sabitlenebilir. Kapatınca ortam sıfırlanır. Şablon kurulumu tekrarlar, açık oturumu korumaz. Ayarlarda seçilen hazır uygulamalar resmi imzası denetlenerek gizli bir sandbox'ta bir kez kurulur. Klasörleri sonraki sandbox'lara salt okunur bağlanır, böylece kurulum beklenmez. İsteğe bağlı çıktılar klasörü kapanınca korunur.
4. Kalıcı sanal makine Hyper-V kullanır. Kullanıcı Windows kurulum dosyasını seçer, Windows'u ve uygulamayı içine kendisi kurar. Anlık görüntü alınır ve geri dönülür. Her işlem yönetici onayı ister.

## Ortam tasarımcısı
Şablon dosyası ad, sürüm, yöntem, uygulamalar, bağımlılıklar (.NET, WebView2, Visual C++), Windows özellikleri, tema, dil, kaynak sınırları, ağ, pano, kamera, mikrofon, ortak klasörler ve kalıcılık tercihini taşır. Varsayılan şablon yeni ortamlara uygulanabilir. Yöntemin desteklemediği ayarları gerekçesiyle göster. İçeri aktarmadan önce değişiklikleri ve bağımlılıkları önizle. Şablona parola veya oturum anahtarı koyma.

## İsteğe bağlı yapay zekâ
Önce yerel uyumluluk kaydına bak. Modele uygulama adı, sürüm ve ihtiyaçları ver. Yöntem, gerekçe, gereken bileşenler, belirsizlik ve alternatif iste. Öneriyi desteklenen seçeneklere göre denetle. Kullanıcı elle değiştirebilsin. Doğal dille şablon oluşturma sonraki aşamada.

## Teknik referanslar
[Windows Sandbox yapılandırması](https://learn.microsoft.com/en-us/windows/security/threat-protection/windows-sandbox/windows-sandbox-configure-using-wsb-file) · [Antigravity oturumları](https://antigravity.google/docs/install/)
