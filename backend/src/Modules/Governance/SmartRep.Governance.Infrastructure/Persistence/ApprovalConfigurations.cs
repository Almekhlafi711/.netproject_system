using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartRep.Governance.Domain.Approvals;
using SmartRep.Infrastructure.Common.Persistence;

namespace SmartRep.Governance.Infrastructure.Persistence;

internal sealed class ApprovalRequestConfiguration : IEntityTypeConfiguration<ApprovalRequest>
{
    public void Configure(EntityTypeBuilder<ApprovalRequest> builder)
    {
        builder.ToTable("ApprovalRequests");

        // قيود CHECK: آخر حماية لصحة البيانات في القاعدة نفسها (تطابق قواعد التحقق في الكود أو أوسع منها)
        builder.HasCheck("Levels", "[CurrentLevel] BETWEEN 1 AND 3 AND [RequiredLevel] BETWEEN 1 AND 3");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Type).HasMaxLength(30).IsRequired();
        builder.Property(r => r.Title).HasMaxLength(200).IsRequired();
        builder.Property(r => r.Reference).HasMaxLength(60);
        builder.Property(r => r.Reason).HasMaxLength(500).IsRequired();
        builder.Property(r => r.RequestedByName).HasMaxLength(200).IsRequired();
        builder.Property(r => r.DecidedByName).HasMaxLength(200);
        builder.Property(r => r.DecisionNote).HasMaxLength(ApprovalRequest.MaxNoteLength);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);

        // F2.2: التنفيذ يلي القرار النهائي وحده؛ والسبب لا يكون إلا للمتعذر
        builder.Property(r => r.Execution).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.ExecutionError).HasMaxLength(ApprovalRequest.MaxNoteLength);
        builder.HasCheck(
            "ExecutionFollowsDecision",
            "([Execution] = N'None' AND [Status] IN (N'Pending', N'Cancelled')) OR ([Execution] <> N'None' AND [Status] IN (N'Approved', N'Rejected', N'Returned'))");
        builder.HasCheck(
            "ExecutionErrorWhenFailed",
            "([Execution] = N'Failed' AND [ExecutionError] IS NOT NULL) OR ([Execution] <> N'Failed' AND [ExecutionError] IS NULL)");

        // صندوق القرار والتصعيد يقرآن المعلّق حسب المهلة؛ والمستند يبحث عن طلبه المفتوح
        builder.HasIndex(r => new { r.CompanyId, r.Status, r.DueAtUtc });
        builder.HasIndex(r => new { r.Type, r.SourceId });
        builder.HasMany(r => r.Steps).WithOne().HasForeignKey(s => s.RequestId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Steps).HasField("_steps").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ApprovalStepConfiguration : IEntityTypeConfiguration<ApprovalStep>
{
    public void Configure(EntityTypeBuilder<ApprovalStep> builder)
    {
        builder.ToTable("ApprovalSteps");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.ActorName).HasMaxLength(200).IsRequired();
        builder.Property(s => s.Note).HasMaxLength(ApprovalRequest.MaxNoteLength);
        builder.Property(s => s.Action).HasConversion<string>().HasMaxLength(20);
    }
}
