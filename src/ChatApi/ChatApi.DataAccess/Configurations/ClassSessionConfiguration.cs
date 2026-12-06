using ChatApi.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChatApi.DataAccess.Configurations;

public sealed class ClassSessionConfiguration : IEntityTypeConfiguration<ClassSession>
{
    public void Configure(EntityTypeBuilder<ClassSession> builder)
    {
        builder.Property(s => s.Room).HasMaxLength(100);

        builder.HasOne(s => s.GymClass)
            .WithMany(c => c.Sessions)
            .HasForeignKey(s => s.GymClassId);

        builder.HasOne(s => s.Trainer)
            .WithMany(t => t.ClassSessions)
            .HasForeignKey(s => s.TrainerId);

        builder.HasIndex(s => s.StartsAt);
    }
}
