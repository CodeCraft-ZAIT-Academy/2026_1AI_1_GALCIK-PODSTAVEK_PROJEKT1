using LidlSelfCheckout.Models;

namespace LidlSelfCheckout.Services;

public sealed record CatalogSyncResult(
    bool Success,
    int UpdatedCount,
    int AddedCount,
    string Message,
    DateTime SyncedAtUtc);

public sealed record BarcodeLookupResult(
    bool Found,
    bool FromLiveApi,
    bool NeedsAttendantPrice,
    ProductItem? Product,
    string StatusMessage);

public interface ICatalogService
{
    CatalogDocument CurrentCatalog { get; }
    IReadOnlyList<ProductItem> Items { get; }
    Task<CatalogDocument> LoadLocalCatalogAsync(CancellationToken ct = default);
    ProductItem? FindLocalByCode(string code);
    Task<BarcodeLookupResult> LookupCodeAsync(string code, CancellationToken ct = default);
    Task<CatalogSyncResult> SyncLiveLidlPricesAsync(CancellationToken ct = default);
    void UpsertProduct(ProductItem product);
}
