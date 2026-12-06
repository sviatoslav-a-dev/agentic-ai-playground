using ChatApi.DataAccess.Entities;
using ChatApi.DataAccess.Utils;
using Microsoft.EntityFrameworkCore;

namespace ChatApi.DataAccess;

public sealed class GymDbContext(DbContextOptions<GymDbContext> options) : DbContext(options)
{
    public DbSet<Member> Members => Set<Member>();
    public DbSet<MembershipPlan> MembershipPlans => Set<MembershipPlan>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<Trainer> Trainers => Set<Trainer>();
    public DbSet<GymClass> GymClasses => Set<GymClass>();
    public DbSet<ClassSession> ClassSessions => Set<ClassSession>();
    public DbSet<Booking> Bookings => Set<Booking>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(GymDbContext).Assembly);

        // The agent must not be able to wipe related data by deleting one row.
        foreach (var foreignKey in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
        {
            foreignKey.DeleteBehavior = DeleteBehavior.Restrict;
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Stored as REAL so prices can be ordered and compared in SQL (SQLite cannot do that for decimal TEXT).
        configurationBuilder.Properties<decimal>().HaveConversion<double>();

        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();

        configurationBuilder.Properties<MembershipStatus>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<BookingStatus>().HaveConversion<string>().HaveMaxLength(20);
    }
}
