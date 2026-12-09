using Microsoft.EntityFrameworkCore;
using VetClinic.Data;
using VetClinic.Models;

namespace VetClinic.Services;

public interface IReportService
{
    Task<List<ServiceReportDto>> ServiceReportAsync(DateTime? from, DateTime? to);
}

public class ReportService(AppDbContext db) : IReportService
{
    public async Task<List<ServiceReportDto>> ServiceReportAsync(DateTime? from, DateTime? to)
    {
        var q = db.Appointments.Where(a => a.Status == AppointmentStatus.Onaylandi || a.Status == AppointmentStatus.Tamamlandi);
        if (from != null) q = q.Where(a => a.StartTime >= from.Value.Date);
        if (to != null) q = q.Where(a => a.StartTime < to.Value.Date.AddDays(1));

        // SQLite decimal toplamayı (SUM) sunucuda desteklemez; satırlar çekilip bellekte gruplanır.
        var rows = await q.Select(a => new { a.ServiceId, Name = a.Service!.Name, a.Price }).ToListAsync();
        return rows.GroupBy(r => new { r.ServiceId, r.Name })
            .Select(g => new ServiceReportDto(g.Key.ServiceId, g.Key.Name, g.Count(), g.Sum(x => x.Price)))
            .OrderByDescending(r => r.Revenue).ToList();
    }
}
