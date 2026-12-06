namespace ChatApi.DataAccess.Entities;

public sealed class Trainer
{
    public int Id { get; set; }
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public required string Email { get; set; }
    public string? Specialty { get; set; }

    public List<ClassSession> ClassSessions { get; set; } = [];
}
