# Pat Pat Veteriner - Veteriner Kliniği Randevu ve Hasta Takip Sistemi

- **Öğrenci No:** B241210004
- **Ad Soyad:** Hafsa Sümeyye Köseoğlu
- **Ders Grubu:** 1.A Grubu
- **GitHub:** https://github.com/hafsakose/pet-clinic.git

Web Programlama dersi proje ödevi kapsamında ASP.NET Core MVC (.NET 10) ile geliştirdiğim veteriner kliniği randevu ve hasta takip uygulaması.

## Projenin Tanıtımı

Uygulama; veteriner kliniklerinin çalışma saatlerini ve sundukları tedavileri (muayene, aşı, kısırlaştırma, diş temizliği, tıraş/bakım, röntgen, MR), veteriner hekimlerin uzmanlık alanları ile müsaitlik saatlerini, evcil hayvanların aşı/muayene geçmişini ve randevu süreçlerini yönetmek için hazırlandı.

İş kurallarını tekrar yazmamak için çakışma kontrolü, sahiplik filtresi, aşı takvimi ve raporlama mantığını `Services/` altındaki servis katmanında topladım. MVC controller'ları, REST API uçları, MCP sunucusu ve site içi Ollama asistanı aynı servisleri kullanıyor.

**Kullanılan teknolojiler:** ASP.NET Core MVC (.NET 10), C#, Entity Framework Core (Code First + Migration), SQLite, LINQ, ASP.NET Core Identity, `ModelContextProtocol.AspNetCore`, Ollama, Bootstrap 5, jQuery & jQuery Validation.

### Proje Yapısı
- `Models/` & `Data/`: Entity sınıfları, ViewModel'ler, `AppDbContext` ve seed verileri
- `Migrations/`: EF Core Code First migration dosyaları (`InitialCreate`)
- `Services/`: Randevu çakışma, pet/aşı yönetimi, ciro raporu ve Ollama entegrasyonu
- `Controllers/` & `Views/`: Rol bazlı MVC ekranları
- `Api/ApiControllers.cs`: DTO dönen REST API uçları
- `Mcp/VetTools.cs` & `Auth/ApiTokenHandler.cs`: MCP araçları ve Bearer token doğrulama

### Roller ve Test Hesapları
İlk çalıştırmada seed ile örnek 3 klinik, 7 tedavi, 7 doktor, 1 örnek üye ve deneme verileri oluşur:

| Rol | E-posta | Şifre | Yapabildikleri |
|---|---|---|---|
| Admin | `b241210004@sakarya.edu.tr` | `sau` | Klinik, hizmet, uzmanlık, doktor ve müsaitlik CRUD; tüm randevuları onay/red; rapor |
| Veteriner | `vet@vetklinik.com` .. `vet7@vetklinik.com` | `vet` | Kendi randevularını onaylar/reddeder, muayene notu girer, randevulu hayvanlara aşı ekler |
| Üye | `uye@vetklinik.com` | `uye` | Evcil hayvan ekler/düzenler, aşı geçmişini görür, randevu alır/düzenler/siler |

## Kurulum ve Çalıştırma

```bash
git clone https://github.com/hafsakose/pet-clinic.git
cd pet-clinic
dotnet restore
dotnet ef database update
dotnet run --project VetClinic.csproj
```

Uygulama açılışta `http://localhost:5180` adresinden yayın yapar (macOS AirPlay 5000 portunu kullandığı için portu `launchSettings.json` içinde 5180 olarak ayarladım).

Site içi asistanı kullanmak için Ollama kurulu olmalıdır:
```bash
brew install ollama
brew services start ollama
ollama pull llama3.2
```

## Veritabanı Modeli (ER Diyagramı)

```mermaid
erDiagram
    ApplicationUser ||--o{ Pet : "sahip"
    ApplicationUser ||--o| Veterinarian : "hesap"
    Clinic ||--o{ ClinicService : "sunar"
    Clinic ||--o{ Veterinarian : "calistirir"
    Veterinarian }o--o{ ClinicService : "verebildigi"
    Veterinarian }o--o{ Specialty : "uzmanlik"
    Veterinarian ||--o{ VetAvailability : "musaitlik"
    Pet ||--o{ Vaccination : "asi"
    Pet ||--o{ Appointment : "randevu"
    ClinicService ||--o{ Appointment : "hizmet"
    Veterinarian ||--o{ Appointment : "hekim"

    Clinic { int Id string Name string Address time OpenTime time CloseTime }
    ClinicService { int Id int ClinicId string Name int DurationMinutes decimal Price }
    Specialty { int Id string Name }
    Veterinarian { int Id int ClinicId string UserId string FullName }
    VetAvailability { int Id int VeterinarianId int DayOfWeek time StartTime time EndTime }
    Pet { int Id string OwnerId string Name string Species string Breed date BirthDate decimal Weight string PhotoPath }
    Vaccination { int Id int PetId string VaccineName date DateGiven date NextDoseDate }
    Appointment { int Id int PetId int ServiceId int VeterinarianId datetime StartTime datetime EndTime int DurationMinutes decimal Price string Status string ExaminationNote }
```

Öne çıkan birkaç nokta:
- Randevu alınırken seçilen hizmetin o anki süresi ve ücreti `Appointment` tablosuna kopyalanır; sonradan fiyat güncellenirse eski randevular etkilenmez.
- `AppointmentService.ValidateSlotAsync` içinde geçmiş zaman, doktorun hizmeti verip vermediği, klinik çalışma saatleri, doktorun haftalık müsaitliği ve hizmet süresi dahil randevu çakışması kontrol edilir.
- Üyeler başka kullanıcının hayvan veya randevu ID'sini URL'den denediğinde sorgu servis katmanında filtrelendiği için 404 alır.

## Ekran Görüntüleri

### Ana Sayfa ve Giriş
![Ana Sayfa](docs/home.png)
![Giriş Ekranı](docs/login.png)

### Yönetim Paneli ve Müsaitlik
![Admin Paneli](docs/admin.png)
![Hekim Müsaitlik](docs/availability.png)

### Evcil Hayvan, Aşı Takibi ve Randevu Akışı
![Evcil Hayvan Detayı](docs/pet.png)
![Randevu Alma](docs/appointment-create.png)
![Çakışma Uyarısı](docs/conflict.png)
![Onay ve Muayene Notu](docs/vet-approve.png)

### Raporlama ve Yapay Zekâ Asistanı (Ollama)
![Ciro Raporu](docs/report.png)
![Ollama AI Asistan](docs/ai-assistant.png)

## REST API

API uçları entity yerine DTO döner ve `200`, `201`, `400`, `401`, `403`, `404` durum kodlarını kullanır. Tarayıcıda oturum çereziyle, dış istemcilerde `Profil -> Anahtar Oluştur` üzerinden alınan `Authorization: Bearer <anahtar>` başlığıyla çalışır.

| Uç | Yetki | Açıklama |
|---|---|---|
| `GET /api/veterinarians?specialty=` | Herkes | Tüm hekimler (isteğe bağlı uzmanlık filtresi) |
| `GET /api/veterinarians/{id}` | Herkes | Tek hekim detayı |
| `GET /api/veterinarians/available?serviceId=&date=` | Giriş | Seçilen gün ve hizmet için uygun hekim ve boş saatler |
| `GET /api/pets/{id}/vaccinations` | Sahibi / Yetkili | Aşı geçmişi ve yaklaşan aşılar |
| `GET /api/reports/services?from=&to=` | Admin | Hizmete göre randevu sayısı ve ciro (`GroupBy`) |
| `GET /api/appointments` / `POST /api/appointments` | Giriş / Üye | Randevu listesi / `"Bekliyor"` randevu oluşturma |

Örnek istek:
```http
GET /api/veterinarians/available?serviceId=1&date=2026-12-21
Authorization: Bearer <anahtar>
```

Örnek cevap (`200 OK`):
```json
[
  { "veterinarianId": 1, "fullName": "Dr. Zeynep Arslan", "slots": ["09:00", "09:15", "09:30", "10:00"] },
  { "veterinarianId": 2, "fullName": "Dr. Kerem Yıldız", "slots": ["09:00", "09:15", "09:30"] }
]
```

Çakışma durumunda `POST /api/appointments` cevabı (`400 Bad Request`):
```json
{ "error": "Hekimin bu saat aralığında başka bir randevusu var (hizmet süresi dahil çakışma)." }
```

## MCP Sunucusu

MCP ucu `http://localhost:5180/mcp` adresinde Streamable HTTP üzerinden çalışır ve `RequireAuthorization()` ile korunur. Bağlanan kullanıcının token'ı kime aitse araçlar yalnızca o kullanıcının hayvanları ve randevuları üzerinde işlem yapar.

| Araç | Tür | Açıklama |
|---|---|---|
| `hizmetler` | Okuma | Kliniklerin sunduğu hizmetleri ve ücretleri getirir |
| `hayvanlarim` | Okuma | Kullanıcının evcil hayvanlarını listeler |
| `uygun_saatler(hizmetId, tarih)` | Okuma | Verilen tarihte seçilen hizmet için uygun hekim ve saatleri döner |
| `asi_takvimi(hayvanAdi)` | Okuma | Hayvanın geçmiş ve yaklaşan aşılarını döndürür |
| `randevularim` | Okuma | Kullanıcının randevularını listeler |
| `randevu_olustur(hayvanAdi, hizmetId, veterinerId, baslangic)` | Yazma | `"Bekliyor"` durumunda randevu oluşturur, çakışma varsa sebebini yazar |

Test için `npx @modelcontextprotocol/inspector` üzerinden `Streamable HTTP` ile `http://localhost:5180/mcp` adresine `Authorization: Bearer <anahtar>` header'ı verilip bağlanılabilir. Aşağıda `asi_takvimi` aracının `Pamuk` için çağrılmış çıktısı yer alıyor:

![MCP Inspector](docs/mcp-inspector.png)
