using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Infrastructure.Common.Persistence;
using SmartRep.Inventory.Domain.Variances;

namespace SmartRep.Inventory.Infrastructure.Persistence.Configurations;

internal sealed class TransferVarianceConfiguration : IEntityTypeConfiguration<TransferVariance>
{
    public void Configure(EntityTypeBuilder<TransferVariance> builder)
    {
        builder.ToTable("TransferVariances");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Number).HasMaxLength(40).IsRequired();
        builder.Property(v => v.TransferNumber).HasMaxLength(40).IsRequired();
        builder.Property(v => v.FromName).HasMaxLength(120).IsRequired();
        builder.Property(v => v.ToName).HasMaxLength(120).IsRequired();
        builder.Property(v => v.SenderName).HasMaxLength(200).IsRequired();
        builder.Property(v => v.ReceiverName).HasMaxLength(200).IsRequired();
        builder.Property(v => v.CustodyHolderName).HasMaxLength(200).IsRequired();
        builder.Property(v => v.StatementPartyName).HasMaxLength(200).IsRequired();
        builder.Property(v => v.ReceiveNote).HasMaxLength(500);
        builder.Property(v => v.StatementNote).HasMaxLength(500);
        builder.Property(v => v.ResponsibilityNote).HasMaxLength(300);
        builder.Property(v => v.DecidedByName).HasMaxLength(200);
        builder.Property(v => v.DecisionNote).HasMaxLength(500);
        builder.Property(v => v.FailureReason).HasMaxLength(500);
        builder.Property(v => v.Evaluation).IsRequired();
        builder.Property(v => v.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(v => v.StatementStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(v => v.FollowUp).HasConversion<string>().HasMaxLength(20);
        builder.Property(v => v.ResponsibilityStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(v => v.FinancialLiability).HasConversion<string>().HasMaxLength(20);

        // قيود CHECK: المسؤولية لا تُحسم قبل التسوية، والمالية لا تحددها F5.5 (D5.7)، والقيمة لا تكون سالبة
        builder.HasCheck(
            "Responsibility",
            "([ResponsibilityStatus] = N'Determined' AND [Status] IN (N'AutoSettled', N'Settled')) OR ([ResponsibilityStatus] = N'Undetermined' AND [Status] NOT IN (N'AutoSettled', N'Settled'))");
        builder.HasCheck("FinancialLiability", "[FinancialLiability] = N'Undetermined'");
        builder.HasCheck("DocumentValue", "[DocumentValue] >= 0");

        // جولة واحدة = حالة واحدة؛ والسقف اليومي يجمع تسويات المستلم الآلية في يومه
        builder.HasIndex(v => new { v.TransferId, v.Round }).IsUnique();
        builder.HasIndex(v => new { v.ReceiverId, v.BusinessDay, v.Status }).IncludeProperties(v => v.DocumentValue);
        builder.HasIndex(v => new { v.Status, v.StatementDueAtUtc });
        builder.HasIndex(v => new { v.CompanyId, v.CreatedAtUtc });
        builder.HasIndex(v => new { v.ToLocationId, v.Status });

        builder.HasMany(v => v.Lines).WithOne().HasForeignKey(l => l.TransferVarianceId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(v => v.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
