namespace ChatApi.DataAccess.Entities;

public sealed class MembershipPlan
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public int DurationMonths { get; set; }

    /// <summary>Maximum class bookings per week; <c>null</c> means unlimited.</summary>
    public int? MaxBookingsPerWeek { get; set; }

    public bool IsActive { get; set; }

    public List<Membership> Memberships { get; set; } = [];
}
