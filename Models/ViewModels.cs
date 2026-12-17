using System.ComponentModel.DataAnnotations;

namespace VetClinic.Models;

public class RegisterVm
{
    [Required(ErrorMessage = "Ad soyad zorunludur."), StringLength(100)]
    [Display(Name = "Ad Soyad")] public string FullName { get; set; } = "";
    [Required(ErrorMessage = "E-posta zorunludur."), EmailAddress(ErrorMessage = "Geçerli bir e-posta giriniz.")]
    [Display(Name = "E-posta")] public string Email { get; set; } = "";
    [Required(ErrorMessage = "Şifre zorunludur."), DataType(DataType.Password), MinLength(3, ErrorMessage = "Şifre en az 3 karakter olmalıdır.")]
    [Display(Name = "Şifre")] public string Password { get; set; } = "";
    [DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "Şifreler eşleşmiyor.")]
    [Display(Name = "Şifre (Tekrar)")] public string ConfirmPassword { get; set; } = "";
}

public class LoginVm
{
    [Required(ErrorMessage = "E-posta zorunludur."), EmailAddress(ErrorMessage = "Geçerli bir e-posta giriniz.")]
    [Display(Name = "E-posta")] public string Email { get; set; } = "";
    [Required(ErrorMessage = "Şifre zorunludur."), DataType(DataType.Password)]
    [Display(Name = "Şifre")] public string Password { get; set; } = "";
    [Display(Name = "Beni hatırla")] public bool RememberMe { get; set; }
    public string? ReturnUrl { get; set; }
}

public class PetFormVm
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Ad zorunludur."), StringLength(50)] [Display(Name = "Adı")] public string Name { get; set; } = "";
    [Required(ErrorMessage = "Tür zorunludur."), StringLength(50)] [Display(Name = "Tür")] public string Species { get; set; } = "";
    [StringLength(60)] [Display(Name = "Irk")] public string? Breed { get; set; }
    [Required(ErrorMessage = "Doğum tarihi zorunludur.")] [Display(Name = "Doğum Tarihi")] public DateTime? BirthDate { get; set; }
    [Required(ErrorMessage = "Kilo zorunludur."), Range(0.01, 200, ErrorMessage = "Kilo 0.01 - 200 arasında olmalıdır (ondalık için nokta kullanın).")]
    [Display(Name = "Kilo (kg)")] public decimal? Weight { get; set; }
    [Display(Name = "Fotoğraf (isteğe bağlı)")] public IFormFile? Photo { get; set; }
    public string? PhotoPath { get; set; }
}

public class VetFormVm
{
    public int Id { get; set; }
    [Required(ErrorMessage = "Ad soyad zorunludur."), StringLength(100)] [Display(Name = "Ad Soyad")] public string FullName { get; set; } = "";
    [Required(ErrorMessage = "E-posta zorunludur."), EmailAddress(ErrorMessage = "Geçerli bir e-posta giriniz.")] [Display(Name = "E-posta (giriş)")] public string Email { get; set; } = "";
    [Required(ErrorMessage = "Şifre zorunludur."), DataType(DataType.Password), MinLength(3)] [Display(Name = "Şifre")] public string Password { get; set; } = "";
    [Range(1, int.MaxValue, ErrorMessage = "Klinik seçiniz.")] [Display(Name = "Klinik")] public int ClinicId { get; set; }
    [Display(Name = "Uzmanlık Alanları")] public List<int> SpecialtyIds { get; set; } = new();
    [Display(Name = "Verdiği Hizmetler")] public List<int> ServiceIds { get; set; } = new();
}

public class EditAppointmentVm
{
    public int Id { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Hekim seçiniz.")] [Display(Name = "Hekim")] public int VeterinarianId { get; set; }
    [Required(ErrorMessage = "Tarih/saat zorunludur.")] [Display(Name = "Tarih ve Saat")] public DateTime? StartTime { get; set; }
}

public class ProfileUpdateVm
{
    [Required(ErrorMessage = "Ad soyad zorunludur."), StringLength(100)]
    [Display(Name = "Ad Soyad")] public string FullName { get; set; } = "";
}

public class ChangePasswordVm
{
    [Required(ErrorMessage = "Mevcut şifre zorunludur."), DataType(DataType.Password)]
    [Display(Name = "Mevcut Şifre")] public string CurrentPassword { get; set; } = "";
    [Required(ErrorMessage = "Yeni şifre zorunludur."), DataType(DataType.Password), MinLength(3, ErrorMessage = "Şifre en az 3 karakter olmalıdır.")]
    [Display(Name = "Yeni Şifre")] public string NewPassword { get; set; } = "";
    [DataType(DataType.Password), Compare(nameof(NewPassword), ErrorMessage = "Şifreler eşleşmiyor.")]
    [Display(Name = "Yeni Şifre (Tekrar)")] public string ConfirmPassword { get; set; } = "";
}
