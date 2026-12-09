using System.Globalization;
using System.Text.Json.Serialization;

namespace LidlSelfCheckout.Models;

public sealed class CatalogDocument
{
    [JsonPropertyName("schemaVersion")]
    public string SchemaVersion { get; set; } = "1.0";

    [JsonPropertyName("source")]
    public string Source { get; set; } = string.Empty;

    [JsonPropertyName("sourceApi")]
    public string SourceApi { get; set; } = string.Empty;

    [JsonPropertyName("currency")]
    public string Currency { get; set; } = "EUR";

    [JsonPropertyName("currencySymbol")]
    public string CurrencySymbol { get; set; } = "€";

    [JsonPropertyName("fetchedAtUtc")]
    public string FetchedAtUtc { get; set; } = string.Empty;

    [JsonPropertyName("storeHeader")]
    public StoreHeaderInfo StoreHeader { get; set; } = new();

    [JsonPropertyName("items")]
    public List<ProductItem> Items { get; set; } = new();
}

public sealed class StoreHeaderInfo
{
    [JsonPropertyName("brandName")]
    public string BrandName { get; set; } = "Lidl";

    [JsonPropertyName("laneNumber")]
    public string LaneNumber { get; set; } = "SCO-04";

    [JsonPropertyName("currency")]
    public string Currency { get; set; } = "EUR";

    [JsonPropertyName("defaultTaxIncluded")]
    public bool DefaultTaxIncluded { get; set; } = true;
}

public sealed class ProductItem
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("barcode")]
    public string Barcode { get; set; } = string.Empty;

    [JsonPropertyName("lookupCode")]
    public string? LookupCode { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("brand")]
    public string Brand { get; set; } = string.Empty;

    [JsonPropertyName("category")]
    public string Category { get; set; } = string.Empty;

    [JsonPropertyName("quantityLabel")]
    public string QuantityLabel { get; set; } = string.Empty;

    [JsonPropertyName("unitPrice")]
    public decimal UnitPrice { get; set; }

    [JsonPropertyName("lidlPlusPrice")]
    public decimal? LidlPlusPrice { get; set; }

    [JsonPropertyName("pricingMode")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public PricingMode PricingMode { get; set; } = PricingMode.Unit;

    [JsonPropertyName("isLooseItem")]
    public bool IsLooseItem { get; set; }

    [JsonPropertyName("expectedWeightGrams")]
    public int ExpectedWeightGrams { get; set; }

    [JsonPropertyName("ageRestricted")]
    public bool AgeRestricted { get; set; }

    [JsonPropertyName("vatRate")]
    public decimal VatRate { get; set; } = 0.07m;

    [JsonPropertyName("imageUrl")]
    public string ImageUrl { get; set; } = string.Empty;

    [JsonPropertyName("currency")]
    public string Currency { get; set; } = "EUR";

    [JsonPropertyName("priceDate")]
    public string PriceDate { get; set; } = string.Empty;

    [JsonPropertyName("storeLocation")]
    public string StoreLocation { get; set; } = string.Empty;

    [JsonPropertyName("openPricesId")]
    public int OpenPricesId { get; set; }

    [JsonPropertyName("sourceUrl")]
    public string SourceUrl { get; set; } = string.Empty;

    [JsonIgnore]
    public bool HasLidlPlusDiscount => LidlPlusPrice.HasValue && LidlPlusPrice.Value > 0 && LidlPlusPrice.Value < UnitPrice;

    [JsonIgnore]
    public decimal LidlPlusSavingsPerUnit => HasLidlPlusDiscount ? Math.Round(UnitPrice - LidlPlusPrice!.Value, 2) : 0m;

    [JsonIgnore]
    public bool IsWeighed => PricingMode == PricingMode.WeightKg;

    [JsonIgnore]
    public bool HasImage => !string.IsNullOrWhiteSpace(ImageUrl);

    [JsonIgnore]
    public string DisplayCode => !string.IsNullOrWhiteSpace(Barcode)
        ? Barcode
        : !string.IsNullOrWhiteSpace(LookupCode) ? $"#{LookupCode}" : Id;

    [JsonIgnore]
    public string PriceDisplay => IsWeighed
        ? $"€{UnitPrice.ToString("0.00", CultureInfo.InvariantCulture)} / kg"
        : $"€{UnitPrice.ToString("0.00", CultureInfo.InvariantCulture)}";

    [JsonIgnore]
    public string LidlPlusPriceDisplay => HasLidlPlusDiscount
        ? $"€{LidlPlusPrice!.Value.ToString("0.00", CultureInfo.InvariantCulture)}"
        : string.Empty;

    [JsonIgnore]
    public string Monogram
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Name)) return "LD";
            var parts = Name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
                return $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[1][0])}";
            return Name.Length >= 2
                ? Name[..2].ToUpperInvariant()
                : Name.ToUpperInvariant();
        }
    }
}
