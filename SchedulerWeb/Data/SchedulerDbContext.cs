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

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // ✅ AppUsers + UserTenantAccess mapping
            modelBuilder.Entity<AppUser>().ToTable("Users");
            modelBuilder.Entity<UserTenantAccess>().ToTable("UserTenantAccess");

            modelBuilder.Entity<AppUser>().HasKey(u => u.UserID);
            modelBuilder.Entity<UserTenantAccess>().HasKey(a => a.AccessID);

            // AppUser -> UserTenantAccess (one-to-many)
            modelBuilder.Entity<AppUser>()
                .HasMany(u => u.TenantAccess)
                .WithOne() // no navigation property back to AppUser in UserTenantAccess
                .HasForeignKey(a => a.UserID)
                .OnDelete(DeleteBehavior.Cascade);

            // UserTenantAccess -> Tenant (many-to-one)
            modelBuilder.Entity<UserTenantAccess>()
                .HasOne(a => a.Tenant)
                .WithMany() // Tenant doesn't have a collection for access in your model
                .HasForeignKey(a => a.TenantID)
                .OnDelete(DeleteBehavior.Restrict);


            // Configure table names to match your database
            modelBuilder.Entity<Tenant>().ToTable("Tenants");
            modelBuilder.Entity<Schedule>().ToTable("Schedules");
            modelBuilder.Entity<OpeningHours>().ToTable("OpeningHours");
            modelBuilder.Entity<ScheduleException>().ToTable("ScheduleExceptions");
            modelBuilder.Entity<AudioMessage>().ToTable("AudioMessages");

            // Configure primary keys
            modelBuilder.Entity<Tenant>().HasKey(t => t.TenantID);
            modelBuilder.Entity<Schedule>().HasKey(s => s.ScheduleID);
            modelBuilder.Entity<OpeningHours>().HasKey(o => o.OpeningHoursID);
            modelBuilder.Entity<ScheduleException>().HasKey(e => e.ExceptionID);
            modelBuilder.Entity<AudioMessage>().HasKey(a => a.MessageID);


            modelBuilder.Entity<AppUser>().HasKey(u => u.UserID);
            modelBuilder.Entity<UserTenantAccess>().HasKey(a => a.AccessID);

            // Configure relationships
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

            // ✅ OPTIONAL BUT RECOMMENDED (UserTenantAccess -> Tenant + User)
            modelBuilder.Entity<UserTenantAccess>()
                .HasOne(a => a.Tenant)
                .WithMany()
                .HasForeignKey(a => a.TenantID);

            modelBuilder.Entity<UserTenantAccess>()
                .HasOne<AppUser>()
                .WithMany(u => u.TenantAccess)
                .HasForeignKey(a => a.UserID);

            // ExceptionType configuration
            modelBuilder.Entity<ExceptionType>(entity =>
            {
                entity.HasKey(e => e.ExceptionTypeID);

                entity.Property(e => e.TypeName)
                    .IsRequired()
                    .HasMaxLength(100);

                entity.Property(e => e.Description)
                    .HasMaxLength(500);

                entity.Property(e => e.CreatedBy)
                    .HasMaxLength(100);

                entity.Property(e => e.ModifiedBy)
                    .HasMaxLength(100);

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