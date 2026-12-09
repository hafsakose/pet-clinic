using Microsoft.EntityFrameworkCore;
using VetClinic.Data;
using VetClinic.Models;

namespace VetClinic.Services;

public interface IAppointmentService
{
    Task<List<AvailableVetDto>> GetAvailableAsync(int serviceId, DateTime date);
    Task<Result<AppointmentDto>> CreateAsync(string ownerId, CreateAppointmentDto dto);
    Task<Result<AppointmentDto>> RescheduleAsync(int id, UserContext u, int vetId, DateTime start);
    Task<Result<AppointmentDto>> SetStatusAsync(int id, UserContext u, AppointmentStatus status);
    Task<Result<AppointmentDto>> CompleteAsync(int id, UserContext u, string note);
    Task<List<AppointmentDto>> ListAsync(UserContext u);
    Task<AppointmentDto?> GetAsync(int id, UserContext u);
    Task<Result<bool>> DeleteAsync(int id, UserContext u);
}

public class AppointmentService(AppDbContext db) : IAppointmentService
{
    private const int StepMinutes = 15;

    private IQueryable<Appointment> Scope(UserContext u)
    {
        var q = db.Appointments.Include(a => a.Pet).ThenInclude(p => p!.Owner).Include(a => a.Service).Include(a => a.Veterinarian).AsQueryable();
        if (u.IsAdmin) return q;
        if (u.IsVet) return q.Where(a => a.Veterinarian!.UserId == u.UserId);
        return q.Where(a => a.Pet!.OwnerId == u.UserId);
    }

    private static AppointmentDto Map(Appointment a) => new(a.Id, a.PetId, a.Pet?.Name ?? "", a.Pet?.Owner?.FullName ?? "",
        a.ServiceId, a.Service?.Name ?? "", a.VeterinarianId, a.Veterinarian?.FullName ?? "", a.StartTime, a.EndTime,
        a.DurationMinutes, a.Price, a.Status.ToString(), a.ExaminationNote);

    private Task<Veterinarian?> LoadVet(int id) => db.Veterinarians.Include(v => v.Clinic).Include(v => v.Services)
        .Include(v => v.Availabilities).FirstOrDefaultAsync(v => v.Id == id);

    /// <summary>Tüm çakışma/müsaitlik kuralları burada; MVC, REST ve MCP aynı metodu kullanır.</summary>
    private async Task<string?> ValidateSlotAsync(Veterinarian vet, ClinicService svc, int petId, DateTime start, int? excludeId)
    {
        if (start <= DateTime.Now) return "Geçmiş bir zamana randevu alınamaz.";
        if (vet.ClinicId != svc.ClinicId || vet.Services.All(s => s.Id != svc.Id)) return "Seçilen hekim bu hizmeti vermiyor.";
        var end = start.AddMinutes(svc.DurationMinutes);
        if (end.Date != start.Date) return "Randevu gün sınırını aşamaz.";
        var st = TimeOnly.FromDateTime(start); var en = TimeOnly.FromDateTime(end);
        var clinic = vet.Clinic!;
        if (st < clinic.OpenTime || en > clinic.CloseTime)
            return $"Klinik çalışma saatleri {clinic.OpenTime:HH\\:mm}-{clinic.CloseTime:HH\\:mm}; {svc.DurationMinutes} dk'lık hizmet bu saatlere sığmıyor.";
        if (!vet.Availabilities.Any(a => a.DayOfWeek == start.DayOfWeek && a.StartTime <= st && a.EndTime >= en))
            return $"{vet.FullName} bu gün/saat aralığında ({st:HH\\:mm}-{en:HH\\:mm}) müsait değil.";
        var vetBusy = await db.Appointments.AnyAsync(a => a.VeterinarianId == vet.Id && (excludeId == null || a.Id != excludeId)
            && a.Status != AppointmentStatus.Reddedildi && start < a.EndTime && end > a.StartTime);
        if (vetBusy) return "Hekimin bu saat aralığında başka bir randevusu var (hizmet süresi dahil çakışma).";
        var petBusy = await db.Appointments.AnyAsync(a => a.PetId == petId && (excludeId == null || a.Id != excludeId)
            && a.Status != AppointmentStatus.Reddedildi && start < a.EndTime && end > a.StartTime);
        if (petBusy) return "Bu evcil hayvanın aynı saat aralığında başka bir randevusu var.";
        return null;
    }

    public async Task<List<AvailableVetDto>> GetAvailableAsync(int serviceId, DateTime date)
    {
        var svc = await db.ClinicServices.FindAsync(serviceId);
        if (svc == null) return new();
        var vets = await db.Veterinarians.Include(v => v.Clinic).Include(v => v.Availabilities)
            .Where(v => v.Services.Any(s => s.Id == serviceId)).OrderBy(v => v.FullName).ToListAsync();
        var ids = vets.Select(v => v.Id).ToList();
        var dayStart = date.Date; var dayEnd = dayStart.AddDays(1);
        var busy = await db.Appointments.Where(a => ids.Contains(a.VeterinarianId) && a.Status != AppointmentStatus.Reddedildi
            && a.StartTime >= dayStart && a.StartTime < dayEnd).Select(a => new { a.VeterinarianId, a.StartTime, a.EndTime }).ToListAsync();

        var dur = TimeSpan.FromMinutes(svc.DurationMinutes);
        var result = new List<AvailableVetDto>();
        foreach (var vet in vets)
        {
            var slots = new SortedSet<string>();
            foreach (var av in vet.Availabilities.Where(a => a.DayOfWeek == dayStart.DayOfWeek))
            {
                var from = TimeSpan.FromTicks(Math.Max(av.StartTime.Ticks, vet.Clinic!.OpenTime.Ticks));
                var to = TimeSpan.FromTicks(Math.Min(av.EndTime.Ticks, vet.Clinic.CloseTime.Ticks));
                for (var t = from; t + dur <= to; t += TimeSpan.FromMinutes(StepMinutes))
                {
                    var s = dayStart + t; var e = s + dur;
                    if (s <= DateTime.Now) continue;
                    if (busy.Any(b => b.VeterinarianId == vet.Id && s < b.EndTime && e > b.StartTime)) continue;
                    slots.Add(s.ToString("HH:mm"));
                }
            }
            if (slots.Count > 0) result.Add(new AvailableVetDto(vet.Id, vet.FullName, slots.ToList()));
        }
        return result;
    }

    public async Task<Result<AppointmentDto>> CreateAsync(string ownerId, CreateAppointmentDto dto)
    {
        if (dto.StartTime == null) return Result<AppointmentDto>.Fail("Randevu saati zorunludur.");
        var pet = await db.Pets.FirstOrDefaultAsync(p => p.Id == dto.PetId && p.OwnerId == ownerId);
        if (pet == null) return Result<AppointmentDto>.Fail("Evcil hayvan bulunamadı.", 404);
        var svc = await db.ClinicServices.FindAsync(dto.ServiceId);
        if (svc == null) return Result<AppointmentDto>.Fail("Hizmet bulunamadı.", 404);
        var vet = await LoadVet(dto.VeterinarianId);
        if (vet == null) return Result<AppointmentDto>.Fail("Hekim bulunamadı.", 404);

        var start = dto.StartTime.Value;
        start = new DateTime(start.Year, start.Month, start.Day, start.Hour, start.Minute, 0);
        var err = await ValidateSlotAsync(vet, svc, pet.Id, start, null);
        if (err != null) return Result<AppointmentDto>.Fail(err);

        var a = new Appointment
        {
            PetId = pet.Id, ServiceId = svc.Id, VeterinarianId = vet.Id, StartTime = start,
            EndTime = start.AddMinutes(svc.DurationMinutes), DurationMinutes = svc.DurationMinutes, Price = svc.Price,
            Status = AppointmentStatus.Bekliyor
        };
        db.Appointments.Add(a);
        await db.SaveChangesAsync();
        return Result<AppointmentDto>.Ok((await GetAsync(a.Id, new UserContext(ownerId, false, false)))!);
    }

    public async Task<Result<AppointmentDto>> RescheduleAsync(int id, UserContext u, int vetId, DateTime start)
    {
        if (u.IsVet && !u.IsAdmin) return Result<AppointmentDto>.Fail("Yetkiniz yok.", 403);
        var a = await Scope(u).FirstOrDefaultAsync(x => x.Id == id);
        if (a == null) return Result<AppointmentDto>.Fail("Randevu bulunamadı.", 404);
        if (a.Status != AppointmentStatus.Bekliyor) return Result<AppointmentDto>.Fail("Yalnızca 'Bekliyor' durumundaki randevular düzenlenebilir.");
        var vet = await LoadVet(vetId);
        if (vet == null) return Result<AppointmentDto>.Fail("Hekim bulunamadı.", 404);
        start = new DateTime(start.Year, start.Month, start.Day, start.Hour, start.Minute, 0);
        var err = await ValidateSlotAsync(vet, a.Service!, a.PetId, start, a.Id);
        if (err != null) return Result<AppointmentDto>.Fail(err);
        a.VeterinarianId = vet.Id; a.StartTime = start; a.EndTime = start.AddMinutes(a.DurationMinutes);
        await db.SaveChangesAsync();
        return Result<AppointmentDto>.Ok(Map(a));
    }

    public async Task<Result<AppointmentDto>> SetStatusAsync(int id, UserContext u, AppointmentStatus status)
    {
        if (!u.IsAdmin && !u.IsVet) return Result<AppointmentDto>.Fail("Randevuları yalnızca admin veya ilgili veteriner onaylayabilir/reddedebilir.", 403);
        if (status != AppointmentStatus.Onaylandi && status != AppointmentStatus.Reddedildi) return Result<AppointmentDto>.Fail("Geçersiz durum.");
        var a = await Scope(u).FirstOrDefaultAsync(x => x.Id == id);
        if (a == null) return Result<AppointmentDto>.Fail("Randevu bulunamadı.", 404);
        if (a.Status != AppointmentStatus.Bekliyor) return Result<AppointmentDto>.Fail("Yalnızca 'Bekliyor' durumundaki randevular işlenebilir.");
        a.Status = status;
        await db.SaveChangesAsync();
        return Result<AppointmentDto>.Ok(Map(a));
    }

    public async Task<Result<AppointmentDto>> CompleteAsync(int id, UserContext u, string note)
    {
        if (!u.IsAdmin && !u.IsVet) return Result<AppointmentDto>.Fail("Muayene notunu yalnızca veteriner girebilir.", 403);
        if (string.IsNullOrWhiteSpace(note)) return Result<AppointmentDto>.Fail("Muayene notu boş olamaz.");
        var a = await Scope(u).FirstOrDefaultAsync(x => x.Id == id);
        if (a == null) return Result<AppointmentDto>.Fail("Randevu bulunamadı.", 404);
        if (a.Status != AppointmentStatus.Onaylandi) return Result<AppointmentDto>.Fail("Yalnızca onaylanmış randevular tamamlanabilir.");
        a.ExaminationNote = note.Trim(); a.Status = AppointmentStatus.Tamamlandi;
        await db.SaveChangesAsync();
        return Result<AppointmentDto>.Ok(Map(a));
    }

    public async Task<List<AppointmentDto>> ListAsync(UserContext u) =>
        (await Scope(u).OrderByDescending(a => a.StartTime).ToListAsync()).Select(Map).ToList();

    public async Task<AppointmentDto?> GetAsync(int id, UserContext u)
    {
        var a = await Scope(u).FirstOrDefaultAsync(x => x.Id == id);
        return a == null ? null : Map(a);
    }

    public async Task<Result<bool>> DeleteAsync(int id, UserContext u)
    {
        if (u.IsVet && !u.IsAdmin) return Result<bool>.Fail("Yetkiniz yok.", 403);
        var a = await Scope(u).FirstOrDefaultAsync(x => x.Id == id);
        if (a == null) return Result<bool>.Fail("Randevu bulunamadı.", 404);
        if (!u.IsAdmin && a.Status != AppointmentStatus.Bekliyor) return Result<bool>.Fail("Yalnızca 'Bekliyor' durumundaki randevu silinebilir.");
        db.Appointments.Remove(a);
        await db.SaveChangesAsync();
        return Result<bool>.Ok(true);
    }
}
