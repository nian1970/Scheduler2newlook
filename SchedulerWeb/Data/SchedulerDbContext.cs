using Microsoft.EntityFrameworkCore;
using SchedulerWeb.Models;

namespace SchedulerWeb.Data
{
    public class SchedulerDbContext : DbContext
    {
        public SchedulerDbContext(DbContextOptions<SchedulerDbContext> options)
            : base(options)
        {
        }

        public DbSet<Tenant> Tenants { get; set; }
        public DbSet<Schedule> Schedules { get; set; }
        public DbSet<OpeningHours> OpeningHours { get; set; }
        public DbSet<ScheduleException> ScheduleExceptions { get; set; }
        public DbSet<AudioMessage> AudioMessages { get; set; }
        public DbSet<AppUser> AppUsers { get; set; }
        public DbSet<UserTenantAccess> UserTenantAccess { get; set; }
        public DbSet<ExceptionType> ExceptionTypes { get; set; }
        public DbSet<AuditLog> AuditLogs { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // ── AppUser ──────────────────────────────────────────────────────────
            modelBuilder.Entity<AppUser>().ToTable("Users");
            modelBuilder.Entity<AppUser>().HasKey(u => u.UserID);

            // Store UserRole enum as int
            modelBuilder.Entity<AppUser>()
                .Property(u => u.UserRole)
                .HasConversion<int>()
                .HasDefaultValue(UserRole.BasicUser);

            // IsAdmin is a computed property — ignore it for EF mapping
            modelBuilder.Entity<AppUser>()
                .Ignore(u => u.IsAdmin);

            // ── UserTenantAccess ─────────────────────────────────────────────────
            modelBuilder.Entity<UserTenantAccess>().ToTable("UserTenantAccess");
            modelBuilder.Entity<UserTenantAccess>().HasKey(a => a.AccessID);

            // AppUser -> UserTenantAccess (one-to-many)
            modelBuilder.Entity<AppUser>()
                .HasMany(u => u.TenantAccess)
                .WithOne()
                .HasForeignKey(a => a.UserID)
                .OnDelete(DeleteBehavior.Cascade);

            // UserTenantAccess -> Tenant
            modelBuilder.Entity<UserTenantAccess>()
                .HasOne(a => a.Tenant)
                .WithMany()
                .HasForeignKey(a => a.TenantID)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UserTenantAccess>()
                .HasOne<AppUser>()
                .WithMany(u => u.TenantAccess)
                .HasForeignKey(a => a.UserID);

            // ── Other tables ─────────────────────────────────────────────────────
            modelBuilder.Entity<Tenant>().ToTable("Tenants");
            modelBuilder.Entity<Tenant>().HasKey(t => t.TenantID);

            modelBuilder.Entity<Schedule>().ToTable("Schedules");
            modelBuilder.Entity<Schedule>().HasKey(s => s.ScheduleID);

            modelBuilder.Entity<OpeningHours>().ToTable("OpeningHours");
            modelBuilder.Entity<OpeningHours>().HasKey(o => o.OpeningHoursID);

            modelBuilder.Entity<ScheduleException>().ToTable("ScheduleExceptions");
            modelBuilder.Entity<ScheduleException>().HasKey(e => e.ExceptionID);

            modelBuilder.Entity<AudioMessage>().ToTable("AudioMessages");
            modelBuilder.Entity<AudioMessage>().HasKey(a => a.MessageID);

            modelBuilder.Entity<Schedule>()
                .HasOne(s => s.Tenant)
                .WithMany(t => t.Schedules)
                .HasForeignKey(s => s.TenantID);

            modelBuilder.Entity<OpeningHours>()
                .HasOne(o => o.Schedule)
                .WithMany(s => s.OpeningHours)
                .HasForeignKey(o => o.ScheduleID);

            modelBuilder.Entity<ScheduleException>()
                .HasOne(e => e.Schedule)
                .WithMany(s => s.Exceptions)
                .HasForeignKey(e => e.ScheduleID);

            // ── ExceptionType ────────────────────────────────────────────────────
            modelBuilder.Entity<ExceptionType>(entity =>
            {
                entity.HasKey(e => e.ExceptionTypeID);
                entity.Property(e => e.TypeName).IsRequired().HasMaxLength(100);
                entity.Property(e => e.Description).HasMaxLength(500);
                entity.Property(e => e.CreatedBy).HasMaxLength(100);
                entity.Property(e => e.ModifiedBy).HasMaxLength(100);

                entity.HasOne(e => e.Tenant)
                    .WithMany()
                    .HasForeignKey(e => e.TenantID)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(e => new { e.TenantID, e.TypeName })
                    .IsUnique()
                    .HasDatabaseName("UQ_ExceptionTypes_TenantType");

                entity.HasIndex(e => e.TenantID)
                    .HasDatabaseName("IX_ExceptionTypes_TenantID");
            });
        }
    }
}
