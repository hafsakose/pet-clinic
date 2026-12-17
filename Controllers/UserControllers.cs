using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using VetClinic.Data;
using VetClinic.Models;
using VetClinic.Services;

namespace VetClinic.Controllers;

[Authorize]
public class PetsController(IPetService pets, IWebHostEnvironment env) : Controller
{
    private static readonly string[] Allowed = { ".jpg", ".jpeg", ".png", ".webp" };
    private static readonly string[] SpeciesList = { "Kedi", "Köpek", "Kuş", "Tavşan", "Hamster", "Sürüngen", "Diğer" };

    public async Task<IActionResult> Index() => View(await pets.ListAsync(User.ToContext()));

    // Başkasının hayvanı id ile istenirse sorgu boş döner -> 404 (IDOR koruması).
    public async Task<IActionResult> Details(int id) => await pets.GetAsync(id, User.ToContext()) is { } p ? View(p) : NotFound();

    [Authorize(Roles = "Uye")]
    public IActionResult Create() { ViewBag.Species = new SelectList(SpeciesList); return View("Form", new PetFormVm()); }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Uye")]
    public async Task<IActionResult> Create(PetFormVm vm)
    {
        ValidatePetForm(vm);
        if (!ModelState.IsValid) { ViewBag.Species = new SelectList(SpeciesList, vm.Species); return View("Form", vm); }
        var photo = await SavePhotoAsync(vm.Photo);
        await pets.CreateAsync(User.ToContext().UserId, new Pet { Name = vm.Name, Species = vm.Species, Breed = vm.Breed, BirthDate = vm.BirthDate!.Value, Weight = vm.Weight!.Value, PhotoPath = photo });
        TempData["Ok"] = $"{vm.Name} eklendi.";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Uye,Admin")]
    public async Task<IActionResult> Edit(int id)
    {
        var p = await pets.GetAsync(id, User.ToContext());
        if (p == null) return NotFound();
        ViewBag.Species = new SelectList(SpeciesList, p.Species);
        return View("Form", new PetFormVm { Id = p.Id, Name = p.Name, Species = p.Species, Breed = p.Breed, BirthDate = p.BirthDate, Weight = p.Weight, PhotoPath = p.PhotoPath });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Uye,Admin")]
    public async Task<IActionResult> Edit(int id, PetFormVm vm)
    {
        ValidatePetForm(vm);
        if (!ModelState.IsValid) { ViewBag.Species = new SelectList(SpeciesList, vm.Species); return View("Form", vm); }
        var photo = await SavePhotoAsync(vm.Photo);
        var r = await pets.UpdateAsync(User.ToContext(), new Pet { Id = id, Name = vm.Name, Species = vm.Species, Breed = vm.Breed, BirthDate = vm.BirthDate!.Value, Weight = vm.Weight!.Value, PhotoPath = photo });
        if (!r.Success) return StatusCode(r.Code == 404 ? 404 : 403);
        TempData["Ok"] = "Evcil hayvan bilgileri güncellendi.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Uye,Admin")]
    public async Task<IActionResult> Delete(int id)
    {
        var r = await pets.DeleteAsync(User.ToContext(), id);
        if (!r.Success) return StatusCode(r.Code == 404 ? 404 : 403);
        TempData["Ok"] = "Evcil hayvan kaydı silindi.";
        return RedirectToAction(nameof(Index));
    }

    private void ValidatePetForm(PetFormVm vm)
    {
        if (vm.BirthDate.HasValue && vm.BirthDate.Value.Date > DateTime.Today)
            ModelState.AddModelError(nameof(PetFormVm.BirthDate), "Doğum tarihi bugünden ileri olamaz.");

        if (vm.Photo == null || vm.Photo.Length == 0) return;
        var ext = Path.GetExtension(vm.Photo.FileName).ToLowerInvariant();
        if (!Allowed.Contains(ext)) ModelState.AddModelError(nameof(PetFormVm.Photo), "Yalnızca jpg, png veya webp yüklenebilir.");
        if (vm.Photo.Length > 2 * 1024 * 1024) ModelState.AddModelError(nameof(PetFormVm.Photo), "Fotoğraf en fazla 2 MB olabilir.");
    }

    private async Task<string?> SavePhotoAsync(IFormFile? f)
    {
        if (f == null || f.Length == 0) return null;
        var ext = Path.GetExtension(f.FileName).ToLowerInvariant();
        var webRoot = env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot");
        var dir = Path.Combine(webRoot, "uploads"); Directory.CreateDirectory(dir);
        var name = Guid.NewGuid().ToString("N") + ext;
        await using var fs = System.IO.File.Create(Path.Combine(dir, name));
        await f.CopyToAsync(fs);
        return "/uploads/" + name;
    }
}

[Authorize(Roles = "Admin,Veteriner")]
public class VaccinationsController(IVaccinationService vacc, IPetService pets) : Controller
{
    public async Task<IActionResult> Create(int petId)
    {
        var pet = await pets.GetAsync(petId, User.ToContext());
        if (pet == null) return NotFound();
        ViewBag.PetName = pet.Name;
        return View("Form", new Vaccination { PetId = petId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind("PetId,VaccineName,DateGiven,NextDoseDate")] Vaccination v)
    {
        var pet = await pets.GetAsync(v.PetId, User.ToContext());
        if (pet == null) return NotFound();
        ViewBag.PetName = pet.Name;
        if (!ModelState.IsValid) return View("Form", v);
        var r = await vacc.CreateAsync(User.ToContext(), v);
        if (!r.Success) { ModelState.AddModelError("", r.Error!); return View("Form", v); }
        TempData["Ok"] = "Aşı kaydı eklendi.";
        return RedirectToAction("Details", "Pets", new { id = v.PetId });
    }

    public async Task<IActionResult> Edit(int id)
    {
        var v = await vacc.GetAsync(id, User.ToContext());
        if (v == null) return NotFound();
        ViewBag.PetName = (await pets.GetAsync(v.PetId, User.ToContext()))?.Name;
        return View("Form", v);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, [Bind("Id,PetId,VaccineName,DateGiven,NextDoseDate")] Vaccination v)
    {
        if (id != v.Id) return NotFound();
        ViewBag.PetName = (await pets.GetAsync(v.PetId, User.ToContext()))?.Name;
        if (!ModelState.IsValid) return View("Form", v);
        var r = await vacc.UpdateAsync(User.ToContext(), v);
        if (r.Code == 404 && !r.Success) return NotFound();
        if (!r.Success) { ModelState.AddModelError("", r.Error!); return View("Form", v); }
        TempData["Ok"] = "Aşı kaydı güncellendi.";
        return RedirectToAction("Details", "Pets", new { id = r.Data!.PetId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var r = await vacc.DeleteAsync(User.ToContext(), id);
        if (r.Success) TempData["Ok"] = "Aşı kaydı silindi.";
        return r.Success ? RedirectToAction("Details", "Pets", new { id = r.Data }) : NotFound();
    }
}

[Authorize]
public class AppointmentsController(IAppointmentService appts, IPetService pets, AppDbContext db) : Controller
{
    private async Task Lists()
    {
        ViewBag.Pets = await pets.ListAsync(User.ToContext());
        ViewBag.Svcs = await db.ClinicServices.Include(s => s.Clinic).OrderBy(s => s.Name).ToListAsync();
    }

    public async Task<IActionResult> Index() => View(await appts.ListAsync(User.ToContext()));

    public async Task<IActionResult> Details(int id) => await appts.GetAsync(id, User.ToContext()) is { } a ? View(a) : NotFound();

    [Authorize(Roles = "Uye")]
    public async Task<IActionResult> Create(int? petId) { await Lists(); return View(new CreateAppointmentDto { PetId = petId ?? 0 }); }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Uye")]
    public async Task<IActionResult> Create(CreateAppointmentDto dto)
    {
        if (ModelState.IsValid)
        {
            var r = await appts.CreateAsync(User.ToContext().UserId, dto);
            if (r.Success) { TempData["Ok"] = "Randevunuz oluşturuldu ve onay bekliyor."; return RedirectToAction(nameof(Index)); }
            if (r.Code == 404) return NotFound();
            ModelState.AddModelError("", r.Error!);
        }
        await Lists();
        return View(dto);
    }

    [Authorize(Roles = "Uye,Admin")]
    public async Task<IActionResult> Edit(int id)
    {
        var a = await appts.GetAsync(id, User.ToContext());
        if (a == null) return NotFound();
        await VetList(a);
        return View(new EditAppointmentVm { Id = id, VeterinarianId = a.VeterinarianId, StartTime = a.StartTime });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Uye,Admin")]
    public async Task<IActionResult> Edit(int id, EditAppointmentVm vm)
    {
        var a = await appts.GetAsync(id, User.ToContext());
        if (a == null) return NotFound();
        if (ModelState.IsValid)
        {
            var r = await appts.RescheduleAsync(id, User.ToContext(), vm.VeterinarianId, vm.StartTime!.Value);
            if (r.Success) { TempData["Ok"] = "Randevu güncellendi; yeniden onay bekliyor."; return RedirectToAction(nameof(Details), new { id }); }
            ModelState.AddModelError("", r.Error!);
        }
        vm.Id = id; await VetList(a);
        return View(vm);
    }

    private async Task VetList(AppointmentDto a)
    {
        ViewBag.Appt = a;
        ViewBag.Vets = new SelectList(await db.Veterinarians.Where(v => v.Services.Any(s => s.Id == a.ServiceId)).OrderBy(v => v.FullName).ToListAsync(), "Id", "FullName");
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin,Veteriner")]
    public Task<IActionResult> Approve(int id) => Set(id, AppointmentStatus.Onaylandi, "Randevu onaylandı.");

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin,Veteriner")]
    public Task<IActionResult> Reject(int id) => Set(id, AppointmentStatus.Reddedildi, "Randevu reddedildi.");

    private async Task<IActionResult> Set(int id, AppointmentStatus s, string msg)
    {
        var r = await appts.SetStatusAsync(id, User.ToContext(), s);
        if (r.Code == 404 && !r.Success) return NotFound();
        TempData[r.Success ? "Ok" : "Error"] = r.Success ? msg : r.Error;
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Admin,Veteriner")]
    public async Task<IActionResult> Complete(int id)
    {
        var a = await appts.GetAsync(id, User.ToContext());
        if (a == null) return NotFound();
        if (a.Status != "Onaylandi")
        {
            TempData["Error"] = "Yalnızca onaylanmış randevular tamamlanabilir.";
            return RedirectToAction(nameof(Details), new { id });
        }
        return View(a);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin,Veteriner")]
    public async Task<IActionResult> Complete(int id, string note)
    {
        var r = await appts.CompleteAsync(id, User.ToContext(), note);
        if (r.Code == 404 && !r.Success) return NotFound();
        if (!r.Success) { TempData["Error"] = r.Error; return RedirectToAction(nameof(Complete), new { id }); }
        TempData["Ok"] = "Muayene notu kaydedildi, randevu tamamlandı.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Uye,Admin")]
    public async Task<IActionResult> Delete(int id)
    {
        var r = await appts.DeleteAsync(id, User.ToContext());
        if (r.Code == 404 && !r.Success) return NotFound();
        TempData[r.Success ? "Ok" : "Error"] = r.Success ? "Randevu silindi." : r.Error;
        return RedirectToAction(nameof(Index));
    }
}
