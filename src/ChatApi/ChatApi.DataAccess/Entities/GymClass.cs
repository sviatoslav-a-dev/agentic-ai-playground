namespace ChatApi.DataAccess.Entities;

/// <summary>A type of class the gym offers, such as Spin or Yoga. Scheduled occurrences are <see cref="ClassSession"/>s.</summary>
public sealed class GymClass
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public int DurationMinutes { get; set; }
    public int DefaultCapacity { get; set; }

    public List<ClassSession> Sessions { get; set; } = [];
}
