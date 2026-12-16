using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using VetClinic.Models;

namespace VetClinic.Data;

public static class SeedData
{
    public static async Task InitializeAsync(IServiceProvider sp, IConfiguration cfg)
    {
        var db = sp.GetRequiredService<AppDbContext>();
        // Migration eklenmişse Migrate, yoksa şemayı doğrudan oluştur.
        if (db.Database.GetMigrations().Any()) await db.Database.MigrateAsync();
        else await db.Database.EnsureCreatedAsync();

        var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        foreach (var r in new[] { "Admin", "Veteriner", "Uye" })
            if (!await roles.RoleExistsAsync(r)) await roles.CreateAsync(new IdentityRole(r));

        var adminEmail = cfg["Seed:AdminEmail"]!;
        var adminPwd = cfg["Seed:AdminPassword"]!;
        var adminUser = await EnsureUser(users, adminEmail, "Sistem Yöneticisi", adminPwd, "Admin");
        if (!await users.CheckPasswordAsync(adminUser, adminPwd))
        {
            var token = await users.GeneratePasswordResetTokenAsync(adminUser);
            await users.ResetPasswordAsync(adminUser, token, adminPwd);
        }
        if (await db.Clinics.AnyAsync()) return;

        var clinic = new Clinic { Name = "Sakarya Pati Veteriner Kliniği", Address = "Serdivan / Sakarya", OpenTime = new(9, 0), CloseTime = new(18, 0) };
        db.Clinics.Add(clinic);
        var services = new[]
        {
            new ClinicService { Clinic = clinic, Name = "Muayene", DurationMinutes = 30, Price = 500 },
            new ClinicService { Clinic = clinic, Name = "Aşı", DurationMinutes = 15, Price = 350 },
            new ClinicService { Clinic = clinic, Name = "Kısırlaştırma", DurationMinutes = 90, Price = 3500 },
            new ClinicService { Clinic = clinic, Name = "Diş Temizliği", DurationMinutes = 60, Price = 1800 },
            new ClinicService { Clinic = clinic, Name = "Tıraş ve Bakım", DurationMinutes = 45, Price = 700 },
        };
        db.ClinicServices.AddRange(services);
        var specs = new[] { "Küçük Hayvan", "Egzotik Hayvan", "Cerrahi", "Dermatoloji" }.Select(n => new Specialty { Name = n }).ToList();
        db.Specialties.AddRange(specs);
        await db.SaveChangesAsync();

        var vetUser = await EnsureUser(users, "vet@vetklinik.com", "Dr. Ayşe Kaya", "vet", "Veteriner");
        var vet = new Veterinarian { Clinic = clinic, UserId = vetUser.Id, FullName = "Dr. Ayşe Kaya", Services = services.ToList(), Specialties = specs.Take(3).ToList() };
        var vet2User = await EnsureUser(users, "vet2@vetklinik.com", "Dr. Mehmet Demir", "vet", "Veteriner");
        var vet2 = new Veterinarian { Clinic = clinic, UserId = vet2User.Id, FullName = "Dr. Mehmet Demir", Services = services.Take(2).Append(services[4]).ToList(), Specialties = specs.Skip(1).ToList() };
        foreach (var v in new[] { vet, vet2 })
            for (var d = DayOfWeek.Monday; d <= DayOfWeek.Friday; d++)
            {
                v.Availabilities.Add(new VetAvailability { DayOfWeek = d, StartTime = new(9, 0), EndTime = new(12, 0) });
                v.Availabilities.Add(new VetAvailability { DayOfWeek = d, StartTime = new(13, 0), EndTime = new(17, 0) });
            }
        db.Veterinarians.AddRange(vet, vet2);

        var member = await EnsureUser(users, "uye@vetklinik.com", "Deneme Üye", "uye", "Uye");
        var pet = new Pet { OwnerId = member.Id, Name = "Pamuk", Species = "Kedi", Breed = "Van Kedisi", BirthDate = DateTime.Today.AddYears(-3), Weight = 4.2m };
        pet.Vaccinations.Add(new Vaccination { VaccineName = "Karma Aşı", DateGiven = DateTime.Today.AddMonths(-11), NextDoseDate = DateTime.Today.AddDays(20) });
        pet.Vaccinations.Add(new Vaccination { VaccineName = "Kuduz", DateGiven = DateTime.Today.AddMonths(-6), NextDoseDate = DateTime.Today.AddMonths(6) });
        db.Pets.Add(pet);
        await db.SaveChangesAsync();
    }

    private static async Task<ApplicationUser> EnsureUser(UserManager<ApplicationUser> um, string email, string name, string pwd, string role)
    {
        var u = await um.FindByEmailAsync(email);
        if (u != null) return u;
        u = new ApplicationUser { UserName = email, Email = email, FullName = name, EmailConfirmed = true };
        var r = await um.CreateAsync(u, pwd);
        if (!r.Succeeded) throw new InvalidOperationException(string.Join("; ", r.Errors.Select(e => e.Description)));
        await um.AddToRoleAsync(u, role);
        return u;
    }
}
