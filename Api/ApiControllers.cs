using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinic.Data;
using VetClinic.Services;

namespace VetClinic.Api;

#region Veterinarians Controller

[ApiController]
[Route("api/veterinarians")]
public class VeterinariansApiController(AppDbContext db, IAppointmentService appts) : ControllerBase
{
    /// <summary>Tüm hekimler (isteğe bağlı uzmanlık filtresi).</summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<List<VeterinarianDto>>> GetAll([FromQuery] string? specialty)
    {
        var q = db.Veterinarians.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(specialty))
        {
            var normalizedSpecialty = specialty.Trim().ToLower();
            q = q.Where(v => v.Specialties.Any(s => s.Name.ToLower() == normalizedSpecialty));
        }

        var list = await q
            .OrderBy(v => v.FullName)
            .Select(v => new VeterinarianDto(
                v.Id,
                v.FullName,
                v.Clinic != null ? v.Clinic.Name : string.Empty,
                v.Specialties.Select(s => s.Name).ToList(),
                v.Services.Select(s => s.Name).ToList()))
            .ToListAsync();

        return Ok(list);
    }

    [HttpGet("{id:int}")]
    [AllowAnonymous]
    public async Task<ActionResult<VeterinarianDto>> GetById(int id)
    {
        if (id <= 0)
            return BadRequest(new { error = "Geçersiz hekim ID." });

        var v = await db.Veterinarians
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new VeterinarianDto(
                x.Id,
                x.FullName,
                x.Clinic != null ? x.Clinic.Name : string.Empty,
                x.Specialties.Select(s => s.Name).ToList(),
                x.Services.Select(s => s.Name).ToList()))
            .FirstOrDefaultAsync();

        return v is null
            ? NotFound(new { error = "Hekim bulunamadı." })
            : Ok(v);
    }

    /// <summary>Belirli tarihte, seçilen hizmet için uygun hekimler ve boş saatler.</summary>
    [HttpGet("available")]
    [Authorize]
    public async Task<ActionResult<List<AvailableVetDto>>> Available([FromQuery] int serviceId, [FromQuery] DateTime? date)
    {
        if (serviceId <= 0 || date is null)
            return BadRequest(new { error = "serviceId ve date (yyyy-MM-dd) zorunludur." });

        if (!await db.ClinicServices.AsNoTracking().AnyAsync(s => s.Id == serviceId))
            return NotFound(new { error = "Hizmet bulunamadı." });

        return Ok(await appts.GetAvailableAsync(serviceId, date.Value));
    }
}

#endregion

#region Pets Controller

[ApiController]
[Route("api/pets")]
[Authorize]
public class PetsApiController(IVaccinationService vacc) : ControllerBase
{
    /// <summary>Evcil hayvanın aşı geçmişi ve yaklaşan aşıları (yalnızca sahibi/yetkili).</summary>
    [HttpGet("{id:int}/vaccinations")]
    public async Task<ActionResult<VaccinationScheduleDto>> Vaccinations(int id)
    {
        if (id <= 0)
            return BadRequest(new { error = "Geçersiz evcil hayvan ID." });

        var r = await vacc.GetScheduleAsync(id, User.ToContext());
        return r.Success ? Ok(r.Data) : NotFound(new { error = r.Error });
    }
}

#endregion

#region Reports Controller

[ApiController]
[Route("api/reports")]
[Authorize(Roles = "Admin")]
public class ReportsApiController(IReportService reports) : ControllerBase
{
    /// <summary>Hizmet türüne göre randevu sayısı ve ciro.</summary>
    [HttpGet("services")]
    public async Task<ActionResult<List<ServiceReportDto>>> Services([FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        if (from.HasValue && to.HasValue && from.Value.Date > to.Value.Date)
            return BadRequest(new { error = "'from' tarihi 'to' tarihinden büyük olamaz." });

        return Ok(await reports.ServiceReportAsync(from, to));
    }
}

#endregion

#region Appointments Controller

[ApiController]
[Route("api/appointments")]
[Authorize]
public class AppointmentsApiController(IAppointmentService appts) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<AppointmentDto>>> List()
        => Ok(await appts.ListAsync(User.ToContext()));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<AppointmentDto>> GetById(int id)
    {
        if (id <= 0)
            return BadRequest(new { error = "Geçersiz randevu ID." });

        var a = await appts.GetAsync(id, User.ToContext());
        return a is null
            ? NotFound(new { error = "Randevu bulunamadı." })
            : Ok(a);
    }

    /// <summary>"Bekliyor" durumunda randevu oluşturur. Çakışma varsa 400 ve nedenini döner.</summary>
    [HttpPost]
    [Authorize(Roles = "Uye")]
    public async Task<ActionResult<AppointmentDto>> Create([FromBody] CreateAppointmentDto dto)
    {
        var r = await appts.CreateAsync(User.ToContext().UserId, dto);
        if (r.Success)
            return CreatedAtAction(nameof(GetById), new { id = r.Data!.Id }, r.Data);

        return r.Code == 404
            ? NotFound(new { error = r.Error })
            : BadRequest(new { error = r.Error });
    }
}

#endregion