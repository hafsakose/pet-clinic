# Pati Veteriner - Veteriner Kliniği Randevu ve Hasta Takip Sistemi

| | |
|---|---|
| **Öğrenci No** | `B241210004` |
| **Ad Soyad** | `Hafsa Sümeyye Köseoğlu` |
| **Ders Grubu** | `1.A Grubu` |
| **GitHub** | `https://github.com/hafsakose/pet-clinic.git` |

> 2026-2027 Güz - Web Programlama Dersi Proje Ödevi

## 1. Projenin Tanıtımı

ASP.NET Core MVC (.NET 10) ile geliştirilmiş; kliniklerin hizmetlerini, veteriner hekimleri, evcil hayvanların aşı/muayene geçmişini ve randevuları yöneten bir sistemdir. Aynı iş kuralları **tek servis katmanında** (`Services/`) yazılmış olup MVC sayfaları, REST API ve MCP sunucusu bu servisleri ortak kullanır.

| Katman | Konum |
|---|---|
| Entity'ler, DbContext, Seed | `Models/`, `Data/` |
| İş kuralları (çakışma, yetki, aşı takvimi, rapor) | `Services/` |
| MVC controller + Razor view | `Controllers/`, `Views/` |
| REST API (DTO + LINQ) | `Api/` |
| MCP sunucusu | `Mcp/VetTools.cs` |
| Kimlik doğrulama (çerez + Bearer anahtar) | `Program.cs`, `Auth/` |

**Teknolojiler:** ASP.NET Core MVC, C#, EF Core (Code First) + SQLite, LINQ, ASP.NET Core Identity, ModelContextProtocol.AspNetCore, Bootstrap 5, jQuery + jQuery Validation.

### Roller ve test hesapları (seed ile oluşur)

| Rol | E-posta | Şifre |
|---|---|---|
| Admin | `ogrencinumarasi@sakarya.edu.tr` (appsettings.json -> `Seed:AdminEmail`) | `sau` |
| Veteriner | `vet@vetklinik.com`, `vet2@vetklinik.com` | `vet` |
| Üye | `uye@vetklinik.com` (kayıt sayfasından yenisi de açılır) | `uye` |

* **Admin:** klinik, hizmet, veteriner, müsaitlik CRUD; tüm randevu/hayvan; onay/red; rapor.
* **Veteriner:** yalnızca kendi randevularını onaylar/reddeder, muayene notu girer, randevusu olan hayvanlara aşı kaydı ekler.
* **Üye:** kendi hayvanlarını (CRUD), aşı kayıtlarını görür, randevu alır/düzenler/siler.

## 2. Çalıştırma

```bash
dotnet restore
dotnet run --project VetClinic.csproj
# http://localhost:5180 (konsolda yazan adres)
```

Veritabanı ilk çalıştırmada otomatik oluşur. Migration ile kullanmak için:

```bash
dotnet tool install --global dotnet-ef
dotnet ef migrations add InitialCreate
dotnet ef database update
```
(Migration varsa uygulama açılışta `Migrate()`, yoksa `EnsureCreated()` çalıştırır.)

Bağlantı dizesi `appsettings.json` içindedir (SQLite, parola yok). Gizli bilgi gerekirse `dotnet user-secrets` veya `appsettings.Development.json` (`.gitignore`'da) kullanın.

## 3. Veritabanı Modeli (ER Diyagramı)

```mermaid
erDiagram
    ApplicationUser ||--o{ Pet : "sahip"
    ApplicationUser ||--o| Veterinarian : "hesap"
    Clinic ||--o{ ClinicService : sunar
    Clinic ||--o{ Veterinarian : calistirir
    Veterinarian }o--o{ ClinicService : verebildigi
    Veterinarian }o--o{ Specialty : uzmanlik
    Veterinarian ||--o{ VetAvailability : musaitlik
    Pet ||--o{ Vaccination : asi
    Pet ||--o{ Appointment : randevu
    ClinicService ||--o{ Appointment : hizmet
    Veterinarian ||--o{ Appointment : hekim

    Clinic { int Id string Name string Address time OpenTime time CloseTime }
    ClinicService { int Id int ClinicId string Name int DurationMinutes decimal Price }
    Veterinarian { int Id int ClinicId string UserId string FullName }
    VetAvailability { int Id int VeterinarianId int DayOfWeek time StartTime time EndTime }
    Pet { int Id string OwnerId string Name string Species string Breed date BirthDate decimal Weight string PhotoPath }
    Vaccination { int Id int PetId string VaccineName date DateGiven date NextDoseDate }
    Appointment { int Id int PetId int ServiceId int VeterinarianId datetime StartTime datetime EndTime int DurationMinutes decimal Price string Status string ExaminationNote }
```

Önemli tasarım kararları: randevuya süre ve ücret **kopyalanır** (fiyat değişse de geçmiş bozulmaz); durum `Bekliyor -> Onaylandi/Reddedildi -> Tamamlandi`; reddedilen randevular çakışma hesabına katılmaz.

### Randevu çakışma kuralları (`AppointmentService.ValidateSlotAsync`)
Geçmiş zaman, hekimin hizmeti vermesi, kliniğin çalışma saatleri, hekimin müsaitlik aralığı, `[başlangıç, başlangıç+süre)` aralığının hekimin ve hayvanın diğer randevularıyla çakışması. Her ihlal kullanıcıya nedeniyle bildirilir.

### Yetkilendirme (IDOR koruması)
Sahiplik filtresi servis katmanındadır (`PetService.Query`, `AppointmentService.Scope`). Üye, adres çubuğunda başka bir kullanıcının `Pets/Details/5` veya `Appointments/Details/9` id'sini denese bile sorgu boş döner ve **404** alır. Veteriner yalnızca kendi randevularını görür/işler.

## 4. Ekran Görüntüleri

> Aşağıdaki dosyaları çalıştırıp `docs/` klasörüne ekleyin.

| Ekran | Görüntü |
|---|---|
| Ana sayfa | ![](docs/home.png) |
| Üye kayıt / giriş | ![](docs/register.png) |
| Admin: klinik / hizmet / veteriner | ![](docs/admin.png) |
| Hekim müsaitlik | ![](docs/availability.png) |
| Evcil hayvan + aşılar | ![](docs/pet.png) |
| Randevu alma (uygun saatler) | ![](docs/appointment-create.png) |
| Çakışma uyarısı | ![](docs/conflict.png) |
| Veteriner onay/red + muayene notu | ![](docs/vet-approve.png) |
| Rapor | ![](docs/report.png) |

## 5. REST API

DTO döner; durum kodları 200/201/400/401/403/404. Tarayıcıda çerezle, dış istemcilerde `Authorization: Bearer <anahtar>` ile çağrılır (anahtar: **Profil -> Anahtar Oluştur**).

| Uç | Yetki | Açıklama |
|---|---|---|
| `GET /api/veterinarians?specialty=` | Herkes | Tüm hekimler |
| `GET /api/veterinarians/{id}` | Herkes | Tek hekim (404) |
| `GET /api/veterinarians/available?serviceId=&date=` | Giriş | Tarih + hizmete göre uygun hekim ve saatler |
| `GET /api/pets/{id}/vaccinations` | Sahibi/yetkili | Aşı geçmişi + yaklaşan aşılar |
| `GET /api/reports/services?from=&to=` | Admin | Hizmete göre randevu sayısı ve ciro (`GroupBy`) |
| `GET/POST /api/appointments` | Giriş / Üye | Liste / "Bekliyor" randevu oluştur (201) |

**Örnek istek**
```
GET /api/veterinarians/available?serviceId=2&date=2026-12-14
Authorization: Bearer <anahtar>
```
**Örnek cevap (200)**
```json
[
  { "veterinarianId": 1, "fullName": "Dr. Ayşe Kaya", "slots": ["09:00", "09:15", "09:30", "..."] },
  { "veterinarianId": 2, "fullName": "Dr. Mehmet Demir", "slots": ["09:00", "09:15", "..."] }
]
```
**Örnek hata (400)** `POST /api/appointments` çakışma: `{ "error": "Hekimin bu saat aralığında başka bir randevusu var (hizmet süresi dahil çakışma)." }`

## 6. Yapay Zekâ Asistanı (Ollama) ve MCP Sunucusu

Uygulama hem site içi **Pati AI Asistan** (`/Assistant`, yerel **Ollama** üzerinden araç çağırma) hem de dış istemciler için **MCP Sunucusu** (`/mcp`) sunar. İkisi de MVC ve REST API ile aynı servis katmanını kullanır.

### Site İçi Ollama Asistanı (`/Assistant`)
```bash
brew install ollama
ollama serve
ollama pull llama3.2
```
Giriş yaptıktan sonra üst menüden veya sağ alttaki **AI Asistan** butonundan sohbet ekranını açıp *"Pamuk'un bir sonraki aşısı ne zaman?"* gibi sorular sorabilirsiniz (`appsettings.json -> Ollama`).

### MCP Sunucusu (`/mcp`)

Uç: `POST/GET /mcp` (Streamable HTTP), `RequireAuthorization()` ile korunur. Araçlar her zaman **bağlanan kullanıcının** verisiyle çalışır (admin anahtarı bile olsa yalnızca kendi hayvanları/randevuları).

| Araç | Tür | Açıklama |
|---|---|---|
| `hizmetler` | okuma | Hizmet id/ad/süre/ücret |
| `hayvanlarim` | okuma | Kullanıcının hayvanları |
| `uygun_saatler(hizmetId, tarih)` | okuma | O gün boş hekim ve saatler |
| `asi_takvimi(hayvanAdi)` | okuma | Geçmiş ve yaklaşan aşılar |
| `randevularim` | okuma | Randevu listesi |
| `randevu_olustur(hayvanAdi, hizmetId, veterinerId, baslangic)` | **yazma** | "Bekliyor" randevu; çakışmada nedenini açıklar |

### MCP Inspector ile test
1. Uygulamayı çalıştırın, `uye@vetklinik.com` ile girip **Profil -> Anahtar Oluştur** ile anahtarı kopyalayın.
2. `npx @modelcontextprotocol/inspector`
3. Transport: **Streamable HTTP**, URL: `http://localhost:5180/mcp`, Authentication/Header: `Authorization: Bearer <anahtar>` -> Connect -> Tools -> List Tools.
4. `asi_takvimi` -> `hayvanAdi: Pamuk` çağırın.

### Claude Desktop / VS Code
```json
{ "mcpServers": { "pati-vet": { "command": "npx",
  "args": ["mcp-remote", "http://localhost:5180/mcp", "--header", "Authorization: Bearer <anahtar>"] } } }
```

![MCP Inspector](docs/mcp-inspector.png)

## 7. Güvenlik Notları
* Şifreler Identity ile hash'lenir; MCP/API anahtarının yalnızca SHA-256 özeti saklanır.
* Tüm POST formlarında anti-forgery token; DataAnnotations (sunucu) + jQuery Validation (istemci).
* Fotoğraf yüklemede uzantı ve 2 MB sınırı; dosya adı GUID ile yeniden üretilir.
* Depoda bağlantı parolası/API anahtarı yoktur.
