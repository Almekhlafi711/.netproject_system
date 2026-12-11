using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using SmartRep.Application.Abstractions.Policies;
using SmartRep.Governance.Application.Abstractions;
using SmartRep.Governance.Infrastructure.Persistence;

namespace SmartRep.Governance.Infrastructure.Services;

/// <summary>
/// قراءة السياسات مع تخزين مؤقت هجين (HybridCache): ذاكرة محلية سريعة، ويمكن إضافة Redis لاحقاً
/// عند تشغيل أكثر من نسخة من الخادم دون تغيير هذا الكود.
/// HybridCache يمنع أيضاً «تدافع الطلبات»: لو طلب 100 مستخدم نفس السياسة معاً يُستعلم من القاعدة مرة واحدة.
/// </summary>
internal sealed class PolicyProvider(HybridCache cache, IServiceProvider serviceProvider)
    : IPolicyProvider, IPolicyCacheInvalidator
{
    private static readonly HybridCacheEntryOptions CacheOptions = new() { Expiration = TimeSpan.FromMinutes(10) };

    public async Task<int> GetIntAsync(string key, int fallback, CancellationToken cancellationToken = default) =>
        int.TryParse(await GetRawAsync(key, cancellationToken), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : fallback;

    public async Task<decimal> GetDecimalAsync(string key, decimal fallback, CancellationToken cancellationToken = default) =>
        decimal.TryParse(await GetRawAsync(key, cancellationToken), NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
            ? value
            : fallback;

    public async Task<bool> GetBoolAsync(string key, bool fallback, CancellationToken cancellationToken = default) =>
        bool.TryParse(await GetRawAsync(key, cancellationToken), out var value) ? value : fallback;

    public async Task<PolicyReading> ReadAsync(string key, CancellationToken cancellationToken = default) =>
        await cache.GetOrCreateAsync(
            ReadingKey(key),
            async ct =>
            {
                using var scope = serviceProvider.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<GovernanceDbContext>();
                var row = await db.SystemPolicies.AsNoTracking()
                    .Where(p => p.Key == key)
                    .Select(p => new { p.Value, p.ModifiedAtUtc })
                    .FirstOrDefaultAsync(ct);
                return new PolicyReading(key, row?.Value, row?.ModifiedAtUtc);
            },
            CacheOptions,
            cancellationToken: cancellationToken);

    public async Task InvalidateAsync(string key, CancellationToken cancellationToken)
    {
        await cache.RemoveAsync(CacheKey(key), cancellationToken);
        await cache.RemoveAsync(ReadingKey(key), cancellationToken);
    }

    private async Task<string?> GetRawAsync(string key, CancellationToken cancellationToken) =>
        await cache.GetOrCreateAsync(
            CacheKey(key),
            async ct =>
            {
                // DbContext قصير العمر لكل قراءة، لأن هذه الخدمة قد تُستدعى من خارج نطاق الطلب (مثل التوكنات)
                using var scope = serviceProvider.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<GovernanceDbContext>();
                return await db.SystemPolicies.AsNoTracking()
                    .Where(p => p.Key == key)
                    .Select(p => p.Value)
                    .FirstOrDefaultAsync(ct);
            },
            CacheOptions,
            cancellationToken: cancellationToken);

    private static string CacheKey(string key) => $"policy:{key}";

    private static string ReadingKey(string key) => $"policy-reading:{key}";
}
