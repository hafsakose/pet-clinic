using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace VetClinic.Models;

public class ApplicationUser : IdentityUser
{
    [MaxLength(100)] public string FullName { get; set; } = "";
    /// <summary>MCP / API için kişisel erişim anahtarının SHA-256 özeti (düz metin saklanmaz).</summary>
    public string? ApiTokenHash { get; set; }
}

public enum AppointmentStatus { Bekliyor, Onaylandi, Reddedildi, Tamamlandi }

public class Clinic
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Klinik adı zorunludur."), StringLength(100)]
    [Display(Name = "Klinik Adı")] public string Name { get; set; } = "";
    [Required(ErrorMessage = "Adres zorunludur."), StringLength(250)]
    [Display(Name = "Adres")] public string Address { get; set; } = "";
    [Display(Name = "Açılış Saati")] public TimeOnly OpenTime { get; set; } = new(9, 0);
    [Display(Name = "Kapanış Saati")] public TimeOnly CloseTime { get; set; } = new(18, 0);
    public List<ClinicService> Services { get; set; } = new();
    public List<Veterinarian> Veterinarians { get; set; } = new();
}

public class ClinicService
{
    public int Id { get; set; }
    [Display(Name = "Klinik")] public int ClinicId { get; set; }
    [Required(ErrorMessage = "Hizmet adı zorunludur."), StringLength(100)]
    [Display(Name = "Hizmet Adı")] public string Name { get; set; } = "";
    [Range(5, 480, ErrorMessage = "Süre 5 ile 480 dakika arasında olmalıdır.")]
    [Display(Name = "Süre (dk)")] public int DurationMinutes { get; set; } = 30;
    [Range(0, 100000, ErrorMessage = "Ücret 0 ile 100000 arasında olmalıdır.")]
    [Display(Name = "Ücret (₺)")] public decimal Price { get; set; }
    public Clinic? Clinic { get; set; }
    public List<Veterinarian> Veterinarians { get; set; } = new();
}

public class Specialty
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Uzmanlık adı zorunludur."), StringLength(80)]
    [Display(Name = "Uzmanlık Alanı")] public string Name { get; set; } = "";
    public List<Veterinarian> Veterinarians { get; set; } = new();
}

public class Veterinarian
{
    public int Id { get; set; }
    public int ClinicId { get; set; }
    public string UserId { get; set; } = "";
    [Required, StringLength(100)] public string FullName { get; set; } = "";
    public Clinic? Clinic { get; set; }
    public ApplicationUser? User { get; set; }
    public List<Specialty> Specialties { get; set; } = new();
    public List<ClinicService> Services { get; set; } = new();
    public List<VetAvailability> Availabilities { get; set; } = new();
    public List<Appointment> Appointments { get; set; } = new();
}

public class VetAvailability
{
    public int Id { get; set; }
    public int VeterinarianId { get; set; }
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public Veterinarian? Veterinarian { get; set; }
}

public class Pet
{
    public int Id { get; set; }
    public string OwnerId { get; set; } = "";
    [Required, StringLength(50)] public string Name { get; set; } = "";
    [Required, StringLength(50)] public string Species { get; set; } = "";
    [StringLength(60)] public string? Breed { get; set; }
    public DateTime BirthDate { get; set; }
    public decimal Weight { get; set; }
    public string? PhotoPath { get; set; }
    public ApplicationUser? Owner { get; set; }
    public List<Vaccination> Vaccinations { get; set; } = new();
    public List<Appointment> Appointments { get; set; } = new();
}

public class Vaccination
{
    public int Id { get; set; }
    public int PetId { get; set; }
    [Required(ErrorMessage = "Aşı adı zorunludur."), StringLength(100)]
    [Display(Name = "Aşı Adı")] public string VaccineName { get; set; } = "";
    [Display(Name = "Yapıldığı Tarih")] public DateTime DateGiven { get; set; } = DateTime.Today;
    [Display(Name = "Sonraki Doz Tarihi")] public DateTime? NextDoseDate { get; set; }
    public Pet? Pet { get; set; }
}

public class Appointment
{
    public int Id { get; set; }
    public int PetId { get; set; }
    public int ServiceId { get; set; }
    public int VeterinarianId { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    /// <summary>Hizmet süresi/ücreti randevu anında kopyalanır; sonradan fiyat değişse de geçmiş bozulmaz.</summary>
    public int DurationMinutes { get; set; }
    public decimal Price { get; set; }
    public AppointmentStatus Status { get; set; } = AppointmentStatus.Bekliyor;
    [StringLength(2000)] public string? ExaminationNote { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public Pet? Pet { get; set; }
    public ClinicService? Service { get; set; }
    public Veterinarian? Veterinarian { get; set; }
}
