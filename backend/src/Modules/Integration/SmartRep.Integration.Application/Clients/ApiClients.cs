using System.Security.Cryptography;
using System.Text;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SmartRep.Application.Abstractions.Messaging;
using SmartRep.Application.Abstractions.Security;
using SmartRep.Integration.Application.Abstractions;
using SmartRep.Integration.Domain;
using SmartRep.SharedKernel.Results;

namespace SmartRep.Integration.Application.Clients;

// ============================================================================
// عملاء الـ API الخارجيون (FR-42): نظام ERP يسحب دفعات الأيام المغلقة ويؤكد ترحيلها بمفتاح خاص به، بديلاً عن الدفع
// أو مكملاً له. يديرهم مسؤول التقنية: إصدار بنطاقات محددة، تدوير المفتاح، إلغاء نهائي بسببه، ومتابعة آخر استخدام.
// ============================================================================

/// <summary>توليد مفاتيح العملاء والتحقق منها. الصيغة <c>srk_مقدمة_سر</c>؛ المخزَّن بصمة SHA-256 للمفتاح كاملاً.</summary>
public static class ApiKeys
{
    private const string Marker = "srk_";
    private const int PrefixLength = 8;
    private const string PrefixAlphabet = "abcdefghjkmnpqrstuvwxyz23456789";
    private const string SecretAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";

    public static (string Key, string Prefix, string Hash) Generate()
    {
        var prefix = RandomNumberGenerator.GetString(PrefixAlphabet, PrefixLength);
        var key = $"{Marker}{prefix}_{RandomNumberGenerator.GetString(SecretAlphabet, 40)}";
        return (key, prefix, Hash(key));
    }

    public static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    /// <summary>مقدمة المفتاح إن كانت صيغته صحيحة، وإلا null.</summary>
    public static string? PrefixOf(string? key) =>
        key is { Length: > 30 } && key.StartsWith(Marker, StringComparison.Ordinal) && key.Length > Marker.Length + PrefixLength
        && key[Marker.Length + PrefixLength] == '_'
            ? key.Substring(Marker.Length, PrefixLength)
            : null;

    /// <summary>مقارنة بزمن ثابت حتى لا يُستدل على البصمة من زمن الرد.</summary>
    public static bool Matches(string key, string storedHash) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(key)), Encoding.ASCII.GetBytes(storedHash));
}

// ---------- الإدارة ----------

/// <summary>المفتاح كاملاً يُرجَع هنا فقط (عند الإصدار أو التدوير) ولا يمكن استرجاعه بعدها.</summary>
public sealed record ApiClientIssued(Guid Id, string Name, string Key, string KeyPrefix, DateTime? ExpiresAtUtc);

public sealed record CreateApiClientCommand(string Name, string? Notes, IReadOnlyList<string> Scopes, int? ExpiresInDays) : ICommand<ApiClientIssued>;

internal sealed class CreateApiClientValidator : AbstractValidator<CreateApiClientCommand>
{
    public CreateApiClientValidator()
    {
        RuleFor(c => c.Name).NotEmpty().WithMessage("اسم العميل مطلوب (مثل: ERP الإدارة المالية).")
            .MinimumLength(3).WithMessage("اسم العميل ثلاثة أحرف على الأقل.").MaximumLength(ApiClient.NameMaxLength);
        RuleFor(c => c.Notes).MaximumLength(ApiClient.NotesMaxLength);
        RuleFor(c => c.Scopes).NotEmpty().WithMessage("اختر نطاقاً واحداً على الأقل.")
            .Must(s => s.All(ApiScopes.All.Contains)).WithMessage("نطاق غير معروف.");
        RuleFor(c => c.ExpiresInDays).InclusiveBetween(1, 730).When(c => c.ExpiresInDays is not null)
            .WithMessage("مدة الصلاحية بين يوم وسنتين.");
    }
}

internal sealed class CreateApiClientHandler(IIntegrationDbContext db, ICurrentUser user, TimeProvider time)
    : ICommandHandler<CreateApiClientCommand, ApiClientIssued>
{
    public async Task<Result<ApiClientIssued>> Handle(CreateApiClientCommand command, CancellationToken cancellationToken)
    {
        var company = user.Scope.CompanyId ?? Guid.Empty;
        var name = command.Name.Trim();
        if (await db.ApiClients.AnyAsync(c => c.CompanyId == company && c.Status == ApiClientStatus.Active && c.Name == name, cancellationToken))
        {
            return IntegrationErrors.ClientNameTaken;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var (key, prefix, hash) = ApiKeys.Generate();
        var created = ApiClient.Create(
            company, name, command.Notes, command.Scopes, command.ExpiresInDays is { } days ? now.AddDays(days) : null, prefix, hash,
            user.FullName ?? user.UserName ?? "مسؤول التقنية", now);
        if (created.IsFailure)
        {
            return created.Error;
        }

        db.ApiClients.Add(created.Value);
        await db.SaveChangesAsync(cancellationToken);
        return new ApiClientIssued(created.Value.Id, created.Value.Name, key, prefix, created.Value.ExpiresAtUtc);
    }
}

public sealed record RotateApiClientKeyCommand(Guid Id) : ICommand<ApiClientIssued>;

internal sealed class RotateApiClientKeyHandler(IIntegrationDbContext db, ICurrentUser user, TimeProvider time)
    : ICommandHandler<RotateApiClientKeyCommand, ApiClientIssued>
{
    public async Task<Result<ApiClientIssued>> Handle(RotateApiClientKeyCommand command, CancellationToken cancellationToken)
    {
        var client = await db.ApiClients.FirstOrDefaultAsync(c => c.Id == command.Id && c.CompanyId == user.Scope.CompanyId, cancellationToken);
        if (client is null)
        {
            return IntegrationErrors.ClientNotFound;
        }

        var (key, prefix, hash) = ApiKeys.Generate();
        var rotated = client.RotateKey(prefix, hash, time.GetUtcNow().UtcDateTime);
        if (rotated.IsFailure)
        {
            return rotated.Error;
        }

        await db.SaveChangesAsync(cancellationToken);
        return new ApiClientIssued(client.Id, client.Name, key, prefix, client.ExpiresAtUtc);
    }
}

public sealed record RevokeApiClientCommand(Guid Id, string Reason) : ICommand;

internal sealed class RevokeApiClientValidator : AbstractValidator<RevokeApiClientCommand>
{
    public RevokeApiClientValidator() =>
        RuleFor(c => c.Reason).NotEmpty().WithMessage("سبب الإلغاء مطلوب (يُحفظ في سجل التدقيق).").MaximumLength(ApiClient.NotesMaxLength);
}

internal sealed class RevokeApiClientHandler(IIntegrationDbContext db, ICurrentUser user, TimeProvider time) : ICommandHandler<RevokeApiClientCommand>
{
    public async Task<Result> Handle(RevokeApiClientCommand command, CancellationToken cancellationToken)
    {
        var client = await db.ApiClients.FirstOrDefaultAsync(c => c.Id == command.Id && c.CompanyId == user.Scope.CompanyId, cancellationToken);
        if (client is null)
        {
            return Result.Failure(IntegrationErrors.ClientNotFound);
        }

        var revoked = client.Revoke(command.Reason, user.FullName ?? user.UserName ?? "مسؤول التقنية", time.GetUtcNow().UtcDateTime);
        if (revoked.IsFailure)
        {
            return revoked;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>Status: Active أو Expired أو Revoked.</summary>
public sealed record ApiClientView(
    Guid Id, string Name, string? Notes, string KeyPrefix, IReadOnlyList<string> Scopes, string Status, DateTime CreatedAtUtc, string CreatedByName,
    DateTime? KeyIssuedAtUtc, DateTime? ExpiresAtUtc, DateTime? LastUsedAtUtc, string? LastUsedIp, long UsageCount, DateTime? RevokedAtUtc,
    string? RevokedByName, string? RevokeReason);

public sealed record ApiClientsBoard(IReadOnlyList<ApiClientView> Items, int Active, int UsedLast24h, int ExpiringSoon, int Revoked);

public sealed record GetApiClientsQuery : IQuery<ApiClientsBoard>;

internal sealed class GetApiClientsHandler(IIntegrationDbContext db, ICurrentUser user, TimeProvider time) : IQueryHandler<GetApiClientsQuery, ApiClientsBoard>
{
    public async Task<Result<ApiClientsBoard>> Handle(GetApiClientsQuery query, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var clients = await db.ApiClients.AsNoTracking()
            .Where(c => c.CompanyId == user.Scope.CompanyId)
            .OrderBy(c => c.Status).ThenByDescending(c => c.LastUsedAtUtc ?? c.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        var items = clients.Select(c => new ApiClientView(
            c.Id, c.Name, c.Notes, c.KeyPrefix, c.ScopeList,
            c.Status == ApiClientStatus.Revoked ? "Revoked" : c.IsExpired(now) ? "Expired" : "Active",
            c.CreatedAtUtc, c.CreatedByName, c.KeyIssuedAtUtc, c.ExpiresAtUtc, c.LastUsedAtUtc, c.LastUsedIp, c.UsageCount, c.RevokedAtUtc, c.RevokedByName,
            c.RevokeReason)).ToList();
        var usable = clients.Where(c => c.IsUsable(now)).ToList();
        return new ApiClientsBoard(
            items,
            usable.Count,
            usable.Count(c => c.LastUsedAtUtc >= now.AddHours(-24)),
            usable.Count(c => c.ExpiresAtUtc is { } at && at <= now.AddDays(30)),
            clients.Count(c => c.Status == ApiClientStatus.Revoked));
    }
}
