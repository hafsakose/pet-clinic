using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using VetClinic.Data;
using VetClinic.Models;
using VetClinic.Services;

namespace VetClinic.Auth;

/// <summary>"Authorization: Bearer &lt;kişisel anahtar&gt;" başlığını doğrular (MCP ve REST API için).</summary>
public class ApiTokenHandler(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e,
    AppDbContext db, UserManager<ApplicationUser> um) : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return AuthenticateResult.NoResult();
        var hash = TokenHelper.Hash(header["Bearer ".Length..].Trim());
        var user = await db.Users.FirstOrDefaultAsync(u => u.ApiTokenHash == hash);
        if (user == null) return AuthenticateResult.Fail("Geçersiz anahtar.");

        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, user.Id), new(ClaimTypes.Name, user.UserName!) };
        foreach (var r in await um.GetRolesAsync(user)) claims.Add(new Claim(ClaimTypes.Role, r));
        var id = new ClaimsIdentity(claims, Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(id), Scheme.Name));
    }
}
