# Otopark Takip Sistemi

**Sürüm: 2.2.1**

Windows için genel amaçlı bir masaüstü araç ve otopark takip uygulaması. Araç giriş ve çıkışlarını, tarifeleri, tahsilatları ve ziyaret geçmişini SQLite veritabanında tutar.

<img width="747" height="463" alt="Ekran görüntüsü 2026-12-01 214937" src="https://github.com/user-attachments/assets/2f891d44-00e1-4342-8139-515a2ffca2a3" />

Made by [krrveth](https://github.com/krrveth).

## Özellikler

### Otopark Takip ekranı

- Güncel göstergeler: içerideki araç, ödeme zamanı gelen araç, günlük tahsilat, ödeme alınan araç ve bugünkü araç ziyareti.
- Aktif araç tablosunda plaka, giriş saati, içeride kalma süresi, hesaplanan ücret ve ödeme durumu görünür. Ücret bekleyen araçlar listenin üstünde gösterilir.
- İçerideki Araçlar tablosundaki **Vukuat** sütunu plakaya ait not sayısını gösterir. Satıra sağ tıklayıp **Vukuat Ekle** ile yeni bir not kaydedebilirsiniz.
- Ana araç tablosu bugün giriş yapan ve hâlâ açık olan tüm araçları listeler; sayı 30 ile sınırlı değildir ve satır yüksekliği sabittir. Seçili satır mavi çerçeveyle belirtilir.
- Araç listesi ve göstergeler beş saniyede bir yenilenir. Plaka arama alanı listeyi filtreler; yenileme sırasında seçili satır ve yazı imleci korunur. Üst bölümde tarih ve saat `HH:mm` biçiminde gösterilir.
- Araç girişinde daha önce kaydedilmiş plakalar için öneriler sunulur. Plaka `03 ABC 123` biçiminde doğrulanır, aynı plaka zaten içerideyse ikinci bir açık kayıt oluşturulmaz.
- Araç girişi düğmesi veya plaka alanında **Enter** ile giriş kaydedilebilir.
- Aktif araç seçildiğinde çıkış/ödeme alanında aynı plaka gösterilir. Listede sağ tıklayıp **Çıkışı Yap** seçeneği de kullanılabilir.
- Çıkışta süre ve ücret hesaplanır. Ücret varsa harici POS cihazından tahsilat yapıldığını onaylayan pencere açılır; ücretsiz çıkışta tahsilat onayı istenmez. Uygulama POS cihazına doğrudan bağlanmaz.
- Bir ziyaret başladığında o anki tarife kayda alınır. Sonradan tarife ayarlarının değiştirilmesi açık ziyaretlerin ücret hesabını değiştirmez.
- Saat 23:00'ten sonra açık araç kaydı varsa, o gün için bir kez gece yarısı uyarısı gösterilir. Ana “İçerideki Araçlar” tablosu bugünün girişlerini gösterir; tarih değişince önceki günün satırları bu günlük tablodan kalkar, ancak ziyaret kayıtları ve geçmiş silinmez. Çıkış seçicisinde açık kayıtlar seçilebilir.

### Raporlar

Raporlar ekranındaki alt sekmeler:

- **Günlük:** seçilen günün 24 saatine göre araç giriş sayısı ve tahsilat grafikleri.
- **Haftalık:** seçilen tarihi içeren pazartesi–pazar haftasının günlerine göre grafikler.
- **Aylık:** seçilen ayın günlerine göre grafikler.
- **Yıllık:** seçilen takvim yılının aylarına göre grafikler.
- Analitik sekmelerinde dönem toplamı araç girişi ve tahsilat özet kartlarında gösterilir. Tahsilatlar ödemenin alındığı tarihe göre raporlanır.
- **İşlem Listesi:** başlangıç/bitiş tarih aralığı, tüm işlemler, günlük tahsilat, haftalık veya aylık görünüm. Tabloda plaka, giriş ve çıkış tarihi/saati, ücret, durum ve uygun raporlarda tahsilat tarihi bulunur. Son çıkışı yapılan araç üstte olacak şekilde sıralanır.
- İşlem Listesi, Türkçe Excel uyumlu ayraç ve UTF-8 kodlamasıyla CSV olarak dışa aktarılabilir.

### Plaka Geçmişi

- Plaka boşluk ve tire farklılıkları dikkate alınarak aranır; arama düğmesi veya **Enter** kullanılabilir.
- Ziyaretler son girişten eskiye sıralanır. Giriş/çıkış tarihleri, içeride/çıkış durumu, ücret ve ödeme bilgisi görüntülenir.
- Her plaka için birden fazla vukuat notu eklenebilir; örneğin ücret ödemeden ayrılma veya kartın okunmaması. Notlar tarih/saat ile kaydedilir ve en yeniden eskiye sıralanır.
- Not eklemek için plaka geçmişi ekranında plakayı aratın, notu yazıp **Not Ekle** düğmesine basın. Notlar yerel veritabanında saklanır ve veritabanı yedeklerine dahildir.
- Bir vukuat notunu silmek için listeden seçip **Seçili Notu Sil** düğmesine basın; silme öncesinde onay istenir.

### Ayarlar

#### Tarife Yönetimi

- Ücretsiz park süresi ve sabit ücret ayarlanabilir.
- **Sabit Ücret** modunda ücretsiz süre aşıldığında sabit ücret uygulanır.
- **Kademeli** modunda toplam park süresine bağlı başlangıç/bitiş dakika aralıkları ve ücretler tanımlanabilir. Aralık alanları sayısal girişle sınırlandırılır; aralıkların ücretsiz süreden sonra başlaması ve çakışmaması doğrulanır. Boş bitiş değeri sınırsız aralık belirtir.
- **Ayarları Kaydet** yeni araç girişlerine uygulanacak tarifeyi kaydeder. **Ayarları Sıfırla** varsayılanlara dönmek için onay ister.
- Varsayılanlar: 90 dakika ücretsiz, sabit ücret 45 TL. Kademeli tarife varsayılan aralıkları: 91–180 dakika 45 TL, 181–360 dakika 90 TL, 361–720 dakika 135 TL, 721–1440 dakika 180 TL ve 1441 dakikadan sonrası 225 TL.

#### Yedekleme

- **Veritabanını Yedekle** ile istenen konuma SQLite yedeği kaydedilir.
- **Yedekten Geri Yükle** öncesinde seçilen dosyanın SQLite bütünlük kontrolü yapılır ve mevcut veritabanının güvenlik kopyası alınır. Geri yükleme tamamlanınca programı kapatıp yeniden açın.
- Uygulama başlatıldığında, o tarih için henüz yedek yoksa günlük otomatik yedek oluşturulur. Otomatik yedek klasöründeki 30 günden eski yedekler temizlenir.

## Kullanım

1. Uygulamayı açın ve **Otopark Takip** ekranında plaka alanına plakayı yazın ya da kayıtlı plakalardan seçin.
2. **Araç Girişi Yap** düğmesine tıklayın veya **Enter** tuşuna basın.
3. Araç çıkarken listeden aracı seçin (veya sağ tıklayıp **Çıkışı Yap** seçin), ücret ve süre bilgilerini kontrol edin.
4. Ücret gerekiyorsa harici POS tahsilatını tamamlayıp onay penceresinde onay verin; ücretsiz çıkış doğrudan tamamlanır.
5. Rapor, plaka geçmişi ve vukuat notları, tarife ve yedekleme işlemleri için ilgili üst sekmeleri kullanın.

## Kurulum ve çalıştırma

- Windows ve .NET 8 Windows Desktop Runtime gerekir. Derleme için .NET 8 SDK kullanın.
- Visual Studio'da `Aractakip.csproj` dosyasını açıp çalıştırabilirsiniz.
- Komut satırından proje klasöründe:

```powershell
dotnet restore Aractakip.csproj
dotnet run --project Aractakip.csproj
```

Derlemek için:

```powershell
dotnet build Aractakip.csproj
```

## Veriler ve günlükler

- SQLite veritabanı: `%LOCALAPPDATA%\AracTakip\arac_takip.db`
- Otomatik yedekler: `%LOCALAPPDATA%\AracTakip\Backups\`
- Uygulama hata günlüğü: `%LOCALAPPDATA%\AracTakip\Logs\application.log`
- Plaka, giriş/çıkış, ücret, ödeme ve tarife kayıtları yerel veritabanında saklanır. Araç ve tarife işlemleri denetim kayıtlarına yazılır; beklenmeyen uygulama hataları günlük dosyasına eklenir.

## Teknoloji

- C# / Windows Forms, `.NET 8` (`net8.0-windows`)
- SQLite, `Microsoft.Data.Sqlite` 8.0
- Uygulama simgesi `arac.ico` dosyasından alınır; kaynak görsel proje içindeki `arac.png` dosyasıdır.


## Lisans

Bu proje [MIT Lisansı](LICENSE) ile paylaşılır.
