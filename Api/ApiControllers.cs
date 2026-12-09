using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VetClinic.Data;
using VetClinic.Services;

namespace VetClinic.Api;

[ApiController, Route("api/veterinarians")]
public class VeterinariansApiController(AppDbContext db, IAppointmentService appts) : ControllerBase
{
    /// <summary>Tüm hekimler (isteğe bağlı uzmanlık filtresi).</summary>
    [HttpGet, AllowAnonymous]
    public async Task<ActionResult<List<VeterinarianDto>>> GetAll([FromQuery] string? specialty)
    {
        var q = db.Veterinarians.AsQueryable();
        if (!string.IsNullOrWhiteSpace(specialty)) q = q.Where(v => v.Specialties.Any(s => s.Name == specialty));
        var list = await q.OrderBy(v => v.FullName).Select(v => new VeterinarianDto(v.Id, v.FullName, v.Clinic!.Name,
            v.Specialties.Select(s => s.Name).ToList(), v.Services.Select(s => s.Name).ToList())).ToListAsync();
        return Ok(list);
    }

    [HttpGet("{id:int}"), AllowAnonymous]
    public async Task<ActionResult<VeterinarianDto>> GetById(int id)
    {
        var v = await db.Veterinarians.Where(x => x.Id == id).Select(x => new VeterinarianDto(x.Id, x.FullName, x.Clinic!.Name,
            x.Specialties.Select(s => s.Name).ToList(), x.Services.Select(s => s.Name).ToList())).FirstOrDefaultAsync();
        return v == null ? NotFound(new { error = "Hekim bulunamadı." }) : Ok(v);
    }

    /// <summary>Belirli tarihte, seçilen hizmet için uygun hekimler ve boş saatler.</summary>
    [HttpGet("available"), Authorize]
    public async Task<ActionResult<List<AvailableVetDto>>> Available([FromQuery] int serviceId, [FromQuery] DateTime? date)
    {
        if (serviceId <= 0 || date == null) return BadRequest(new { error = "serviceId ve date (yyyy-MM-dd) zorunludur." });
        if (!await db.ClinicServices.AnyAsync(s => s.Id == serviceId)) return NotFound(new { error = "Hizmet bulunamadı." });
        return Ok(await appts.GetAvailableAsync(serviceId, date.Value));
    }
}

[ApiController, Route("api/pets"), Authorize]
public class PetsApiController(IVaccinationService vacc) : ControllerBase
{
    /// <summary>Evcil hayvanın aşı geçmişi ve yaklaşan aşıları (yalnızca sahibi/yetkili).</summary>
    [HttpGet("{id:int}/vaccinations")]
    public async Task<ActionResult<VaccinationScheduleDto>> Vaccinations(int id)
    {
        var r = await vacc.GetScheduleAsync(id, User.ToContext());
        return r.Success ? Ok(r.Data) : NotFound(new { error = r.Error });
    }
}

[ApiController, Route("api/reports"), Authorize(Roles = "Admin")]
public class ReportsApiController(IReportService reports) : ControllerBase
{
    /// <summary>Hizmet türüne göre randevu sayısı ve ciro.</summary>
    [HttpGet("services")]
    public async Task<ActionResult<List<ServiceReportDto>>> Services([FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        if (from != null && to != null && from > to) return BadRequest(new { error = "'from' tarihi 'to' tarihinden büyük olamaz." });
        return Ok(await reports.ServiceReportAsync(from, to));
    }
}

[ApiController, Route("api/appointments"), Authorize]
public class AppointmentsApiController(IAppointmentService appts) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<AppointmentDto>>> List() => Ok(await appts.ListAsync(User.ToContext()));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<AppointmentDto>> GetById(int id)
    {
        var a = await appts.GetAsync(id, User.ToContext());
        return a == null ? NotFound(new { error = "Randevu bulunamadı." }) : Ok(a);
    }

    /// <summary>"Bekliyor" durumunda randevu oluşturur. Çakışma varsa 400 ve nedenini döner.</summary>
    [HttpPost, Authorize(Roles = "Uye")]
    public async Task<ActionResult<AppointmentDto>> Create(CreateAppointmentDto dto)
    {
        var r = await appts.CreateAsync(User.ToContext().UserId, dto);
        if (r.Success) return CreatedAtAction(nameof(GetById), new { id = r.Data!.Id }, r.Data);
        return r.Code == 404 ? NotFound(new { error = r.Error }) : BadRequest(new { error = r.Error });
    }
}
