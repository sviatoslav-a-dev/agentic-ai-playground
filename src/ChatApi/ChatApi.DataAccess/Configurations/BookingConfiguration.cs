using ChatApi.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChatApi.DataAccess.Configurations;

public sealed class BookingConfiguration : IEntityTypeConfiguration<Booking>
{
    public void Configure(EntityTypeBuilder<Booking> builder)
    {
        builder.HasOne(b => b.Member)
            .WithMany(m => m.Bookings)
            .HasForeignKey(b => b.MemberId);

        builder.HasOne(b => b.ClassSession)
            .WithMany(s => s.Bookings)
            .HasForeignKey(b => b.ClassSessionId);

        // A member holds at most one live booking per session; cancelled bookings don't count, so rebooking works.
        builder.HasIndex(b => new { b.MemberId, b.ClassSessionId })
            .IsUnique()
            .HasFilter($"\"Status\" <> '{nameof(BookingStatus.Cancelled)}'");
    }
}
