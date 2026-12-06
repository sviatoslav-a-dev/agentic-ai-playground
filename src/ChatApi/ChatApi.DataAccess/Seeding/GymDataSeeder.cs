using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ChatApi.DataAccess.Seeding;

/// <summary>Inserts <see cref="GymSeedData"/> into an empty gym database.</summary>
public sealed class GymDataSeeder(GymDbContext db, ILogger<GymDataSeeder> logger)
{
    public async Task SeedAsync(DateTime anchor, CancellationToken ct = default)
    {
        if (await db.Members.AnyAsync(ct))
        {
            logger.LogInformation("Gym database already has data; skipping seeding.");
            return;
        }

        var data = GymSeedData.Create(anchor);

        db.MembershipPlans.AddRange(data.Plans);
        db.Trainers.AddRange(data.Trainers);
        db.GymClasses.AddRange(data.Classes);
        db.ClassSessions.AddRange(data.Sessions);
        db.Members.AddRange(data.Members);
        db.Memberships.AddRange(data.Memberships);
        db.Bookings.AddRange(data.Bookings);

        // One SaveChanges call runs in a single transaction.
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Seeded gym database: {Plans} plans, {Trainers} trainers, {Classes} classes, {Sessions} sessions, " +
            "{Members} members, {Memberships} memberships, {Bookings} bookings.",
            data.Plans.Count, data.Trainers.Count, data.Classes.Count, data.Sessions.Count,
            data.Members.Count, data.Memberships.Count, data.Bookings.Count);
    }
}
