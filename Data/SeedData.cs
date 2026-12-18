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

        var oldAdmin = await users.FindByEmailAsync("admin@vetklinik.com")
                       ?? await users.FindByEmailAsync("ogrencinumarasi@sakarya.edu.tr");
        if (oldAdmin != null && !string.Equals(oldAdmin.Email, adminEmail, StringComparison.OrdinalIgnoreCase)
            && await users.FindByEmailAsync(adminEmail) == null)
        {
            oldAdmin.Email = adminEmail;
            oldAdmin.UserName = adminEmail;
            await users.UpdateAsync(oldAdmin);
        }

        var adminUser = await EnsureUser(users, adminEmail, "Sistem Yöneticisi", adminPwd, "Admin");
        if (!await users.CheckPasswordAsync(adminUser, adminPwd))
        {
            var token = await users.GeneratePasswordResetTokenAsync(adminUser);
            await users.ResetPasswordAsync(adminUser, token, adminPwd);
        }

        if (await db.Clinics.AnyAsync())
        {
            await SeedSampleAppointmentsAsync(db);
            return;
        }

        var clinic = new Clinic { Name = "Pati Veteriner Kliniği", Address = "Beşiktaş / İstanbul", OpenTime = new(9, 0), CloseTime = new(18, 0) };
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

        var vetUser = await EnsureUser(users, "vet@vetklinik.com", "Dr. Zeynep Arslan", "vet", "Veteriner");
        var vet = new Veterinarian { Clinic = clinic, UserId = vetUser.Id, FullName = "Dr. Zeynep Arslan", Services = services.ToList(), Specialties = specs.Take(3).ToList() };
        var vet2User = await EnsureUser(users, "vet2@vetklinik.com", "Dr. Kerem Yıldız", "vet", "Veteriner");
        var vet2 = new Veterinarian { Clinic = clinic, UserId = vet2User.Id, FullName = "Dr. Kerem Yıldız", Services = services.Take(2).Append(services[4]).ToList(), Specialties = specs.Skip(1).ToList() };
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

        await SeedSampleAppointmentsAsync(db, pet, services, vet, vet2);
    }

    public static async Task SeedSampleAppointmentsAsync(AppDbContext db, Pet? pet = null, ClinicService[]? services = null, Veterinarian? vet = null, Veterinarian? vet2 = null)
    {
        if (await db.Appointments.AnyAsync()) return;
        pet ??= await db.Pets.OrderBy(p => p.Id).FirstOrDefaultAsync();
        if (pet == null) return;
        services ??= await db.ClinicServices.OrderBy(s => s.Id).ToArrayAsync();
        var vets = await db.Veterinarians.OrderBy(v => v.Id).ToListAsync();
        vet ??= vets.FirstOrDefault();
        vet2 ??= vets.Skip(1).FirstOrDefault() ?? vet;
        if (vet == null || services.Length == 0) return;

        static DateTime NextWeekday(DateTime from, int minDaysAhead)
        {
            var d = from.Date.AddDays(minDaysAhead);
            while (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) d = d.AddDays(1);
            return d;
        }

        var pastDay = DateTime.Today.AddDays(-7);
        while (pastDay.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) pastDay = pastDay.AddDays(-1);
        var nextDay1 = NextWeekday(DateTime.Today, 1);
        var nextDay2 = NextWeekday(nextDay1, 1);

        var muayene = services.FirstOrDefault(s => s.Name == "Muayene") ?? services[0];
        var asi = services.FirstOrDefault(s => s.Name == "Aşı") ?? services[0];
        var bakim = services.FirstOrDefault(s => s.Name.Contains("Bakım")) ?? services[0];

        db.Appointments.AddRange(
            new Appointment
            {
                PetId = pet.Id,
                ServiceId = muayene.Id,
                VeterinarianId = vet.Id,
                StartTime = pastDay.AddHours(10),
                EndTime = pastDay.AddHours(10).AddMinutes(muayene.DurationMinutes),
                DurationMinutes = muayene.DurationMinutes,
                Price = muayene.Price,
                Status = AppointmentStatus.Tamamlandi,
                ExaminationNote = "Genel durum iyi, ateş normal (38.4°C). Diş taşı kontrolü yapıldı, yıllık karma aşı hatırlatıldı."
            },
            new Appointment
            {
                PetId = pet.Id,
                ServiceId = asi.Id,
                VeterinarianId = vet2!.Id,
                StartTime = nextDay1.AddHours(11),
                EndTime = nextDay1.AddHours(11).AddMinutes(asi.DurationMinutes),
                DurationMinutes = asi.DurationMinutes,
                Price = asi.Price,
                Status = AppointmentStatus.Onaylandi
            },
            new Appointment
            {
                PetId = pet.Id,
                ServiceId = bakim.Id,
                VeterinarianId = vet.Id,
                StartTime = nextDay2.AddHours(14).AddMinutes(30),
                EndTime = nextDay2.AddHours(14).AddMinutes(30 + bakim.DurationMinutes),
                DurationMinutes = bakim.DurationMinutes,
                Price = bakim.Price,
                Status = AppointmentStatus.Bekliyor
            }
        );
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
