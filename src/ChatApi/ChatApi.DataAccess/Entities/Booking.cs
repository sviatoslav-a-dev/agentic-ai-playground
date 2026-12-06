namespace ChatApi.DataAccess.Entities;

public sealed class Booking
{
    public int Id { get; set; }
    public int MemberId { get; set; }
    public int ClassSessionId { get; set; }
    public DateTime BookedAt { get; set; }
    public BookingStatus Status { get; set; }

    public Member Member { get; set; } = null!;
    public ClassSession ClassSession { get; set; } = null!;
}
