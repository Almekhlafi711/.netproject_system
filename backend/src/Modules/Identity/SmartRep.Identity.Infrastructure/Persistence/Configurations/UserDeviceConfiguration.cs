using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Identity.Domain.Devices;
using SmartRep.Identity.Domain.Users;

namespace SmartRep.Identity.Infrastructure.Persistence.Configurations;

internal sealed class UserDeviceConfiguration : IEntityTypeConfiguration<UserDevice>
{
    public void Configure(EntityTypeBuilder<UserDevice> builder)
    {
        builder.ToTable("UserDevices");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.DeviceId).HasMaxLength(100).IsRequired();
        builder.Property(d => d.DeviceName).HasMaxLength(150);
        builder.Property(d => d.Platform).HasMaxLength(20).IsRequired();
        builder.HasIndex(d => new { d.UserId, d.DeviceId }).IsUnique();
        builder.HasOne<AppUser>().WithMany().HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
