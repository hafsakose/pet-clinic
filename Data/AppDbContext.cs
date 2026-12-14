using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using VetClinic.Models;


namespace VetClinic.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Clinic> Clinics => Set<Clinic>();
    public DbSet<ClinicService> ClinicServices => Set<ClinicService>();
    public DbSet<Specialty> Specialties => Set<Specialty>();
    public DbSet<Veterinarian> Veterinarians => Set<Veterinarian>();
    public DbSet<VetAvailability> VetAvailabilities => Set<VetAvailability>();
    public DbSet<Pet> Pets => Set<Pet>();
    public DbSet<Vaccination> Vaccinations => Set<Vaccination>();
    public DbSet<Appointment> Appointments => Set<Appointment>();

    protected override void OnModelCreating(ModelBuilder b)
    {


        base.OnModelCreating(b);

        b.Entity<ClinicService>().Property(s => s.Price).HasPrecision(10, 2);
        b.Entity<Appointment>().Property(a => a.Price).HasPrecision(10, 2);
        b.Entity<Pet>().Property(p => p.Weight).HasPrecision(6, 2);
        b.Entity<Appointment>().Property(a => a.Status).HasConversion<string>().HasMaxLength(20);

        b.Entity<Veterinarian>().HasMany(v => v.Services).WithMany(s => s.Veterinarians);
        b.Entity<Veterinarian>().HasMany(v => v.Specialties).WithMany(s => s.Veterinarians);
        b.Entity<Veterinarian>().HasOne(v => v.Clinic).WithMany(c => c.Veterinarians).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Veterinarian>().HasOne(v => v.User).WithMany().HasForeignKey(v => v.UserId).OnDelete(DeleteBehavior.Restrict);

        b.Entity<Appointment>().HasOne(a => a.Service).WithMany().HasForeignKey(a => a.ServiceId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Appointment>().HasOne(a => a.Veterinarian).WithMany(v => v.Appointments).HasForeignKey(a => a.VeterinarianId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Appointment>().HasOne(a => a.Pet).WithMany(p => p.Appointments).HasForeignKey(a => a.PetId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Appointment>().HasIndex(a => new { a.VeterinarianId, a.StartTime });
        b.Entity<Pet>().HasOne(p => p.Owner).WithMany().HasForeignKey(p => p.OwnerId).OnDelete(DeleteBehavior.Cascade);
    }
}
