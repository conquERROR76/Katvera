# Katvera · PROJECT_SPEC

Windows uygulamalarını bağımsız profillerle yan yana açmayı ve tekrar kullanılabilir ortamlar kurmayı kolaylaştırır.

## Çalışma yöntemleri
1. Hafif klon uygulamanın desteklediği ayrı profil dizinlerini kullanır. Güvenlik sınırı sağlamaz.
2. İzole klon için uygulama verileri, kimlik deposu ve tek örnek kilitlerinin bağımsızlığı sürüm bazında test edilir. Uyumlu altyapı henüz seçilmedi.
3. Tam sandbox için Windows Sandbox yapılandırması kullanılır. Kapatınca ortam sıfırlanır. Şablon kurulumu tekrarlar, açık oturumu korumaz. Kalıcı sistem ve anlık görüntüler için Hyper-V gibi ayrı bir sanal makine altyapısı değerlendirilecek.

## Ortam tasarımcısı
Şablon dosyası ad, sürüm, yöntem, uygulamalar, bağımlılıklar (.NET, WebView2, Visual C++), Windows özellikleri, tema, dil, kaynak sınırları, ağ, pano, kamera, mikrofon, ortak klasörler ve kalıcılık tercihini taşır. Varsayılan şablon yeni ortamlara uygulanabilir. Yöntemin desteklemediği ayarları gerekçesiyle göster. İçeri aktarmadan önce değişiklikleri ve bağımlılıkları önizle. Şablona parola veya oturum anahtarı koyma.

## İsteğe bağlı yapay zekâ
Önce yerel uyumluluk kaydına bak. Modele uygulama adı, sürüm ve ihtiyaçları ver. Yöntem, gerekçe, gereken bileşenler, belirsizlik ve alternatif iste. Öneriyi desteklenen seçeneklere göre denetle. Kullanıcı elle değiştirebilsin. Doğal dille şablon oluşturma sonraki aşamada.

## Teknik referanslar
[Windows Sandbox yapılandırması](https://learn.microsoft.com/en-us/windows/security/threat-protection/windows-sandbox/windows-sandbox-configure-using-wsb-file) · [Antigravity oturumları](https://antigravity.google/docs/install/)
