using ChatApi.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChatApi.DataAccess.Configurations;

public sealed class TrainerConfiguration : IEntityTypeConfiguration<Trainer>
{
    public void Configure(EntityTypeBuilder<Trainer> builder)
    {
        builder.Property(t => t.FirstName).HasMaxLength(100);
        builder.Property(t => t.LastName).HasMaxLength(100);
        builder.Property(t => t.Email).HasMaxLength(256);
        builder.Property(t => t.Specialty).HasMaxLength(100);

        builder.HasIndex(t => t.Email).IsUnique();
    }
}
