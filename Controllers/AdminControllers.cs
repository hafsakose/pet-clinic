using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using VetClinic.Data;
using VetClinic.Models;

namespace VetClinic.Controllers;

[Authorize(Roles = "Admin")]
public class ClinicsController(AppDbContext db) : Controller
{
    public async Task<IActionResult> Index() => View(await db.Clinics.OrderBy(c => c.Name).ToListAsync());
    public IActionResult Create() => View("Form", new Clinic());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind("Name,Address,OpenTime,CloseTime")] Clinic c)
    {
        if (c.OpenTime >= c.CloseTime) ModelState.AddModelError(nameof(c.CloseTime), "Kapanış saati açılıştan sonra olmalıdır.");
        if (!ModelState.IsValid) return View("Form", c);
        db.Add(c); await db.SaveChangesAsync();
        TempData["Ok"] = "Klinik eklendi.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id) => await db.Clinics.FindAsync(id) is { } c ? View("Form", c) : NotFound();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, [Bind("Id,Name,Address,OpenTime,CloseTime")] Clinic c)
    {
        if (id != c.Id) return NotFound();
        var existing = await db.Clinics.FindAsync(id);
        if (existing == null) return NotFound();
        if (c.OpenTime >= c.CloseTime) ModelState.AddModelError(nameof(c.CloseTime), "Kapanış saati açılıştan sonra olmalıdır.");
        if (!ModelState.IsValid) return View("Form", c);
        existing.Name = c.Name;
        existing.Address = c.Address;
        existing.OpenTime = c.OpenTime;
        existing.CloseTime = c.CloseTime;
        await db.SaveChangesAsync();
        TempData["Ok"] = "Klinik güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var c = await db.Clinics.FindAsync(id);
        if (c == null) return NotFound();
        try { db.Remove(c); await db.SaveChangesAsync(); TempData["Ok"] = "Klinik silindi."; }
        catch (DbUpdateException) { TempData["Error"] = "Bu kliniğe bağlı hekim/randevu kayıtları olduğu için silinemedi."; }
        return RedirectToAction(nameof(Index));
    }
}

[Authorize(Roles = "Admin")]
public class ServicesController(AppDbContext db) : Controller
{
    private async Task Lists(int? clinicId = null) => ViewBag.Clinics = new SelectList(await db.Clinics.OrderBy(c => c.Name).ToListAsync(), "Id", "Name", clinicId);

    public async Task<IActionResult> Index() => View(await db.ClinicServices.Include(s => s.Clinic).OrderBy(s => s.Clinic!.Name).ThenBy(s => s.Name).ToListAsync());
    public async Task<IActionResult> Create() { await Lists(); return View("Form", new ClinicService()); }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind("ClinicId,Name,DurationMinutes,Price")] ClinicService s)
    {
        if (!await db.Clinics.AnyAsync(c => c.Id == s.ClinicId)) ModelState.AddModelError(nameof(s.ClinicId), "Klinik seçiniz.");
        if (!ModelState.IsValid) { await Lists(s.ClinicId); return View("Form", s); }
        db.Add(s); await db.SaveChangesAsync();
        TempData["Ok"] = "Hizmet eklendi.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id)
    {
        var s = await db.ClinicServices.FindAsync(id);
        if (s == null) return NotFound();
        await Lists(s.ClinicId); return View("Form", s);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, [Bind("Id,ClinicId,Name,DurationMinutes,Price")] ClinicService s)
    {
        if (id != s.Id) return NotFound();
        var existing = await db.ClinicServices.FindAsync(id);
        if (existing == null) return NotFound();
        if (!await db.Clinics.AnyAsync(c => c.Id == s.ClinicId)) ModelState.AddModelError(nameof(s.ClinicId), "Klinik seçiniz.");
        if (!ModelState.IsValid) { await Lists(s.ClinicId); return View("Form", s); }
        existing.ClinicId = s.ClinicId;
        existing.Name = s.Name;
        existing.DurationMinutes = s.DurationMinutes;
        existing.Price = s.Price;
        await db.SaveChangesAsync();
        TempData["Ok"] = "Hizmet güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var s = await db.ClinicServices.FindAsync(id);
        if (s == null) return NotFound();
        try { db.Remove(s); await db.SaveChangesAsync(); TempData["Ok"] = "Hizmet silindi."; }
        catch (DbUpdateException) { TempData["Error"] = "Bu hizmete ait randevular olduğu için silinemedi."; }
        return RedirectToAction(nameof(Index));
    }
}

[Authorize(Roles = "Admin")]
public class VeterinariansController(AppDbContext db, UserManager<ApplicationUser> um) : Controller
{
    private async Task Lists(VetFormVm vm)
    {
        ViewBag.Clinics = new SelectList(await db.Clinics.OrderBy(c => c.Name).ToListAsync(), "Id", "Name", vm.ClinicId);
        ViewBag.Specialties = (await db.Specialties.OrderBy(s => s.Name).ToListAsync()).Select(s => new SelectListItem(s.Name, s.Id.ToString(), vm.SpecialtyIds.Contains(s.Id))).ToList();
        var allSvcs = await db.ClinicServices.Include(s => s.Clinic).OrderBy(s => s.Clinic!.Name).ThenBy(s => s.Name).ToListAsync();
        ViewBag.AllSvcs = allSvcs;
    }

    public async Task<IActionResult> Index() => View(await db.Veterinarians.Include(v => v.Clinic).Include(v => v.Specialties).Include(v => v.Services).Include(v => v.User).OrderBy(v => v.FullName).ToListAsync());

    public async Task<IActionResult> Create() { var vm = new VetFormVm(); await Lists(vm); return View("Form", vm); }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(VetFormVm vm)
    {
        if (ModelState.IsValid && await um.FindByEmailAsync(vm.Email) != null) ModelState.AddModelError(nameof(vm.Email), "Bu e-posta zaten kayıtlı.");
        if (!ModelState.IsValid) { await Lists(vm); return View("Form", vm); }
        var user = new ApplicationUser { UserName = vm.Email, Email = vm.Email, FullName = vm.FullName, EmailConfirmed = true };
        var r = await um.CreateAsync(user, vm.Password);
        if (!r.Succeeded) { foreach (var e in r.Errors) ModelState.AddModelError("", e.Description); await Lists(vm); return View("Form", vm); }
        await um.AddToRoleAsync(user, "Veteriner");
        var vet = new Veterinarian { UserId = user.Id, FullName = vm.FullName, ClinicId = vm.ClinicId };
        await Apply(vet, vm);
        db.Add(vet); await db.SaveChangesAsync();
        TempData["Ok"] = $"{vm.FullName} eklendi.";
        return RedirectToAction(nameof(Index));
    }

    private async Task Apply(Veterinarian vet, VetFormVm vm)
    {
        vet.FullName = vm.FullName; vet.ClinicId = vm.ClinicId;
        vet.Specialties = await db.Specialties.Where(s => vm.SpecialtyIds.Contains(s.Id)).ToListAsync();
        // yalnızca seçilen kliniğe ait hizmetler atanabilir
        vet.Services = await db.ClinicServices.Where(s => vm.ServiceIds.Contains(s.Id) && s.ClinicId == vm.ClinicId).ToListAsync();
    }

    public async Task<IActionResult> Edit(int id)
    {
        var v = await db.Veterinarians.Include(x => x.User).Include(x => x.Specialties).Include(x => x.Services).FirstOrDefaultAsync(x => x.Id == id);
        if (v == null) return NotFound();
        var vm = new VetFormVm { Id = v.Id, FullName = v.FullName, ClinicId = v.ClinicId, Email = v.User?.Email ?? "-", Password = "---",
            SpecialtyIds = v.Specialties.Select(s => s.Id).ToList(), ServiceIds = v.Services.Select(s => s.Id).ToList() };
        await Lists(vm); return View("Form", vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, VetFormVm vm)
    {
        ModelState.Remove(nameof(vm.Email)); ModelState.Remove(nameof(vm.Password));
        var v = await db.Veterinarians.Include(x => x.User).Include(x => x.Specialties).Include(x => x.Services).FirstOrDefaultAsync(x => x.Id == id);
        if (v == null) return NotFound();
        if (!ModelState.IsValid) { vm.Id = id; vm.Email = v.User?.Email ?? "-"; await Lists(vm); return View("Form", vm); }
        await Apply(v, vm);
        if (v.User != null) v.User.FullName = vm.FullName;
        await db.SaveChangesAsync();
        TempData["Ok"] = "Veteriner hekim güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var v = await db.Veterinarians.FindAsync(id);
        if (v == null) return NotFound();
        try
        {
            db.Remove(v); await db.SaveChangesAsync();
            var u = await um.FindByIdAsync(v.UserId); if (u != null) await um.DeleteAsync(u);
            TempData["Ok"] = "Veteriner hekim silindi.";
        }
        catch (DbUpdateException) { TempData["Error"] = "Bu hekime ait randevular olduğu için silinemedi."; }
        return RedirectToAction(nameof(Index));
    }

    // --- Müsaitlik saatleri ---
    public async Task<IActionResult> Availability(int id)
    {
        var v = await db.Veterinarians.Include(x => x.Clinic).Include(x => x.Availabilities).FirstOrDefaultAsync(x => x.Id == id);
        return v == null ? NotFound() : View(v);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AddAvailability(int id, DayOfWeek day, TimeOnly start, TimeOnly end)
    {
        var vet = await db.Veterinarians.Include(v => v.Clinic).FirstOrDefaultAsync(v => v.Id == id);
        if (vet == null) return NotFound();
        if (start >= end) TempData["Error"] = "Bitiş saati başlangıçtan sonra olmalıdır.";
        else if (vet.Clinic != null && (start < vet.Clinic.OpenTime || end > vet.Clinic.CloseTime))
            TempData["Error"] = $"Müsaitlik aralığı klinik çalışma saatleri ({vet.Clinic.OpenTime:HH\\:mm}-{vet.Clinic.CloseTime:HH\\:mm}) içinde olmalıdır.";
        else
        {
            var sameDay = await db.VetAvailabilities.Where(a => a.VeterinarianId == id && a.DayOfWeek == day).ToListAsync();
            if (sameDay.Any(a => start < a.EndTime && end > a.StartTime))
                TempData["Error"] = "Bu aralık mevcut bir müsaitlik aralığıyla çakışıyor.";
            else
            {
                db.VetAvailabilities.Add(new VetAvailability { VeterinarianId = id, DayOfWeek = day, StartTime = start, EndTime = end });
                await db.SaveChangesAsync();
                TempData["Ok"] = "Müsaitlik aralığı eklendi.";
            }
        }
        return RedirectToAction(nameof(Availability), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteAvailability(int id, int vetId)
    {
        var a = await db.VetAvailabilities.FirstOrDefaultAsync(x => x.Id == id && x.VeterinarianId == vetId);
        if (a != null) { db.Remove(a); await db.SaveChangesAsync(); TempData["Ok"] = "Müsaitlik aralığı silindi."; }
        return RedirectToAction(nameof(Availability), new { id = vetId });
    }
}

[Authorize(Roles = "Admin")]
public class SpecialtiesController(AppDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.Specialties.Include(s => s.Veterinarians).OrderBy(s => s.Name).ToListAsync());

    public IActionResult Create() => View("Form", new Specialty());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind("Name")] Specialty s)
    {
        s.Name = s.Name.Trim();
        if (await db.Specialties.AnyAsync(x => x.Name.ToLower() == s.Name.ToLower()))
            ModelState.AddModelError(nameof(s.Name), "Bu uzmanlık alanı zaten mevcut.");
        if (!ModelState.IsValid) return View("Form", s);
        db.Specialties.Add(s); await db.SaveChangesAsync();
        TempData["Ok"] = "Uzmanlık alanı eklendi.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id) => await db.Specialties.FindAsync(id) is { } s ? View("Form", s) : NotFound();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, [Bind("Id,Name")] Specialty s)
    {
        if (id != s.Id) return NotFound();
        var existing = await db.Specialties.FindAsync(id);
        if (existing == null) return NotFound();
        s.Name = s.Name.Trim();
        if (await db.Specialties.AnyAsync(x => x.Id != id && x.Name.ToLower() == s.Name.ToLower()))
            ModelState.AddModelError(nameof(s.Name), "Bu uzmanlık alanı zaten mevcut.");
        if (!ModelState.IsValid) return View("Form", s);
        existing.Name = s.Name;
        await db.SaveChangesAsync();
        TempData["Ok"] = "Uzmanlık alanı güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var s = await db.Specialties.Include(x => x.Veterinarians).FirstOrDefaultAsync(x => x.Id == id);
        if (s == null) return NotFound();
        if (s.Veterinarians.Any())
        {
            TempData["Error"] = "Bu uzmanlık alanına bağlı hekimler olduğu için silinemedi.";
            return RedirectToAction(nameof(Index));
        }
        db.Specialties.Remove(s); await db.SaveChangesAsync();
        TempData["Ok"] = "Uzmanlık alanı silindi.";
        return RedirectToAction(nameof(Index));
    }
}

[Authorize(Roles = "Admin")]
public class ReportsController : Controller
{
    public IActionResult Index() => View();
}
