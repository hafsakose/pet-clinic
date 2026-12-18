using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using VetClinic.Auth;
using VetClinic.Data;
using VetClinic.Models;
using VetClinic.Services;

var builder = WebApplication.CreateBuilder(args);

// macOS AirPlay Receiver 5000 portunu kullandığı için varsayılan portu 5180'e al.
if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASPNETCORE_URLS"))
    && !args.Any(a => a.StartsWith("--urls", StringComparison.OrdinalIgnoreCase))
    && string.IsNullOrEmpty(builder.Configuration["Urls"]))
{
    builder.WebHost.UseUrls("http://localhost:5180");
}

builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite(builder.Configuration.GetConnectionString("Default") ?? "Data Source=vetclinic.db"));

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(o =>
{
    // Ödev gereği admin şifresi "sau" (3 karakter) olduğundan politika gevşetildi.
    o.Password.RequiredLength = 3;
    o.Password.RequireDigit = false;
    o.Password.RequireLowercase = false;
    o.Password.RequireUppercase = false;
    o.Password.RequireNonAlphanumeric = false;
    o.User.RequireUniqueEmail = true;
}).AddEntityFrameworkStores<AppDbContext>().AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/Account/Login";
    o.AccessDeniedPath = "/Account/AccessDenied";
    o.Events.OnRedirectToLogin = ctx =>
    {
        if (ctx.Request.Path.StartsWithSegments("/api")) ctx.Response.StatusCode = 401; else ctx.Response.Redirect(ctx.RedirectUri);
        return Task.CompletedTask;
    };
    o.Events.OnRedirectToAccessDenied = ctx =>
    {
        if (ctx.Request.Path.StartsWithSegments("/api")) ctx.Response.StatusCode = 403; else ctx.Response.Redirect(ctx.RedirectUri);
        return Task.CompletedTask;
    };
});

// Tarayıcı: Identity çerezi. API/MCP: "Authorization: Bearer <anahtar>" (ApiToken şeması).
builder.Services.AddAuthentication(o =>
{
    o.DefaultScheme = o.DefaultAuthenticateScheme = o.DefaultChallengeScheme = o.DefaultForbidScheme = "Smart";
})
.AddPolicyScheme("Smart", "Smart", o => o.ForwardDefaultSelector = ctx =>
    ctx.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
    || ctx.Request.Path.StartsWithSegments("/mcp") ? "ApiToken" : IdentityConstants.ApplicationScheme)
.AddScheme<AuthenticationSchemeOptions, ApiTokenHandler>("ApiToken", null);

builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient("Ollama", c => c.Timeout = TimeSpan.FromMinutes(2));
builder.Services.AddScoped<IPetService, PetService>();
builder.Services.AddScoped<IAppointmentService, AppointmentService>();
builder.Services.AddScoped<IVaccinationService, VaccinationService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IAssistantService, AssistantService>();

builder.Services.AddControllersWithViews(o =>
{
    var p = o.ModelBindingMessageProvider;
    p.SetValueMustNotBeNullAccessor(_ => "Bu alan zorunludur.");
    p.SetValueIsInvalidAccessor(x => $"'{x}' geçersiz.");
    p.SetAttemptedValueIsInvalidAccessor((v, f) => $"'{v}' değeri {f} alanı için geçersiz.");
    p.SetMissingBindRequiredValueAccessor(f => $"{f} zorunludur.");
});

builder.Services.AddCors(o => o.AddPolicy("McpCors", p => p
    .SetIsOriginAllowed(origin => Uri.TryCreate(origin, UriKind.Absolute, out var u) && u.IsLoopback)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .WithExposedHeaders("Mcp-Session-Id")));

builder.Services.AddMcpServer().WithHttpTransport().WithToolsFromAssembly();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
    await SeedData.InitializeAsync(scope.ServiceProvider, app.Configuration);

if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/Home/Error");

var culture = new CultureInfo("en-US"); // ondalık ayırıcı nokta (jQuery validation ile uyumlu)
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(culture),
    SupportedCultures = [culture],
    SupportedUICultures = [culture]
});

app.UseStaticFiles();
app.UseRouting();
app.UseCors("McpCors");
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.MapMcp("/mcp").RequireCors("McpCors").RequireAuthorization();

app.Run();
