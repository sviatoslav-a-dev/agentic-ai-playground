namespace ChatApi.DataAccess.Entities;

public sealed class Member
{
    public int Id { get; set; }
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public required string Email { get; set; }
    public string? Phone { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public DateTime JoinedAt { get; set; }

    public List<Membership> Memberships { get; set; } = [];
    public List<Booking> Bookings { get; set; } = [];
}
