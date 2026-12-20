using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

public sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("UserSessions");
        builder.HasKey(session => session.Id);
        builder.HasOne<User>().WithMany().HasForeignKey(session => session.UserId);
        builder.Property(session => session.SecurityStamp).HasMaxLength(64);
        builder.Property(session => session.RefreshTokenHash).HasMaxLength(32);
        builder.Property(session => session.PreviousRefreshTokenHash).HasMaxLength(32);
        builder.Property(session => session.Version).IsConcurrencyToken();
    }
}
