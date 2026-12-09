using System.ComponentModel;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using VetClinic.Data;
using VetClinic.Services;

namespace VetClinic.Mcp;

/// <summary>MCP araçları: MVC ve REST ile AYNI servis katmanını çağırır. Araçlar yalnızca bağlı kullanıcının verisini görür.</summary>
[McpServerToolType]
public class VetTools(IAppointmentService appts, IPetService pets, IVaccinationService vacc, AppDbContext db, IHttpContextAccessor http)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private string UserId => http.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new McpException("Yetkisiz: geçerli bir erişim anahtarı gerekli.");

    // Araçlar her zaman "üye" kapsamında çalışır: admin anahtarı bile olsa yalnızca kendi hayvanları/randevuları görünür.
    private UserContext Me => new(UserId, false, false);

    [McpServerTool(Name = "hizmetler"), Description("Kliniğin sunduğu hizmetleri (id, ad, süre, ücret) listeler. hizmetId değerlerini buradan alın.")]
    public async Task<string> Hizmetler()
    {
        var list = await db.ClinicServices.OrderBy(s => s.Name)
            .Select(s => new { s.Id, s.Name, s.DurationMinutes, s.Price, Clinic = s.Clinic!.Name }).ToListAsync();
        return JsonSerializer.Serialize(list, Json);
    }

    [McpServerTool(Name = "hayvanlarim"), Description("Kullanıcıya ait evcil hayvanları listeler.")]
    public async Task<string> Hayvanlarim()
    {
        var list = (await pets.ListAsync(Me)).Select(p => new { p.Id, p.Name, p.Species, p.Breed, p.Weight, BirthDate = p.BirthDate.ToString("yyyy-MM-dd") });
        return JsonSerializer.Serialize(list, Json);
    }

    [McpServerTool(Name = "uygun_saatler"), Description("Verilen hizmet için o gün boş olan hekimleri ve saatleri listeler.")]
    public async Task<string> UygunSaatler(
        [Description("Hizmet id (hizmetler aracından)")] int hizmetId,
        [Description("Tarih, yyyy-MM-dd")] string tarih)
    {
        if (!DateTime.TryParse(tarih, out var date)) throw new McpException("Tarih biçimi geçersiz. Örnek: 2026-12-15");
        if (!await db.ClinicServices.AnyAsync(s => s.Id == hizmetId)) throw new McpException("Hizmet bulunamadı.");
        var list = await appts.GetAvailableAsync(hizmetId, date);
        return list.Count == 0 ? "Bu tarihte bu hizmet için uygun hekim/saat yok." : JsonSerializer.Serialize(list, Json);
    }

    [McpServerTool(Name = "asi_takvimi"), Description("Evcil hayvanın geçmiş ve yaklaşan aşılarını döndürür.")]
    public async Task<string> AsiTakvimi([Description("Evcil hayvanın adı, örn. Pamuk")] string hayvanAdi)
    {
        var r = await vacc.GetScheduleByNameAsync(UserId, hayvanAdi);
        if (!r.Success) throw new McpException(r.Error!);
        return JsonSerializer.Serialize(r.Data, Json);
    }

    [McpServerTool(Name = "randevularim"), Description("Kullanıcının randevularını (durumlarıyla) listeler.")]
    public async Task<string> Randevularim() => JsonSerializer.Serialize(await appts.ListAsync(Me), Json);

    [McpServerTool(Name = "randevu_olustur"), Description("'Bekliyor' durumunda randevu oluşturur. Çakışma/müsaitlik sorunu varsa nedenini açıklar.")]
    public async Task<string> RandevuOlustur(
        [Description("Evcil hayvanın adı")] string hayvanAdi,
        [Description("Hizmet id")] int hizmetId,
        [Description("Veteriner id (uygun_saatler çıktısındaki veterinerId)")] int veterinerId,
        [Description("Başlangıç, yyyy-MM-ddTHH:mm, örn. 2026-12-15T10:30")] string baslangic)
    {
        var pet = await pets.FindByNameAsync(UserId, hayvanAdi);
        if (pet == null) return $"Randevu oluşturulamadı: '{hayvanAdi}' adında size ait bir evcil hayvan yok.";
        if (!DateTime.TryParse(baslangic, out var start)) return "Randevu oluşturulamadı: başlangıç biçimi geçersiz (yyyy-MM-ddTHH:mm).";
        var r = await appts.CreateAsync(UserId, new CreateAppointmentDto { PetId = pet.Id, ServiceId = hizmetId, VeterinarianId = veterinerId, StartTime = start });
        return r.Success ? "Randevu oluşturuldu (onay bekliyor):\n" + JsonSerializer.Serialize(r.Data, Json) : "Randevu oluşturulamadı: " + r.Error;
    }
}
