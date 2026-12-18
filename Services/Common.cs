using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace VetClinic.Services;

public record Result<T>(bool Success, T? Data, string? Error, int Code)
{
    public static Result<T> Ok(T data) => new(true, data, null, 200);
    public static Result<T> Fail(string error, int code = 400) => new(false, default, error, code);
}

public record UserContext(string UserId, bool IsAdmin, bool IsVet);

public static class ClaimsExtensions
{
    public static UserContext ToContext(this ClaimsPrincipal u) =>
        new(u.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", u.IsInRole("Admin"), u.IsInRole("Veteriner"));
}

public static class TokenHelper
{
    public static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

public static class Tr
{
    public static string Status(string s) => s switch { "Onaylandi" => "Onaylandı", "Tamamlandi" => "Tamamlandı", _ => s };
    public static string Badge(string s) => s switch
    {
        "Bekliyor" => "status-pending",
        "Onaylandi" => "status-approved",
        "Reddedildi" => "status-rejected",
        _ => "status-done"
    };
    public static readonly string[] Days = { "Pazar", "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi" };
}

// ---------- DTO'lar ----------
public record VeterinarianDto(int Id, string FullName, string ClinicName, List<string> Specialties, List<string> Services);
public record AvailableVetDto(int VeterinarianId, string FullName, List<string> Slots);
public record VaccinationDto(int Id, string VaccineName, DateTime DateGiven, DateTime? NextDoseDate);
public record UpcomingVaccinationDto(string VaccineName, DateTime NextDoseDate, int DaysLeft, bool Overdue);
public record VaccinationScheduleDto(int PetId, string PetName, List<VaccinationDto> History, List<UpcomingVaccinationDto> Upcoming);
public record ServiceReportDto(int ServiceId, string ServiceName, int AppointmentCount, decimal Revenue);
public record AppointmentDto(int Id, int PetId, string PetName, string OwnerName, int ServiceId, string ServiceName,
    int VeterinarianId, string VeterinarianName, DateTime StartTime, DateTime EndTime, int DurationMinutes, decimal Price,
    string Status, string? ExaminationNote);

public class CreateAppointmentDto
{
    [Range(1, int.MaxValue, ErrorMessage = "Evcil hayvan seçiniz.")] public int PetId { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Hizmet seçiniz.")] public int ServiceId { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Hekim ve saat seçiniz.")] public int VeterinarianId { get; set; }
    [Required(ErrorMessage = "Randevu saati seçiniz.")] public DateTime? StartTime { get; set; }
}
