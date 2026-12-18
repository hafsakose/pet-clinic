using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinic.Data;
using VetClinic.Models;
using VetClinic.Services;

namespace VetClinic.Controllers;

public class HomeController(AppDbContext db, IPetService pets, IAppointmentService appts) : Controller
{
    public async Task<IActionResult> Index()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            var ctx = User.ToContext();
            var myPets = await pets.ListAsync(ctx);
            var myAppts = await appts.ListAsync(ctx);
            ViewBag.PetCount = myPets.Count;
            ViewBag.PendingCount = myAppts.Count(a => a.Status == "Bekliyor");
            ViewBag.UpcomingCount = myAppts.Count(a => a.Status is "Bekliyor" or "Onaylandi" && a.StartTime >= DateTime.Now);
        }
        return View(await db.Clinics.Include(c => c.Services).Include(c => c.Veterinarians).ThenInclude(v => v.Specialties).ToListAsync());
    }

    public IActionResult Error() => View();
}

public class AccountController(UserManager<ApplicationUser> um, SignInManager<ApplicationUser> sm, AppDbContext db, IConfiguration cfg) : Controller
{
    [HttpGet] public IActionResult Register() => View(new RegisterVm());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterVm vm)
    {
        if (!ModelState.IsValid) return View(vm);
        var user = new ApplicationUser { UserName = vm.Email, Email = vm.Email, FullName = vm.FullName, EmailConfirmed = true };
        var r = await um.CreateAsync(user, vm.Password);
        if (!r.Succeeded)
        {
            foreach (var e in r.Errors) ModelState.AddModelError("", e.Code == "DuplicateUserName" || e.Code == "DuplicateEmail" ? "Bu e-posta ile zaten bir hesap var." : e.Description);
            return View(vm);
        }
        await um.AddToRoleAsync(user, "Uye"); // kayıt olan herkes "Üye" (hayvan sahibi) olur
        await sm.SignInAsync(user, false);
        TempData["Ok"] = $"Hoş geldiniz, {vm.FullName}!";
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult Login(string? returnUrl, string? role)
    {
        var vm = new LoginVm { ReturnUrl = returnUrl };
        ViewBag.SelectedRole = role;
        if (string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase))
        {
            vm.Email = cfg["Seed:AdminEmail"] ?? "b241210004@sakarya.edu.tr";
            ViewBag.PresetPassword = cfg["Seed:AdminPassword"] ?? "sau";
        }
        else if (string.Equals(role, "vet", StringComparison.OrdinalIgnoreCase))
        {
            vm.Email = "vet@vetklinik.com";
            ViewBag.PresetPassword = "vet";
        }
        else if (string.Equals(role, "uye", StringComparison.OrdinalIgnoreCase))
        {
            vm.Email = "uye@vetklinik.com";
            ViewBag.PresetPassword = "uye";
        }
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginVm vm)
    {
        if (!ModelState.IsValid) return View(vm);
        var r = await sm.PasswordSignInAsync(vm.Email, vm.Password, vm.RememberMe, false);
        if (!r.Succeeded) { ModelState.AddModelError("", "E-posta veya şifre hatalı."); return View(vm); }
        return !string.IsNullOrEmpty(vm.ReturnUrl) && Url.IsLocalUrl(vm.ReturnUrl) ? Redirect(vm.ReturnUrl) : RedirectToAction("Index", "Home");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout() { await sm.SignOutAsync(); return RedirectToAction("Index", "Home"); }

    public IActionResult AccessDenied() => View();

    [Authorize]
    public async Task<IActionResult> Profile()
    {
        var user = await um.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(Login));
        await LoadProfileViewBags(user);
        return View(user);
    }

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateProfile(ProfileUpdateVm vm)
    {
        var user = await um.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(Login));
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Ad soyad boş bırakılamaz.";
            return RedirectToAction(nameof(Profile));
        }
        user.FullName = vm.FullName.Trim();
        await um.UpdateAsync(user);
        var vet = await db.Veterinarians.FirstOrDefaultAsync(v => v.UserId == user.Id);
        if (vet != null) { vet.FullName = user.FullName; await db.SaveChangesAsync(); }
        TempData["Ok"] = "Profil bilgileriniz güncellendi.";
        return RedirectToAction(nameof(Profile));
    }

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordVm vm)
    {
        var user = await um.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(Login));
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Profile));
        }
        var r = await um.ChangePasswordAsync(user, vm.CurrentPassword, vm.NewPassword);
        if (!r.Succeeded)
        {
            TempData["Error"] = r.Errors.Any(e => e.Code == "PasswordMismatch") ? "Mevcut şifreniz hatalı." : string.Join(" ", r.Errors.Select(e => e.Description));
            return RedirectToAction(nameof(Profile));
        }
        await sm.RefreshSignInAsync(user);
        TempData["Ok"] = "Şifreniz başarıyla değiştirildi.";
        return RedirectToAction(nameof(Profile));
    }

    /// <summary>MCP istemcisi için kişisel anahtar üretir; yalnızca bir kez gösterilir, veritabanında özeti saklanır.</summary>
    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateToken()
    {
        var user = (await um.GetUserAsync(User))!;
        var token = TokenHelper.NewToken();
        user.ApiTokenHash = TokenHelper.Hash(token);
        await um.UpdateAsync(user);
        TempData["Token"] = token;
        return RedirectToAction(nameof(Profile));
    }

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RevokeToken()
    {
        var user = (await um.GetUserAsync(User))!;
        user.ApiTokenHash = null;
        await um.UpdateAsync(user);
        TempData["Ok"] = "API / MCP erişim anahtarınız iptal edildi.";
        return RedirectToAction(nameof(Profile));
    }

    private async Task LoadProfileViewBags(ApplicationUser user)
    {
        ViewBag.Roles = await um.GetRolesAsync(user);
        if (User.IsInRole("Veteriner"))
        {
            ViewBag.VetSchedule = await db.Veterinarians
                .Include(v => v.Clinic)
                .Include(v => v.Availabilities)
                .FirstOrDefaultAsync(v => v.UserId == user.Id);
        }
    }
}
