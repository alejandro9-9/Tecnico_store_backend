using TecFast.Domain.Entidades;
using TecFast.Domain;
using Microsoft.EntityFrameworkCore;

namespace TecFast.Infrastructure.Persistencia;

public sealed class ContextoTecFast(DbContextOptions<ContextoTecFast> options) : DbContext(options)
{
    public DbSet<ServicioReparacion> ServiciosReparacion => Set<ServicioReparacion>();
    public DbSet<ModeloDispositivo> ModelosDispositivo => Set<ModeloDispositivo>();
    public DbSet<PrecioReparacionModelo> PreciosReparacionModelo => Set<PrecioReparacionModelo>();
    public DbSet<CotizacionReparacion> Cotizaciones => Set<CotizacionReparacion>();
    public DbSet<Cita> Citas => Set<Cita>();
    public DbSet<BloqueHorario> BloqueosHorario => Set<BloqueHorario>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<SesionUsuario> SesionesUsuario => Set<SesionUsuario>();
    public DbSet<TokenRecuperacion> TokensRecuperacion => Set<TokenRecuperacion>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ServicioReparacion>(entity =>
        {
            entity.ToTable("repair_services");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Code).HasMaxLength(80).IsRequired();
            entity.HasIndex(x => x.Code).IsUnique();
            entity.Property(x => x.Name).HasMaxLength(160).IsRequired();
            entity.Property(x => x.Notes).HasMaxLength(1000);
        });
        modelBuilder.Entity<ModeloDispositivo>(entity =>
        {
            entity.ToTable("device_models");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Brand).HasMaxLength(80).IsRequired();
            entity.Property(x => x.Model).HasMaxLength(120).IsRequired();
            entity.HasIndex(x => new { x.Brand, x.Model }).IsUnique();
            entity.HasMany(x => x.RepairPrices).WithOne(x => x.ModeloDispositivo).HasForeignKey(x => x.DeviceModelId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<PrecioReparacionModelo>(entity =>
        {
            entity.ToTable("model_repair_prices");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.DeviceModelId, x.RepairCode }).IsUnique();
            entity.Property(x => x.RepairCode).HasMaxLength(80).IsRequired();
            entity.Property(x => x.Price).HasPrecision(12, 2);
            entity.Property(x => x.Currency).HasMaxLength(3);
            entity.Property(x => x.VerifiedOn).HasMaxLength(20);
            entity.HasOne(x => x.ServicioReparacion).WithMany().HasForeignKey(x => x.RepairCode)
                .HasPrincipalKey(x => x.Code).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<CotizacionReparacion>(entity =>
        {
            entity.ToTable("quotes");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.CustomerMessage).HasMaxLength(6000);
            entity.Property(x => x.MinPrice).HasPrecision(12, 2);
            entity.Property(x => x.MaxPrice).HasPrecision(12, 2);
            entity.Property(x => x.Status).HasMaxLength(40).IsRequired()
                .HasConversion(value => Estados.ToSnakeCase(value), value => Estados.Parse<EstadoCotizacion>(value));
            entity.HasMany(x => x.Appointments).WithOne(x => x.Quote).HasForeignKey(x => x.QuoteId).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<Cita>(entity =>
        {
            entity.ToTable("appointments");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.CustomerName).HasMaxLength(120).IsRequired();
            entity.Property(x => x.CustomerPhone).HasMaxLength(30).IsRequired();
            entity.Property(x => x.CustomerEmail).HasColumnName("customer_email").HasMaxLength(320);
            entity.Property(x => x.Brand).HasMaxLength(80).IsRequired();
            entity.Property(x => x.Model).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Issue).HasMaxLength(500).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(40).IsRequired()
                .HasConversion(value => Estados.ToSnakeCase(value), value => Estados.Parse<EstadoCita>(value));
            entity.HasIndex(x => x.ScheduledAt);
            entity.Property(x => x.UserId).HasColumnName("user_id");
            entity.Property(x => x.TechnicianId).HasColumnName("technician_id");
            entity.Property(x => x.FinalPrice).HasColumnName("final_price").HasPrecision(12, 2);
            entity.Property(x => x.ServiceDetail).HasColumnName("service_detail").HasMaxLength(1000);
            entity.Property(x => x.CompletedAt).HasColumnName("completed_at");
            entity.Property(x => x.ReminderMessageId).HasColumnName("reminder_message_id").HasMaxLength(255);
            entity.Property(x => x.ReminderSentAt).HasColumnName("reminder_sent_at");
            entity.HasOne(x => x.Technician).WithMany().HasForeignKey(x => x.TechnicianId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.Property(x => x.ClaimTokenHash).HasColumnName("claim_token_hash").HasMaxLength(64);
            entity.HasIndex(x => x.UserId);
            entity.HasIndex(x => x.TechnicianId);
        });
        modelBuilder.Entity<Usuario>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.GoogleSubject).HasColumnName("google_subject").HasMaxLength(255);
            entity.HasIndex(x => x.GoogleSubject).IsUnique();
            entity.Property(x => x.PasswordHash).HasColumnName("password_hash").HasMaxLength(256);
            entity.Property(x => x.Email).HasColumnName("email").HasMaxLength(320).IsRequired();
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(160).IsRequired();
            entity.Property(x => x.Role).HasColumnName("role").HasMaxLength(20).IsRequired();
            entity.Property(x => x.IsBlocked).HasColumnName("is_blocked");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
        });
        modelBuilder.Entity<SesionUsuario>(entity =>
        {
            entity.ToTable("user_sessions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.UserId).HasColumnName("user_id");
            entity.Property(x => x.TokenHash).HasColumnName("token_hash").HasMaxLength(64).IsRequired();
            entity.HasIndex(x => x.TokenHash).IsUnique();
            entity.Property(x => x.ExpiresAt).HasColumnName("expires_at");
            entity.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<TokenRecuperacion>(entity =>
        {
            entity.ToTable("password_reset_tokens");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.UserId).HasColumnName("user_id");
            entity.Property(x => x.TokenHash).HasColumnName("token_hash").HasMaxLength(64).IsRequired();
            entity.HasIndex(x => x.TokenHash).IsUnique();
            entity.Property(x => x.ExpiresAt).HasColumnName("expires_at");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.Property(x => x.UsedAt).HasColumnName("used_at");
            entity.Property(x => x.FailedAttempts).HasColumnName("failed_attempts").HasDefaultValue(0);
            entity.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<BloqueHorario>(entity =>
        {
            entity.ToTable("availability_blocks");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Reason).HasMaxLength(240).IsRequired();
            entity.HasIndex(x => x.StartsAt);
        });
    }
}




