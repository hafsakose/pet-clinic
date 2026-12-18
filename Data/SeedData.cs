using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using VetClinic.Models;

namespace VetClinic.Data;

public static class SeedData
{
    public static async Task InitializeAsync(IServiceProvider sp, IConfiguration cfg)
    {
        var db = sp.GetRequiredService<AppDbContext>();
        if (db.Database.GetMigrations().Any()) await db.Database.MigrateAsync();
        else await db.Database.EnsureCreatedAsync();

        var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        foreach (var r in new[] { "Admin", "Veteriner", "Uye" })
            if (!await roles.RoleExistsAsync(r)) await roles.CreateAsync(new IdentityRole(r));

        var adminEmail = cfg["Seed:AdminEmail"]!;
        var adminPwd = cfg["Seed:AdminPassword"]!;

        var oldAdmin = await users.FindByEmailAsync("admin@vetklinik.com");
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

        // Uzmanlık alanları
        var specNames = new[] { "Küçük Hayvan", "Egzotik Hayvan", "Cerrahi", "Dermatoloji", "Radyoloji" };
        foreach (var sn in specNames)
            if (!await db.Specialties.AnyAsync(s => s.Name == sn))
                db.Specialties.Add(new Specialty { Name = sn });
        await db.SaveChangesAsync();
        var specs = await db.Specialties.ToListAsync();

        // Klinikler (en az 3 klinik)
        var clinicDefs = new (string Name, string Address, TimeOnly Open, TimeOnly Close)[]
        {
            ("Pat Pat Veteriner Kliniği", "Beşiktaş / İstanbul", new(9, 0), new(18, 0)),
            ("Pixel Pati Hayvan Hastanesi", "Kadıköy / İstanbul", new(8, 30), new(20, 0)),
            ("Mavi Pati Vet Merkezi", "Çankaya / Ankara", new(9, 0), new(19, 0))
        };

        var clinics = new List<Clinic>();
        foreach (var (name, addr, open, close) in clinicDefs)
        {
            var c = await db.Clinics.FirstOrDefaultAsync(x => x.Name == name);
            if (c == null)
            {
                c = new Clinic { Name = name, Address = addr, OpenTime = open, CloseTime = close };
                db.Clinics.Add(c);
                await db.SaveChangesAsync();
            }
            clinics.Add(c);
        }

        // Tedavi / Hizmetler (düşürülmüş fiyatlar + MR ve Röntgen)
        var serviceTemplates = new (string Name, int Duration, decimal Price)[]
        {
            ("Muayene", 30, 250),
            ("Aşı", 15, 180),
            ("Kısırlaştırma", 90, 1650),
            ("Diş Temizliği", 60, 850),
            ("Tıraş ve Bakım", 45, 320),
            ("Röntgen", 20, 450),
            ("MR", 45, 1200)
        };

        foreach (var c in clinics)
        {
            var existingSvcs = await db.ClinicServices.Where(s => s.ClinicId == c.Id).ToListAsync();
            foreach (var (sname, dur, price) in serviceTemplates)
            {
                var sv = existingSvcs.FirstOrDefault(s => s.Name == sname);
                if (sv == null)
                    db.ClinicServices.Add(new ClinicService { ClinicId = c.Id, Name = sname, DurationMinutes = dur, Price = price });
                else
                {
                    sv.DurationMinutes = dur;
                    sv.Price = price;
                }
            }
        }
        await db.SaveChangesAsync();

        // 7 Veteriner Hekim (mevcut 2 + yeni 5 doktor)
        var vetDefs = new (string Email, string FullName, int ClinicIndex, string[] SpecNames)[]
        {
            ("vet@vetklinik.com",  "Dr. Zeynep Arslan", 0, ["Küçük Hayvan", "Egzotik Hayvan", "Cerrahi"]),
            ("vet2@vetklinik.com", "Dr. Kerem Yıldız",  0, ["Egzotik Hayvan", "Cerrahi", "Dermatoloji"]),
            ("vet3@vetklinik.com", "Dr. Elif Şahin",    1, ["Küçük Hayvan", "Dermatoloji"]),
            ("vet4@vetklinik.com", "Dr. Burak Çelik",   1, ["Cerrahi", "Radyoloji"]),
            ("vet5@vetklinik.com", "Dr. Selin Aydın",   2, ["Küçük Hayvan", "Radyoloji"]),
            ("vet6@vetklinik.com", "Dr. Emre Koç",      2, ["Egzotik Hayvan", "Cerrahi"]),
            ("vet7@vetklinik.com", "Dr. Deniz Öztürk",  0, ["Radyoloji", "Küçük Hayvan"])
        };

        Veterinarian? firstVet = null;
        Veterinarian? secondVet = null;

        foreach (var (email, fullName, clinicIdx, vetSpecNames) in vetDefs)
        {
            var user = await EnsureUser(users, email, fullName, "vet", "Veteriner");
            var clinic = clinics[clinicIdx];
            var clinicSvcs = await db.ClinicServices.Where(s => s.ClinicId == clinic.Id).ToListAsync();
            var vetSpecs = specs.Where(s => vetSpecNames.Contains(s.Name)).ToList();

            var vet = await db.Veterinarians
                .Include(v => v.Services)
                .Include(v => v.Specialties)
                .Include(v => v.Availabilities)
                .FirstOrDefaultAsync(v => v.UserId == user.Id);

            if (vet == null)
            {
                vet = new Veterinarian
                {
                    ClinicId = clinic.Id,
                    UserId = user.Id,
                    FullName = fullName,
                    Services = clinicSvcs,
                    Specialties = vetSpecs
                };
                for (var d = DayOfWeek.Monday; d <= DayOfWeek.Friday; d++)
                {
                    vet.Availabilities.Add(new VetAvailability { DayOfWeek = d, StartTime = new(9, 0), EndTime = new(12, 0) });
                    vet.Availabilities.Add(new VetAvailability { DayOfWeek = d, StartTime = new(13, 0), EndTime = new(17, 0) });
                }
                db.Veterinarians.Add(vet);
                await db.SaveChangesAsync();
            }
            else
            {
                // Mevcut hekimlere MR ve Röntgen dahil klinik hizmetlerini ekle
                foreach (var cs in clinicSvcs)
                    if (vet.Services.All(s => s.Id != cs.Id))
                        vet.Services.Add(cs);
                foreach (var spItem in vetSpecs)
                    if (vet.Specialties.All(s => s.Id != spItem.Id))
                        vet.Specialties.Add(spItem);
                await db.SaveChangesAsync();
            }

            firstVet ??= vet;
            if (vet != firstVet && secondVet == null) secondVet = vet;
        }

        var member = await EnsureUser(users, "uye@vetklinik.com", "Deneme Üye", "uye", "Uye");
        if (!await db.Pets.AnyAsync(p => p.OwnerId == member.Id))
        {
            var pet = new Pet { OwnerId = member.Id, Name = "Pamuk", Species = "Kedi", Breed = "Van Kedisi", BirthDate = DateTime.Today.AddYears(-3), Weight = 4.2m };
            pet.Vaccinations.Add(new Vaccination { VaccineName = "Karma Aşı", DateGiven = DateTime.Today.AddMonths(-11), NextDoseDate = DateTime.Today.AddDays(20) });
            pet.Vaccinations.Add(new Vaccination { VaccineName = "Kuduz", DateGiven = DateTime.Today.AddMonths(-6), NextDoseDate = DateTime.Today.AddMonths(6) });
            db.Pets.Add(pet);
            await db.SaveChangesAsync();
        }

        var primarySvcs = await db.ClinicServices.Where(s => s.ClinicId == clinics[0].Id).ToArrayAsync();
        var primaryPet = await db.Pets.OrderBy(p => p.Id).FirstOrDefaultAsync();
        await SeedSampleAppointmentsAsync(db, primaryPet, primarySvcs, firstVet, secondVet);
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
        var rontgen = services.FirstOrDefault(s => s.Name == "Röntgen") ?? services[0];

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
                ServiceId = rontgen.Id,
                VeterinarianId = vet.Id,
                StartTime = nextDay2.AddHours(14).AddMinutes(30),
                EndTime = nextDay2.AddHours(14).AddMinutes(30 + rontgen.DurationMinutes),
                DurationMinutes = rontgen.DurationMinutes,
                Price = rontgen.Price,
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
