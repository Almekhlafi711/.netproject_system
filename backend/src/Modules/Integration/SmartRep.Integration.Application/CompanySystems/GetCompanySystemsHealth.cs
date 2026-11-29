using SmartRep.Application.Abstractions.Messaging;
using SmartRep.SharedKernel.Integration;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Integration.Application.CompanySystems;

/// <summary>حالة الاتصال بأنظمة الشركة الخمسة: مضبوط أم لا، متاح أم لا، وزمن الاستجابة. تُفحص معاً بالتوازي.</summary>
public sealed record GetCompanySystemsHealthQuery : IQuery<IReadOnlyList<SystemHealth>>;

internal sealed class GetCompanySystemsHealthHandler(ICompanySystemsClient client) : IQueryHandler<GetCompanySystemsHealthQuery, IReadOnlyList<SystemHealth>>
{
    public async Task<Result<IReadOnlyList<SystemHealth>>> Handle(GetCompanySystemsHealthQuery query, CancellationToken cancellationToken)
    {
        var checks = await Task.WhenAll(SourceSystems.All.Select(system => client.CheckAsync(system, cancellationToken)));
        return checks;
    }
}
