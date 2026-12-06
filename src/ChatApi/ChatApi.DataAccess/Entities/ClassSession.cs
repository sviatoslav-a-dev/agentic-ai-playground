namespace ChatApi.DataAccess.Entities;

/// <summary>One scheduled occurrence of a <see cref="GymClass"/>. Times are UTC.</summary>
public sealed class ClassSession
{
    public int Id { get; set; }
    public int GymClassId { get; set; }
    public int TrainerId { get; set; }
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }
    public int Capacity { get; set; }

    /// <summary>The studio or room in the gym where the session runs, e.g. "Studio A".</summary>
    public string? Room { get; set; }

    public bool IsCancelled { get; set; }

    public GymClass GymClass { get; set; } = null!;
    public Trainer Trainer { get; set; } = null!;
    public List<Booking> Bookings { get; set; } = [];
}
