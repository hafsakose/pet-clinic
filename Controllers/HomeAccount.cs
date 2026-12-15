using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinic.Data;
using VetClinic.Models;
using VetClinic.Services;

namespace VetClinic.Controllers;

public class HomeController(AppDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.Clinics.Include(c => c.Services).Include(c => c.Veterinarians).ThenInclude(v => v.Specialties).ToListAsync());

    public IActionResult Error() => View();
}

public class AccountController(UserManager<ApplicationUser> um, SignInManager<ApplicationUser> sm) : Controller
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
        return RedirectToAction("Index", "Home");
    }

    [HttpGet] public IActionResult Login(string? returnUrl) => View(new LoginVm { ReturnUrl = returnUrl });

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
        ViewBag.Roles = await um.GetRolesAsync(user);
        return View(user);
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
}
