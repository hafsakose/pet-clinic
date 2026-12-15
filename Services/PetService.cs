using Microsoft.EntityFrameworkCore;
using VetClinic.Data;
using VetClinic.Models;

namespace VetClinic.Services;

public interface IPetService
{
    IQueryable<Pet> Query(UserContext u);
    Task<List<Pet>> ListAsync(UserContext u);
    Task<Pet?> GetAsync(int id, UserContext u);
    Task<Pet?> FindByNameAsync(string ownerId, string name);
    Task<Pet> CreateAsync(string ownerId, Pet pet);
    Task<Result<Pet>> UpdateAsync(UserContext u, Pet changes);
    Task<Result<bool>> DeleteAsync(UserContext u, int id);
}

public class PetService(AppDbContext db) : IPetService
{
    /// <summary>Erişim kuralı tek yerde: Admin hepsi, Veteriner randevusu olan hayvanlar, Üye yalnızca kendisininkiler.</summary>
    public IQueryable<Pet> Query(UserContext u)
    {
        if (u.IsAdmin) return db.Pets;
        if (u.IsVet) return db.Pets.Where(p => p.Appointments.Any(a => a.Veterinarian!.UserId == u.UserId));
        return db.Pets.Where(p => p.OwnerId == u.UserId);
    }

    public Task<List<Pet>> ListAsync(UserContext u) =>
        Query(u).Include(p => p.Owner).OrderBy(p => p.Name).ToListAsync();

    public Task<Pet?> GetAsync(int id, UserContext u) =>
        Query(u)
            .Include(p => p.Owner)
            .Include(p => p.Vaccinations)
            .Include(p => p.Appointments).ThenInclude(a => a.Service)
            .Include(p => p.Appointments).ThenInclude(a => a.Veterinarian)
            .FirstOrDefaultAsync(p => p.Id == id);

    public async Task<Pet?> FindByNameAsync(string ownerId, string name)
    {
        var list = await db.Pets.Where(p => p.OwnerId == ownerId).ToListAsync();
        return list.FirstOrDefault(p => string.Equals(p.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public async Task<Pet> CreateAsync(string ownerId, Pet pet)
    {
        pet.OwnerId = ownerId;
        db.Pets.Add(pet);
        await db.SaveChangesAsync();
        return pet;
    }

    public async Task<Result<Pet>> UpdateAsync(UserContext u, Pet c)
    {
        if (u.IsVet && !u.IsAdmin) return Result<Pet>.Fail("Yetkiniz yok.", 403);
        var pet = await Query(u).FirstOrDefaultAsync(p => p.Id == c.Id);
        if (pet == null) return Result<Pet>.Fail("Evcil hayvan bulunamadı.", 404);
        pet.Name = c.Name; pet.Species = c.Species; pet.Breed = c.Breed; pet.BirthDate = c.BirthDate; pet.Weight = c.Weight;
        if (c.PhotoPath != null) pet.PhotoPath = c.PhotoPath;
        await db.SaveChangesAsync();
        return Result<Pet>.Ok(pet);
    }

    public async Task<Result<bool>> DeleteAsync(UserContext u, int id)
    {
        if (u.IsVet && !u.IsAdmin) return Result<bool>.Fail("Yetkiniz yok.", 403);
        var pet = await Query(u).FirstOrDefaultAsync(p => p.Id == id);
        if (pet == null) return Result<bool>.Fail("Evcil hayvan bulunamadı.", 404);
        db.Pets.Remove(pet);
        await db.SaveChangesAsync();
        return Result<bool>.Ok(true);
    }
}
