using ChatApi.DataAccess.Entities;

namespace ChatApi.DataAccess.Seeding;

/// <summary>Every entity the seeder inserts, linked through navigation properties (no hard-coded IDs).</summary>
public sealed record GymSeedSet(
    IReadOnlyList<MembershipPlan> Plans,
    IReadOnlyList<Trainer> Trainers,
    IReadOnlyList<GymClass> Classes,
    IReadOnlyList<ClassSession> Sessions,
    IReadOnlyList<Member> Members,
    IReadOnlyList<Membership> Memberships,
    IReadOnlyList<Booking> Bookings);

/// <summary>
/// The hand-written gym sample data. All people are fictional. Dates are relative to the seeding time,
/// so the schedule always runs from one week ago to two weeks ahead.
/// </summary>
public static class GymSeedData
{
    public static GymSeedSet Create(DateTime anchor)
    {
        var now = DateTime.SpecifyKind(anchor, DateTimeKind.Utc);
        var today = now.Date;
        var todayDate = DateOnly.FromDateTime(today);

        // Membership plans
        var offPeak = Plan("Off-Peak Monthly", "Budget plan: gym access and up to 3 classes a week.", 24.99m, 1, maxBookingsPerWeek: 3);
        var standard = Plan("Standard Monthly", "Gym access and up to 5 classes a week.", 39.99m, 1, maxBookingsPerWeek: 5);
        var unlimited = Plan("Unlimited Monthly", "Gym access and unlimited classes.", 54.99m, 1, maxBookingsPerWeek: null);
        var annual = Plan("Annual Unlimited", "Twelve months of gym access and unlimited classes, paid up front.", 499.00m, 12, maxBookingsPerWeek: null);
        var student = Plan("Student Monthly", "Discontinued student plan; existing members keep it until it ends.", 19.99m, 1, maxBookingsPerWeek: 3, isActive: false);
        List<MembershipPlan> plans = [offPeak, standard, unlimited, annual, student];

        // Trainers
        var marta = Trainer("Marta", "Kowalczyk", "Indoor cycling");
        var daniel = Trainer("Daniel", "Okafor", "Yoga and Pilates");
        var lena = Trainer("Lena", "Fischer", "HIIT and boxing");
        var tomasz = Trainer("Tomasz", "Nowak", "Strength training");
        List<Trainer> trainers = [marta, daniel, lena, tomasz];

        // Class types
        var spin = Class("Spin", "High-energy indoor cycling to music.", 45, 20);
        var yoga = Class("Yoga", "Vinyasa flow for all levels.", 60, 15);
        var hiit = Class("HIIT", "Short, intense interval circuit.", 30, 12);
        var pilates = Class("Pilates", "Mat Pilates for core strength and posture.", 50, 12);
        var boxing = Class("Boxing", "Pad work and boxing conditioning; gloves provided.", 60, 10);
        var strength = Class("Strength Fundamentals", "Coached barbell technique in a small group.", 60, 8);
        List<GymClass> classes = [spin, yoga, hiit, pilates, boxing, strength];

        // Weekly timetable, expanded over three weeks: from 7 days ago to 13 days ahead.
        (DayOfWeek Day, TimeSpan Time, GymClass Class, Trainer Trainer, string Room)[] timetable =
        [
            (DayOfWeek.Monday, new(7, 0, 0), spin, marta, "Spin Room"),
            (DayOfWeek.Monday, new(18, 0, 0), strength, tomasz, "Weights Area"),
            (DayOfWeek.Tuesday, new(18, 0, 0), yoga, daniel, "Studio A"),
            (DayOfWeek.Tuesday, new(19, 0, 0), boxing, lena, "Studio B"),
            (DayOfWeek.Wednesday, new(7, 0, 0), spin, marta, "Spin Room"),
            (DayOfWeek.Wednesday, new(12, 30, 0), hiit, lena, "Studio B"),
            (DayOfWeek.Thursday, new(18, 0, 0), yoga, daniel, "Studio A"),
            (DayOfWeek.Thursday, new(19, 0, 0), strength, tomasz, "Weights Area"),
            (DayOfWeek.Friday, new(7, 0, 0), spin, marta, "Spin Room"),
            (DayOfWeek.Saturday, new(10, 0, 0), pilates, daniel, "Studio A"),
        ];

        var sessions = new List<ClassSession>();
        for (var dayOffset = -7; dayOffset < 14; dayOffset++)
        {
            var day = today.AddDays(dayOffset);
            foreach (var slot in timetable.Where(s => s.Day == day.DayOfWeek))
            {
                var startsAt = day + slot.Time;
                sessions.Add(new ClassSession
                {
                    GymClass = slot.Class,
                    Trainer = slot.Trainer,
                    StartsAt = startsAt,
                    EndsAt = startsAt.AddMinutes(slot.Class.DurationMinutes),
                    Capacity = slot.Class.DefaultCapacity,
                    Room = slot.Room,
                });
            }
        }

        // Members: the first nine have an active membership.
        var anna = Member("Anna", "Kowalska", "+48 501 200 301", new DateOnly(1990, 4, 12), today.AddDays(-400));
        var piotr = Member("Piotr", "Nowicki", "+48 502 200 302", new DateOnly(1985, 9, 3), today.AddDays(-60));
        var emma = Member("Emma", "Johansson", null, new DateOnly(1996, 1, 27), today.AddDays(-200));
        var jakub = Member("Jakub", "Kaczmarek", "+48 504 200 304", null, today.AddDays(-15));
        var sofia = Member("Sofia", "Rossi", "+48 505 200 305", new DateOnly(1993, 6, 18), today.AddDays(-110));
        var adam = Member("Adam", "Mazur", "+48 506 200 306", new DateOnly(1979, 11, 30), today.AddDays(-25));
        var olivia = Member("Olivia", "Brown", null, new DateOnly(2001, 3, 8), today.AddDays(-12));
        var kacper = Member("Kacper", "Pawlak", "+48 508 200 308", new DateOnly(1988, 7, 21), today.AddDays(-320));
        var natalia = Member("Natalia", "Krawczyk", "+48 509 200 309", new DateOnly(1999, 12, 2), today.AddDays(-18));
        var lucas = Member("Lucas", "Martin", "+48 510 200 310", new DateOnly(1994, 5, 14), today.AddDays(-80));
        var zofia = Member("Zofia", "Grabowska", null, new DateOnly(1982, 2, 9), today.AddDays(-15));
        var noah = Member("Noah", "Schmidt", "+48 512 200 312", null, today.AddDays(-1));
        List<Member> members = [anna, piotr, emma, jakub, sofia, adam, olivia, kacper, natalia, lucas, zofia, noah];
        List<Member> activeMembers = [anna, piotr, emma, jakub, sofia, adam, olivia, kacper, natalia];

        var piotrRenewal = todayDate.AddDays(-20);
        List<Membership> memberships =
        [
            Membership(anna, unlimited, todayDate.AddDays(-10), MembershipStatus.Active),
            Membership(piotr, standard, piotrRenewal.AddMonths(-1), MembershipStatus.Expired),
            Membership(piotr, standard, piotrRenewal, MembershipStatus.Active),
            Membership(emma, annual, todayDate.AddDays(-200), MembershipStatus.Active),
            Membership(jakub, offPeak, todayDate.AddDays(-15), MembershipStatus.Active),
            Membership(sofia, standard, todayDate.AddDays(-5), MembershipStatus.Active),
            Membership(adam, unlimited, todayDate.AddDays(-25), MembershipStatus.Active),
            Membership(olivia, standard, todayDate.AddDays(-12), MembershipStatus.Active),
            Membership(kacper, annual, todayDate.AddDays(-320), MembershipStatus.Active),
            Membership(natalia, offPeak, todayDate.AddDays(-18), MembershipStatus.Active),
            Membership(lucas, standard, todayDate.AddDays(-80), MembershipStatus.Expired),
            Membership(zofia, unlimited, todayDate.AddDays(-15), MembershipStatus.Cancelled),
        ];

        // Special sessions: one upcoming class is cancelled, and one upcoming Strength class is fully booked.
        var upcoming = sessions.Where(s => s.StartsAt > now).ToList();
        var cancelledSession = upcoming.Where(s => s.GymClass == yoga).Skip(1).First();
        cancelledSession.IsCancelled = true;
        var fullSession = upcoming.First(s => s.GymClass == strength);

        var bookings = new List<Booking>();
        var pastBookingCount = 0;
        var futureBookingCount = 0;

        void Book(Member member, ClassSession session)
        {
            var isPast = session.StartsAt <= now;
            var status = isPast
                ? (++pastBookingCount % 6 == 0 ? BookingStatus.NoShow : BookingStatus.Attended)
                : (++futureBookingCount is 2 or 7 ? BookingStatus.Cancelled : BookingStatus.Booked);

            var bookedAt = session.StartsAt.AddDays(-2);
            bookings.Add(new Booking
            {
                Member = member,
                ClassSession = session,
                BookedAt = bookedAt < now ? bookedAt : now.AddHours(-1),
                Status = status,
            });
        }

        // Ordinary sessions: one or two bookings each, spread across the active members.
        var ordinarySessions = sessions.Where(s => s != cancelledSession && s != fullSession).ToList();
        for (var i = 0; i < ordinarySessions.Count; i++)
        {
            var bookingCount = i % 3 == 0 ? 2 : 1;
            for (var k = 0; k < bookingCount; k++)
            {
                Book(activeMembers[(i + k * 4) % activeMembers.Count], ordinarySessions[i]);
            }
        }

        // The full session: as many live bookings as its capacity.
        foreach (var member in activeMembers.Take(fullSession.Capacity))
        {
            bookings.Add(new Booking
            {
                Member = member,
                ClassSession = fullSession,
                BookedAt = now.AddDays(-1),
                Status = BookingStatus.Booked,
            });
        }

        return new GymSeedSet(plans, trainers, classes, sessions, members, memberships, bookings);
    }

    private static MembershipPlan Plan(string name, string description, decimal price, int durationMonths, int? maxBookingsPerWeek, bool isActive = true) => new()
    {
        Name = name,
        Description = description,
        Price = price,
        DurationMonths = durationMonths,
        MaxBookingsPerWeek = maxBookingsPerWeek,
        IsActive = isActive,
    };

    private static Trainer Trainer(string firstName, string lastName, string specialty) => new()
    {
        FirstName = firstName,
        LastName = lastName,
        Email = $"{firstName}.{lastName}@example.com".ToLowerInvariant(),
        Specialty = specialty,
    };

    private static GymClass Class(string name, string description, int durationMinutes, int defaultCapacity) => new()
    {
        Name = name,
        Description = description,
        DurationMinutes = durationMinutes,
        DefaultCapacity = defaultCapacity,
    };

    private static Member Member(string firstName, string lastName, string? phone, DateOnly? dateOfBirth, DateTime joinedAt) => new()
    {
        FirstName = firstName,
        LastName = lastName,
        Email = $"{firstName}.{lastName}@example.com".ToLowerInvariant(),
        Phone = phone,
        DateOfBirth = dateOfBirth,
        JoinedAt = joinedAt.AddHours(10),
    };

    private static Membership Membership(Member member, MembershipPlan plan, DateOnly startDate, MembershipStatus status) => new()
    {
        Member = member,
        MembershipPlan = plan,
        StartDate = startDate,
        EndDate = startDate.AddMonths(plan.DurationMonths).AddDays(-1),
        Status = status,
    };
}
