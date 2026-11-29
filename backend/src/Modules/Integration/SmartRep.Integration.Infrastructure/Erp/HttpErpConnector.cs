using System.Globalization;
using System.Net.Http.Json;
using SmartRep.Integration.Application.Erp;

namespace SmartRep.Integration.Infrastructure.Erp;

/// <summary>إعدادات الاتصال بنظام ERP (قسم "Erp"). المفتاح من الأسرار، لا من الملفات.</summary>
public sealed class ErpOptions
{
    public const string SectionName = "Erp";

    public Uri BaseUrl { get; init; } = new("https://localhost:7201/");

    public string ApiKey { get; init; } = string.Empty;
}

/// <summary>
/// المحوّل (Adapter) لأي ERP يتبع عقد REST الموحد (ومنه Mock ERP).
/// يُسجَّل مع سياسة مرونة قياسية (إعادة المحاولة، قاطع الدائرة، مهلة) لأن شبكة ERP قد تنقطع.
/// </summary>
internal sealed class HttpErpConnector(HttpClient http) : IErpConnector
{
    public Task<IReadOnlyList<ErpCustomer>> GetCustomersAsync(DateTime? changedSinceUtc, CancellationToken cancellationToken) =>
        GetListAsync<ErpCustomer>("erp/v1/customers", changedSinceUtc, cancellationToken);

    public Task<IReadOnlyList<ErpProduct>> GetProductsAsync(DateTime? changedSinceUtc, CancellationToken cancellationToken) =>
        GetListAsync<ErpProduct>("erp/v1/products", changedSinceUtc, cancellationToken);

    public Task<IReadOnlyList<ErpPrice>> GetPricesAsync(DateTime? changedSinceUtc, CancellationToken cancellationToken) =>
        GetListAsync<ErpPrice>("erp/v1/prices", changedSinceUtc, cancellationToken);

    public async Task<IReadOnlyList<ErpStockBalance>> GetStockBalancesAsync(string warehouseCode, CancellationToken cancellationToken) =>
        await http.GetFromJsonAsync<List<ErpStockBalance>>(
            $"erp/v1/stock-balances?warehouse={Uri.EscapeDataString(warehouseCode)}", cancellationToken) ?? [];

    public async Task<ErpBatchResult> PostBatchAsync(ErpBatch batch, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync("erp/v1/batches", batch, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ErpBatchResult>(cancellationToken))!;
    }

    private async Task<IReadOnlyList<T>> GetListAsync<T>(string path, DateTime? changedSinceUtc, CancellationToken cancellationToken)
    {
        var url = changedSinceUtc is { } since
            ? $"{path}?changedSince={Uri.EscapeDataString(since.ToString("O", CultureInfo.InvariantCulture))}"
            : path;
        return await http.GetFromJsonAsync<List<T>>(url, cancellationToken) ?? [];
    }
}
