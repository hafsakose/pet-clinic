using Microsoft.EntityFrameworkCore;
using VetClinic.Data;
using VetClinic.Models;

namespace VetClinic.Services;

public interface IVaccinationService
{
    Task<Result<VaccinationScheduleDto>> GetScheduleAsync(int petId, UserContext u);
    Task<Result<VaccinationScheduleDto>> GetScheduleByNameAsync(string ownerId, string petName);
    Task<Vaccination?> GetAsync(int id, UserContext u);
    Task<Result<Vaccination>> CreateAsync(UserContext u, Vaccination v);
    Task<Result<Vaccination>> UpdateAsync(UserContext u, Vaccination v);
    Task<Result<int>> DeleteAsync(UserContext u, int id);
}

public class VaccinationService(AppDbContext db, IPetService pets) : IVaccinationService
{
    public async Task<Result<VaccinationScheduleDto>> GetScheduleAsync(int petId, UserContext u)
    {
        var pet = await pets.Query(u).Include(p => p.Vaccinations).FirstOrDefaultAsync(p => p.Id == petId);
        return pet == null ? Result<VaccinationScheduleDto>.Fail("Evcil hayvan bulunamadı.", 404) : Result<VaccinationScheduleDto>.Ok(Build(pet));
    }

    public async Task<Result<VaccinationScheduleDto>> GetScheduleByNameAsync(string ownerId, string petName)
    {
        var pet = await pets.FindByNameAsync(ownerId, petName);
        if (pet == null) return Result<VaccinationScheduleDto>.Fail($"'{petName}' adında size ait bir evcil hayvan bulunamadı.", 404);
        pet.Vaccinations = await db.Vaccinations.Where(v => v.PetId == pet.Id).ToListAsync();
        return Result<VaccinationScheduleDto>.Ok(Build(pet));
    }

    private static VaccinationScheduleDto Build(Pet pet)
    {
        var history = pet.Vaccinations.OrderByDescending(v => v.DateGiven)
            .Select(v => new VaccinationDto(v.Id, v.VaccineName, v.DateGiven, v.NextDoseDate)).ToList();
        // Her aşı türünün en son kaydına bakılır; sonraki doz tarihi varsa "yaklaşan" sayılır.
        var upcoming = pet.Vaccinations.GroupBy(v => v.VaccineName.ToLower())
            .Select(g => g.OrderByDescending(v => v.DateGiven).First())
            .Where(v => v.NextDoseDate != null)
            .Select(v => new UpcomingVaccinationDto(v.VaccineName, v.NextDoseDate!.Value,
                (v.NextDoseDate.Value.Date - DateTime.Today).Days, v.NextDoseDate.Value.Date < DateTime.Today))
            .OrderBy(x => x.NextDoseDate).ToList();
        return new VaccinationScheduleDto(pet.Id, pet.Name, history, upcoming);
    }

    private async Task<bool> CanManage(UserContext u, int petId) =>
        (u.IsAdmin || u.IsVet) && await pets.Query(u).AnyAsync(p => p.Id == petId);

    public async Task<Vaccination?> GetAsync(int id, UserContext u)
    {
        var v = await db.Vaccinations.FirstOrDefaultAsync(x => x.Id == id);
        return v != null && await CanManage(u, v.PetId) ? v : null;
    }

    private static string? Check(Vaccination v) =>
        v.NextDoseDate != null && v.NextDoseDate.Value.Date < v.DateGiven.Date ? "Sonraki doz tarihi, yapıldığı tarihten önce olamaz." : null;

    public async Task<Result<Vaccination>> CreateAsync(UserContext u, Vaccination v)
    {
        if (!await CanManage(u, v.PetId)) return Result<Vaccination>.Fail("Bu hayvan için aşı kaydı ekleme yetkiniz yok.", 403);
        if (Check(v) is { } err) return Result<Vaccination>.Fail(err);
        db.Vaccinations.Add(v);
        await db.SaveChangesAsync();
        return Result<Vaccination>.Ok(v);
    }

    public async Task<Result<Vaccination>> UpdateAsync(UserContext u, Vaccination c)
    {
        var v = await GetAsync(c.Id, u);
        if (v == null) return Result<Vaccination>.Fail("Aşı kaydı bulunamadı.", 404);
        if (Check(c) is { } err) return Result<Vaccination>.Fail(err);
        v.VaccineName = c.VaccineName; v.DateGiven = c.DateGiven; v.NextDoseDate = c.NextDoseDate;
        await db.SaveChangesAsync();
        return Result<Vaccination>.Ok(v);
    }

    public async Task<Result<int>> DeleteAsync(UserContext u, int id)
    {
        var v = await GetAsync(id, u);
        if (v == null) return Result<int>.Fail("Aşı kaydı bulunamadı.", 404);
        db.Vaccinations.Remove(v);
        await db.SaveChangesAsync();
        return Result<int>.Ok(v.PetId);
    }
}
