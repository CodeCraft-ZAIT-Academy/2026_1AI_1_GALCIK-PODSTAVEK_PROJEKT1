using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using LidlSelfCheckout.Models;

namespace LidlSelfCheckout.Services;

public sealed class OpenPricesCatalogService : ICatalogService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly int[] RealEurLidlStoreIds = { 204, 2602, 2503 };

    private readonly HttpClient _http;
    private readonly string _catalogFilePath;
    private CatalogDocument _catalog = new();

    public OpenPricesCatalogService(string? catalogFilePath = null, HttpClient? httpClient = null)
    {
        _catalogFilePath = catalogFilePath
            ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "lidl_catalog.json");

        _http = httpClient ?? new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(10)
        };
        if (!_http.DefaultRequestHeaders.UserAgent.Any())
        {
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("LidlSelfCheckoutWPF/1.0 (+https://prices.openfoodfacts.org)");
        }
    }

    public CatalogDocument CurrentCatalog => _catalog;
    public IReadOnlyList<ProductItem> Items => _catalog.Items;

    public async Task<CatalogDocument> LoadLocalCatalogAsync(CancellationToken ct = default)
    {
        if (!File.Exists(_catalogFilePath))
        {
            throw new FileNotFoundException(
                $"Real Lidl catalog data file not found at '{_catalogFilePath}'.",
                _catalogFilePath);
        }

        await using var stream = File.OpenRead(_catalogFilePath);
        var loaded = await JsonSerializer.DeserializeAsync<CatalogDocument>(stream, JsonOptions, ct)
            ?? new CatalogDocument();

        _catalog = loaded;
        return _catalog;
    }

    public ProductItem? FindLocalByCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var clean = code.Trim().TrimStart('#');

        return _catalog.Items.FirstOrDefault(p =>
            (!string.IsNullOrWhiteSpace(p.Barcode) && string.Equals(p.Barcode, clean, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrWhiteSpace(p.LookupCode) && string.Equals(p.LookupCode, clean, StringComparison.OrdinalIgnoreCase)));
    }

    public void UpsertProduct(ProductItem product)
    {
        var idx = _catalog.Items.FindIndex(p =>
            string.Equals(p.Id, product.Id, StringComparison.OrdinalIgnoreCase) ||
            (!string.IsNullOrWhiteSpace(product.Barcode) && string.Equals(p.Barcode, product.Barcode, StringComparison.OrdinalIgnoreCase)));

        if (idx >= 0)
            _catalog.Items[idx] = product;
        else
            _catalog.Items.Add(product);
    }

    public async Task<BarcodeLookupResult> LookupCodeAsync(string code, CancellationToken ct = default)
    {
        var clean = (code ?? string.Empty).Trim().TrimStart('#');
        if (string.IsNullOrWhiteSpace(clean))
            return new BarcodeLookupResult(false, false, false, null, "Enter a barcode or catalog lookup code.");

        var local = FindLocalByCode(clean);
        if (local is not null)
        {
            return new BarcodeLookupResult(true, false, false, local, $"Matched local Lidl catalog ({local.StoreLocation}).");
        }

        // Only query external Open Food Facts / Open Prices API for EAN-like barcodes (>= 8 digits)
        if (clean.Length < 8 || !clean.All(char.IsDigit))
        {
            return new BarcodeLookupResult(false, false, false, null, $"No catalog item matches code '{clean}'.");
        }

        try
        {
            // 1. Check Open Prices for real EUR price first
            decimal? livePrice = null;
            decimal? liveRegularPrice = null;
            string priceDate = string.Empty;
            string storeLoc = "Open Prices (EUR)";
            int openPricesId = 0;

            using (var priceResp = await _http.GetAsync(
                $"https://prices.openfoodfacts.org/api/v1/prices?product_code={Uri.EscapeDataString(clean)}&currency=EUR&size=5&order_by=-date", ct))
            {
                if (priceResp.IsSuccessStatusCode)
                {
                    using var doc = JsonDocument.Parse(await priceResp.Content.ReadAsStringAsync(ct));
                    if (doc.RootElement.TryGetProperty("items", out var itemsEl) && itemsEl.GetArrayLength() > 0)
                    {
                        var first = itemsEl[0];
                        if (first.TryGetProperty("price", out var pEl) && pEl.TryGetDecimal(out var pr) && pr > 0)
                        {
                            livePrice = Math.Round(pr, 2);
                            if (first.TryGetProperty("price_is_discounted", out var dEl) && dEl.ValueKind == JsonValueKind.True &&
                                first.TryGetProperty("price_without_discount", out var origEl) && origEl.TryGetDecimal(out var orig) && orig > pr)
                            {
                                liveRegularPrice = Math.Round(orig, 2);
                            }
                            if (first.TryGetProperty("date", out var dtEl)) priceDate = dtEl.GetString() ?? string.Empty;
                            if (first.TryGetProperty("id", out var idEl) && idEl.TryGetInt32(out var pid)) openPricesId = pid;
                            if (first.TryGetProperty("location", out var locEl) && locEl.ValueKind == JsonValueKind.Object)
                            {
                                var osmName = locEl.TryGetProperty("osm_name", out var nEl) ? nEl.GetString() : "Lidl";
                                var city = locEl.TryGetProperty("osm_address_city", out var cEl) ? cEl.GetString() : "";
                                storeLoc = string.IsNullOrWhiteSpace(city) ? (osmName ?? "Open Prices") : $"{osmName} {city}";
                            }
                        }
                    }
                }
            }

            // 2. Query Open Food Facts for real product metadata
            using var offResp = await _http.GetAsync(
                $"https://world.openfoodfacts.org/api/v2/product/{Uri.EscapeDataString(clean)}.json?fields=code,product_name,brands,quantity,product_quantity,product_quantity_unit,image_front_small_url,categories_tags", ct);

            if (!offResp.IsSuccessStatusCode)
            {
                return new BarcodeLookupResult(false, true, false, null, $"Barcode {clean} was not found in Open Food Facts.");
            }

            using var offDoc = JsonDocument.Parse(await offResp.Content.ReadAsStringAsync(ct));
            if (!offDoc.RootElement.TryGetProperty("status", out var statusEl) || statusEl.GetInt32() != 1 ||
                !offDoc.RootElement.TryGetProperty("product", out var prodEl))
            {
                return new BarcodeLookupResult(false, true, false, null, $"Barcode {clean} was not found in Open Food Facts.");
            }

            var name = prodEl.TryGetProperty("product_name", out var pn) ? pn.GetString()?.Trim() : null;
            if (string.IsNullOrWhiteSpace(name))
            {
                return new BarcodeLookupResult(false, true, false, null, $"Barcode {clean} has no product name in Open Food Facts.");
            }

            var brand = prodEl.TryGetProperty("brands", out var br) && !string.IsNullOrWhiteSpace(br.GetString())
                ? br.GetString()!.Trim()
                : "Retail Brand";
            var qtyLabel = prodEl.TryGetProperty("quantity", out var qEl) ? qEl.GetString()?.Trim() ?? string.Empty : string.Empty;
            var imgUrl = prodEl.TryGetProperty("image_front_small_url", out var imEl) ? imEl.GetString() ?? string.Empty : string.Empty;

            var tags = new List<string>();
            if (prodEl.TryGetProperty("categories_tags", out var ctEl) && ctEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var t in ctEl.EnumerateArray())
                {
                    if (t.GetString() is { } s) tags.Add(s);
                }
            }

            bool isNonAlc = tags.Contains("en:non-alcoholic-beverages") || tags.Contains("en:non-alcoholic-beers");
            bool ageRestricted = !isNonAlc && tags.Any(t =>
                t is "en:alcoholic-beverages" or "en:beers" or "en:lagers" or "en:pilsners" or "en:wines" or "en:spirits" or "en:ciders");

            int weightGrams = ParseWeightGrams(prodEl);

            var product = new ProductItem
            {
                Id = $"ean-{clean}",
                Barcode = clean,
                Name = name,
                Brand = brand,
                Category = ageRestricted ? "Drinks" : "Pantry & Grocery",
                QuantityLabel = qtyLabel,
                UnitPrice = liveRegularPrice ?? livePrice ?? 0m,
                LidlPlusPrice = liveRegularPrice.HasValue ? livePrice : null,
                PricingMode = PricingMode.Unit,
                IsLooseItem = false,
                ExpectedWeightGrams = weightGrams,
                AgeRestricted = ageRestricted,
                VatRate = ageRestricted ? 0.19m : 0.07m,
                ImageUrl = imgUrl,
                Currency = "EUR",
                PriceDate = priceDate,
                StoreLocation = storeLoc,
                OpenPricesId = openPricesId,
                SourceUrl = $"https://world.openfoodfacts.org/product/{clean}"
            };

            if (livePrice.HasValue && livePrice.Value > 0m)
            {
                UpsertProduct(product);
                return new BarcodeLookupResult(true, true, false, product,
                    $"Live match from Open Food Facts + Open Prices (€{product.UnitPrice.ToString("0.00", CultureInfo.InvariantCulture)}).");
            }

            // Product exists, but has no EUR price on Open Prices yet — require attendant verified price entry
            return new BarcodeLookupResult(true, true, true, product,
                $"Found '{product.Name}' on Open Food Facts, but no EUR price is recorded yet. Attendant price entry required.");
        }
        catch (Exception ex)
        {
            return new BarcodeLookupResult(false, true, false, null, $"Live barcode lookup unavailable: {ex.Message}");
        }
    }

    public async Task<CatalogSyncResult> SyncLiveLidlPricesAsync(CancellationToken ct = default)
    {
        int updated = 0;
        int added = 0;

        try
        {
            foreach (var storeId in RealEurLidlStoreIds)
            {
                var url = $"https://prices.openfoodfacts.org/api/v1/prices?location_id={storeId}&type=PRODUCT&currency=EUR&size=25&order_by=-date";
                using var resp = await _http.GetAsync(url, ct);
                if (!resp.IsSuccessStatusCode) continue;

                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
                if (!doc.RootElement.TryGetProperty("items", out var itemsEl)) continue;

                foreach (var item in itemsEl.EnumerateArray())
                {
                    if (!item.TryGetProperty("product", out var pEl) || pEl.ValueKind != JsonValueKind.Object) continue;
                    var code = pEl.TryGetProperty("code", out var cEl) ? cEl.GetString()?.Trim() : null;
                    var name = pEl.TryGetProperty("product_name", out var nEl) ? nEl.GetString()?.Trim() : null;
                    if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name) || name.Length < 4) continue;
                    if (!item.TryGetProperty("price", out var prEl) || !prEl.TryGetDecimal(out var price) || price <= 0) continue;

                    decimal? regularPrice = null;
                    if (item.TryGetProperty("price_is_discounted", out var dEl) && dEl.ValueKind == JsonValueKind.True &&
                        item.TryGetProperty("price_without_discount", out var origEl) && origEl.TryGetDecimal(out var orig) && orig > price)
                    {
                        regularPrice = Math.Round(orig, 2);
                    }

                    var existing = FindLocalByCode(code);
                    if (existing is not null)
                    {
                        var newUnit = regularPrice ?? Math.Round(price, 2);
                        var newPlus = regularPrice.HasValue ? Math.Round(price, 2) : existing.LidlPlusPrice;
                        if (existing.UnitPrice != newUnit || existing.LidlPlusPrice != newPlus)
                        {
                            existing.UnitPrice = newUnit;
                            existing.LidlPlusPrice = newPlus;
                            if (item.TryGetProperty("date", out var dtEl)) existing.PriceDate = dtEl.GetString() ?? existing.PriceDate;
                            updated++;
                        }
                    }
                    else if (_catalog.Items.Count < 110)
                    {
                        var brand = pEl.TryGetProperty("brands", out var bEl) && !string.IsNullOrWhiteSpace(bEl.GetString())
                            ? bEl.GetString()!.Trim() : "Lidl";
                        var img = pEl.TryGetProperty("image_url", out var imEl) ? imEl.GetString() ?? string.Empty : string.Empty;
                        var qty = pEl.TryGetProperty("quantity", out var qEl) ? qEl.GetString() ?? string.Empty : string.Empty;
                        var dt = item.TryGetProperty("date", out var dtEl) ? dtEl.GetString() ?? string.Empty : string.Empty;

                        _catalog.Items.Add(new ProductItem
                        {
                            Id = $"ean-{code}",
                            Barcode = code,
                            Name = name,
                            Brand = brand,
                            Category = "Pantry & Grocery",
                            QuantityLabel = qty,
                            UnitPrice = regularPrice ?? Math.Round(price, 2),
                            LidlPlusPrice = regularPrice.HasValue ? Math.Round(price, 2) : null,
                            PricingMode = PricingMode.Unit,
                            IsLooseItem = false,
                            ExpectedWeightGrams = ParseWeightGrams(pEl),
                            AgeRestricted = false,
                            VatRate = 0.07m,
                            ImageUrl = img,
                            Currency = "EUR",
                            PriceDate = dt,
                            StoreLocation = $"Lidl Open Prices #{storeId}",
                            SourceUrl = $"https://prices.openfoodfacts.org/products/{code}"
                        });
                        added++;
                    }
                }
            }

            var nowUtc = DateTime.UtcNow;
            _catalog.FetchedAtUtc = nowUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            return new CatalogSyncResult(
                true,
                updated,
                added,
                $"Live Open Prices sync complete: {updated} updated, {added} added ({_catalog.Items.Count} total items).",
                nowUtc);
        }
        catch (Exception ex)
        {
            return new CatalogSyncResult(false, 0, 0, $"Live sync failed: {ex.Message}", DateTime.UtcNow);
        }
    }

    private static int ParseWeightGrams(JsonElement prodEl)
    {
        if (prodEl.TryGetProperty("product_quantity", out var qEl))
        {
            double val = 0;
            if (qEl.ValueKind == JsonValueKind.Number && qEl.TryGetDouble(out var d)) val = d;
            else if (qEl.ValueKind == JsonValueKind.String)
                double.TryParse(qEl.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out val);

            var unit = prodEl.TryGetProperty("product_quantity_unit", out var uEl)
                ? (uEl.GetString() ?? string.Empty).Trim().ToLowerInvariant()
                : string.Empty;

            if (val > 0)
            {
                return unit switch
                {
                    "g" or "ml" => (int)Math.Round(val),
                    "kg" or "l" => (int)Math.Round(val * 1000.0),
                    "cl" => (int)Math.Round(val * 10.0),
                    _ => 250
                };
            }
        }
        return 250;
    }
}
