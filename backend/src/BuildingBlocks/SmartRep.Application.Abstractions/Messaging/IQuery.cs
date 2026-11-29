using SmartRep.SharedKernel.Results;

namespace SmartRep.Application.Abstractions.Messaging;

/// <summary>
/// استعلام (Query): قراءة فقط ولا يغيّر أي شيء. يُنفَّذ عادةً بـ AsNoTracking
/// ويُسقِط النتائج مباشرة إلى DTO لتحقيق أوقات الاستجابة في NFR-01.
/// </summary>
#pragma warning disable CA1040 // واجهة علامة مقصودة
public interface IQuery<TResponse>;
#pragma warning restore CA1040

public interface IQueryHandler<in TQuery, TResponse>
    where TQuery : IQuery<TResponse>
{
    Task<Result<TResponse>> Handle(TQuery query, CancellationToken cancellationToken);
}
