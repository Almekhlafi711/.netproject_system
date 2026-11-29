using SmartRep.SharedKernel.Results;

namespace SmartRep.Application.Abstractions.Directory;

/// <summary>سطر مزيج مقترح: فئة بقيمتها وكميتها.</summary>
public sealed record ProposedMixLine(string Category, decimal Amount, decimal Quantity);

/// <summary>
/// إجراءات تخطيط تُطبَّق من خارج وحدة التخطيط تنفيذاً لتوصية معتمدة (FR-31): كلاهما يُنشئ «مسودة» تمر بدورة
/// التخطيط المعتادة (يرفعها المشرف ويعتمدها المخوَّل)، فلا يتغير شيء في الميدان دون مراجعة بشرية. تنفّذه وحدة التخطيط.
/// </summary>
public interface IPlanningActions
{
    /// <summary>هدف شهر للمندوب بمزيج مقترح (حصص الأصناف الاستراتيجية) مسودةً؛ يُرفض إن كان هدف الشهر معتمداً.</summary>
    Task<Result<Guid>> ProposeTargetAsync(Guid repId, DateOnly month, IReadOnlyList<ProposedMixLine> mix, string note, Guid byId, string byName, CancellationToken cancellationToken);

    /// <summary>خطة الأسبوع القادم مسودةً من آخر خطة منشورة للمندوب بعد استبعاد عملاء (تعديل المسار).</summary>
    Task<Result<Guid>> ProposeRoutePlanAsync(Guid repId, IReadOnlyCollection<Guid> excludeCustomerIds, string note, Guid byId, string byName, CancellationToken cancellationToken);
}
