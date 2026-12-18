using System.Net.Http.Json;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using VetClinic.Data;

namespace VetClinic.Services;

public record ChatMessageInput(string Role, string Content);
public record AssistantStatusDto(bool Connected, string BaseUrl, string DefaultModel, List<string> Models, string? Error);
public record AssistantReplyDto(bool Success, string Reply, string? ModelUsed, List<string> ToolsUsed, string? Error = null);

public interface IAssistantService
{
    Task<AssistantStatusDto> GetStatusAsync(CancellationToken ct = default);
    Task<AssistantReplyDto> ChatAsync(string userId, string message, string? model, List<ChatMessageInput>? history, CancellationToken ct = default);
}

/// <summary>
/// Yerel Ollama (/api/chat) ile konuşan akıllı klinik asistanı.
/// Tüm veri okuma/yazma işlemleri MVC ve MCP ile AYNI servis katmanı üzerinden yapılır.
/// </summary>
public class AssistantService(
    IHttpClientFactory httpFactory,
    IConfiguration cfg,
    IPetService pets,
    IAppointmentService appts,
    IVaccinationService vacc,
    AppDbContext db) : IAssistantService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private string BaseUrl => (cfg["Ollama:BaseUrl"] ?? "http://localhost:11434").TrimEnd('/');
    private string ConfiguredModel => cfg["Ollama:Model"] ?? "llama3.2";

    public async Task<AssistantStatusDto> GetStatusAsync(CancellationToken ct = default)
    {
        try
        {
            var client = httpFactory.CreateClient("Ollama");
            using var resp = await client.GetAsync($"{BaseUrl}/api/tags", ct);
            if (!resp.IsSuccessStatusCode)
                return new(false, BaseUrl, ConfiguredModel, [], $"Ollama HTTP {(int)resp.StatusCode} döndürdü.");

            var doc = await resp.Content.ReadFromJsonAsync<JsonObject>(ct);
            var models = doc?["models"]?.AsArray()
                .Select(m => m?["name"]?.GetValue<string>())
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Cast<string>()
                .ToList() ?? [];

            return new(true, BaseUrl, ConfiguredModel, models, null);
        }
        catch (Exception ex)
        {
            return new(false, BaseUrl, ConfiguredModel, [], $"Ollama servisine ulaşılamadı ({ex.Message}).");
        }
    }

    public async Task<AssistantReplyDto> ChatAsync(string userId, string message, string? model, List<ChatMessageInput>? history, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(message))
            return new(false, "", null, [], "Lütfen bir mesaj yazın.");

        var status = await GetStatusAsync(ct);
        if (!status.Connected)
            return new(false, "", null, [], "Ollama çalışmıyor. Terminalde `ollama serve` çalıştırıp en az bir model indirin (örn. `ollama pull llama3.2`).");

        if (status.Models.Count == 0)
            return new(false, "", null, [], "Ollama çalışıyor ancak yüklü model bulunamadı. Terminalde `ollama pull llama3.2` çalıştırın.");

        var chosenModel = ResolveModel(model, status.Models);
        var me = new UserContext(userId, false, false);
        var toolsUsed = new List<string>();

        var systemPrompt = $"""
            Sen Sakarya Pati Veteriner Kliniği'nin yardımcı yapay zekâ asistanısın. Her zaman kibar, net ve Türkçe cevap ver.
            Bugünün tarihi: {DateTime.Today:yyyy-MM-dd} ({Tr.Days[(int)DateTime.Today.DayOfWeek]}), saat: {DateTime.Now:HH:mm}.
            Kullanıcının kendi evcil hayvanları, aşı takvimi, hizmetler, uygun saatler ve randevular hakkında sorularını araçları çağırarak yanıtla.
            Asla veri uydurma; bilmediğin veya kayıtta olmayan bilgiyi doğrudan araç sonucuna göre söyle.
            Randevu oluştururken önce hayvanlarim, hizmetler ve uygun_saatler araçlarıyla id/saat doğrula.
            """;

        var messages = new JsonArray { Msg("system", systemPrompt) };
        if (history != null)
        {
            foreach (var h in history.TakeLast(8))
            {
                if (h.Role is "user" or "assistant" && !string.IsNullOrWhiteSpace(h.Content))
                    messages.Add(Msg(h.Role, h.Content));
            }
        }
        messages.Add(Msg("user", message.Trim()));

        var client = httpFactory.CreateClient("Ollama");
        var tools = BuildTools();

        // En fazla 4 araç çağırma turu
        for (var step = 0; step < 4; step++)
        {
            var payload = new JsonObject
            {
                ["model"] = chosenModel,
                ["stream"] = false,
                ["messages"] = JsonNode.Parse(messages.ToJsonString()),
                ["tools"] = JsonNode.Parse(tools.ToJsonString())
            };

            using var content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
            using var resp = await client.PostAsync($"{BaseUrl}/api/chat", content, ct);
            var raw = await resp.Content.ReadAsStringAsync(ct);

            // Seçilen model native tool calling desteklemiyorsa bağlam enjekte ederek araçsız devam et.
            if (!resp.IsSuccessStatusCode && raw.Contains("does not support tools", StringComparison.OrdinalIgnoreCase))
                return await ChatWithoutToolsAsync(client, chosenModel, me, message.Trim(), history, ct);

            if (!resp.IsSuccessStatusCode)
                return new(false, "", chosenModel, toolsUsed, $"Ollama hatası ({(int)resp.StatusCode}): {raw}");

            var json = JsonNode.Parse(raw)?.AsObject();
            var assistantMsg = json?["message"]?.AsObject();
            if (assistantMsg == null)
                return new(false, "", chosenModel, toolsUsed, "Ollama geçersiz yanıt döndürdü.");

            var toolCalls = assistantMsg["tool_calls"]?.AsArray();
            if (toolCalls == null || toolCalls.Count == 0)
            {
                var reply = assistantMsg["content"]?.GetValue<string>() ?? "";
                return new(true, reply.Trim(), chosenModel, toolsUsed);
            }

            messages.Add(JsonNode.Parse(assistantMsg.ToJsonString())!);

            foreach (var tc in toolCalls)
            {
                var fn = tc?["function"];
                var name = fn?["name"]?.GetValue<string>() ?? "";
                var args = fn?["arguments"]?.AsObject() ?? new JsonObject();
                toolsUsed.Add(name);
                var result = await ExecuteToolAsync(userId, me, name, args);
                messages.Add(new JsonObject
                {
                    ["role"] = "tool",
                    ["content"] = result
                });
            }
        }

        return new(true, "İşlem tamamlandı ancak nihai özet üretilemedi. Lütfen sorunuzu biraz daha kısa sorar mısınız?", chosenModel, toolsUsed);
    }

    private async Task<AssistantReplyDto> ChatWithoutToolsAsync(
        HttpClient client, string model, UserContext me, string message, List<ChatMessageInput>? history, CancellationToken ct)
    {
        var contextData = await BuildFallbackContextAsync(me);
        var messages = new JsonArray
        {
            Msg("system", $"""
                Sen Sakarya Pati Veteriner Kliniği'nin Türkçe konuşan yardımcı asistanısın.
                Bugün: {DateTime.Today:yyyy-MM-dd}.
                Yalnızca aşağıdaki güncel klinik ve kullanıcı verilerine dayanarak kısa ve doğru cevap ver.
                Veri:
                {contextData}
                """)
        };
        if (history != null)
        {
            foreach (var h in history.TakeLast(6))
                if (h.Role is "user" or "assistant" && !string.IsNullOrWhiteSpace(h.Content))
                    messages.Add(Msg(h.Role, h.Content));
        }
        messages.Add(Msg("user", message));

        var payload = new JsonObject { ["model"] = model, ["stream"] = false, ["messages"] = messages };
        using var body = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
        using var resp = await client.PostAsync($"{BaseUrl}/api/chat", body, ct);
        var raw = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            return new(false, "", model, [], $"Ollama hatası ({(int)resp.StatusCode}): {raw}");

        var content = JsonNode.Parse(raw)?["message"]?["content"]?.GetValue<string>() ?? "";
        return new(true, content.Trim(), model, ["baglam_ozeti"]);
    }

    private async Task<string> BuildFallbackContextAsync(UserContext me)
    {
        var svcs = await db.ClinicServices.Include(s => s.Clinic).OrderBy(s => s.Name)
            .Select(s => new { s.Id, s.Name, s.DurationMinutes, s.Price, Clinic = s.Clinic!.Name }).ToListAsync();
        var myPets = await pets.ListAsync(me);
        var schedules = new List<object>();
        foreach (var p in myPets)
        {
            var r = await vacc.GetScheduleAsync(p.Id, me);
            if (r.Success) schedules.Add(r.Data!);
        }
        var myAppts = await appts.ListAsync(me);
        return JsonSerializer.Serialize(new { Hizmetler = svcs, Hayvanlar = myPets.Select(p => new { p.Id, p.Name, p.Species, p.Breed, p.Weight }), AsiTakvimi = schedules, Randevular = myAppts }, JsonOpts);
    }

    private async Task<string> ExecuteToolAsync(string userId, UserContext me, string name, JsonObject args)
    {
        try
        {
            switch (name)
            {
                case "hizmetler":
                    var svcs = await db.ClinicServices.OrderBy(s => s.Name)
                        .Select(s => new { s.Id, s.Name, s.DurationMinutes, s.Price, Clinic = s.Clinic!.Name }).ToListAsync();
                    return JsonSerializer.Serialize(svcs, JsonOpts);

                case "hayvanlarim":
                    var myPets = (await pets.ListAsync(me))
                        .Select(p => new { p.Id, p.Name, p.Species, p.Breed, p.Weight, BirthDate = p.BirthDate.ToString("yyyy-MM-dd") });
                    return JsonSerializer.Serialize(myPets, JsonOpts);

                case "uygun_saatler":
                    var hizmetId = GetInt(args, "hizmetId");
                    var tarih = args["tarih"]?.ToString() ?? "";
                    if (hizmetId <= 0 || !DateTime.TryParse(tarih, out var date))
                        return "Geçersiz parametre: hizmetId ve yyyy-MM-dd formatında tarih gerekli.";
                    var list = await appts.GetAvailableAsync(hizmetId, date);
                    return list.Count == 0 ? "Bu tarihte uygun hekim veya boş saat yok." : JsonSerializer.Serialize(list, JsonOpts);

                case "asi_takvimi":
                    var hayvanAdi = args["hayvanAdi"]?.ToString() ?? "";
                    var vr = await vacc.GetScheduleByNameAsync(userId, hayvanAdi);
                    return vr.Success ? JsonSerializer.Serialize(vr.Data, JsonOpts) : (vr.Error ?? "Bulunamadı.");

                case "randevularim":
                    return JsonSerializer.Serialize(await appts.ListAsync(me), JsonOpts);

                case "randevu_olustur":
                    var petName = args["hayvanAdi"]?.ToString() ?? "";
                    var pet = await pets.FindByNameAsync(userId, petName);
                    if (pet == null) return $"'{petName}' adında size ait bir evcil hayvan bulunamadı.";
                    var svcId = GetInt(args, "hizmetId");
                    var vetId = GetInt(args, "veterinerId");
                    var bas = args["baslangic"]?.ToString() ?? "";
                    if (!DateTime.TryParse(bas, out var start)) return "Başlangıç zamanı geçersiz (yyyy-MM-ddTHH:mm olmalı).";
                    var cr = await appts.CreateAsync(userId, new CreateAppointmentDto { PetId = pet.Id, ServiceId = svcId, VeterinarianId = vetId, StartTime = start });
                    return cr.Success ? "Randevu oluşturuldu (onay bekliyor): " + JsonSerializer.Serialize(cr.Data, JsonOpts) : "Randevu oluşturulamadı: " + cr.Error;

                default:
                    return $"Bilinmeyen araç: {name}";
            }
        }
        catch (Exception ex)
        {
            return $"Araç çalıştırılırken hata oluştu: {ex.Message}";
        }
    }

    private string ResolveModel(string? requested, List<string> available)
    {
        if (!string.IsNullOrWhiteSpace(requested) && available.Contains(requested)) return requested;
        var exact = available.FirstOrDefault(m => string.Equals(m, ConfiguredModel, StringComparison.OrdinalIgnoreCase));
        if (exact != null) return exact;
        var prefix = available.FirstOrDefault(m => m.StartsWith(ConfiguredModel + ":", StringComparison.OrdinalIgnoreCase));
        return prefix ?? available[0];
    }

    private static int GetInt(JsonObject obj, string key)
    {
        if (!obj.TryGetPropertyValue(key, out var node) || node == null) return 0;
        return int.TryParse(node.ToString(), out var v) ? v : 0;
    }

    private static JsonObject Msg(string role, string content) => new() { ["role"] = role, ["content"] = content };

    private static JsonArray BuildTools() => new()
    {
        Tool("hizmetler", "Kliniğin sunduğu hizmetleri (id, ad, süre, ücret) listeler.", new JsonObject()),
        Tool("hayvanlarim", "Giriş yapmış kullanıcının evcil hayvanlarını listeler.", new JsonObject()),
        Tool("uygun_saatler", "Belirli bir hizmet ve tarih için uygun veteriner hekimleri ve boş saatleri listeler.", new JsonObject
        {
            ["hizmetId"] = new JsonObject { ["type"] = "integer", ["description"] = "Hizmet id" },
            ["tarih"] = new JsonObject { ["type"] = "string", ["description"] = "Tarih (yyyy-MM-dd)" }
        }, "hizmetId", "tarih"),
        Tool("asi_takvimi", "Evcil hayvanın geçmiş ve yaklaşan aşılarını döndürür.", new JsonObject
        {
            ["hayvanAdi"] = new JsonObject { ["type"] = "string", ["description"] = "Evcil hayvan adı, örn. Pamuk" }
        }, "hayvanAdi"),
        Tool("randevularim", "Kullanıcının randevularını listeler.", new JsonObject()),
        Tool("randevu_olustur", "Kullanıcı için 'Bekliyor' durumunda yeni randevu oluşturur.", new JsonObject
        {
            ["hayvanAdi"] = new JsonObject { ["type"] = "string", ["description"] = "Evcil hayvan adı" },
            ["hizmetId"] = new JsonObject { ["type"] = "integer", ["description"] = "Hizmet id" },
            ["veterinerId"] = new JsonObject { ["type"] = "integer", ["description"] = "Veteriner id" },
            ["baslangic"] = new JsonObject { ["type"] = "string", ["description"] = "Başlangıç zamanı (yyyy-MM-ddTHH:mm)" }
        }, "hayvanAdi", "hizmetId", "veterinerId", "baslangic")
    };

    private static JsonObject Tool(string name, string description, JsonObject properties, params string[] required) => new()
    {
        ["type"] = "function",
        ["function"] = new JsonObject
        {
            ["name"] = name,
            ["description"] = description,
            ["parameters"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = properties,
                ["required"] = new JsonArray(required.Select(r => JsonValue.Create(r)!).ToArray())
            }
        }
    };
}
