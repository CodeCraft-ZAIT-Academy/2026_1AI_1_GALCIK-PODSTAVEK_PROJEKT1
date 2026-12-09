using System.Globalization;

namespace LidlSelfCheckout.Models;

public sealed class VatSummaryLine
{
    public decimal VatRate { get; init; }
    public string RateLabel => $"{(VatRate * 100m).ToString("0.#", CultureInfo.InvariantCulture)}%";
    public decimal GrossAmount { get; init; }
    public decimal NetAmount { get; init; }
    public decimal VatAmount { get; init; }

    public string GrossDisplay => $"€{GrossAmount.ToString("0.00", CultureInfo.InvariantCulture)}";
    public string NetDisplay => $"€{NetAmount.ToString("0.00", CultureInfo.InvariantCulture)}";
    public string VatDisplay => $"€{VatAmount.ToString("0.00", CultureInfo.InvariantCulture)}";
}

public sealed class ReceiptLineSnapshot
{
    public string Name { get; init; } = string.Empty;
    public string Detail { get; init; } = string.Empty;
    public decimal LineTotal { get; init; }
    public decimal Savings { get; init; }
    public decimal VatRate { get; init; }
    public bool HasSavings => Savings > 0m;
    public string VatCode => VatRate >= 0.15m ? "A" : "B";
    public string LineTotalDisplay => $"€{LineTotal.ToString("0.00", CultureInfo.InvariantCulture)}";
    public string SavingsDisplay => $"-€{Savings.ToString("0.00", CultureInfo.InvariantCulture)}";
}

public sealed class ReceiptModel
{
    public string ReceiptNumber { get; init; } = string.Empty;
    public DateTime IssuedAt { get; init; } = DateTime.Now;
    public string StoreName { get; init; } = "Lidl";
    public string LaneNumber { get; init; } = "SCO-04";
    public List<ReceiptLineSnapshot> Lines { get; init; } = new();
    public List<VatSummaryLine> VatSummary { get; init; } = new();
    public decimal SubtotalBeforeDiscounts { get; init; }
    public decimal LidlPlusSavings { get; init; }
    public decimal TotalPaid { get; init; }
    public PaymentMethod PaymentMethod { get; init; }
    public decimal AmountTendered { get; init; }
    public decimal ChangeDue { get; init; }
    public bool IsLidlPlusMember { get; init; }
    public string ExitGateBarcode { get; init; } = string.Empty;
    public string AuthorizationCode { get; init; } = string.Empty;
    public string DataSourceAttribution { get; init; } = "Open Prices / Open Food Facts (EUR)";

    public bool HasSavings => LidlPlusSavings > 0m;
    public bool HasChange => ChangeDue > 0m;
    public int TotalItemCount => Lines.Count;

    public string IssuedAtDisplay => IssuedAt.ToString("yyyy-MM-dd  HH:mm:ss", CultureInfo.InvariantCulture);
    public string TotalPaidDisplay => $"€{TotalPaid.ToString("0.00", CultureInfo.InvariantCulture)}";
    public string LidlPlusSavingsDisplay => $"-€{LidlPlusSavings.ToString("0.00", CultureInfo.InvariantCulture)}";
    public string AmountTenderedDisplay => $"€{AmountTendered.ToString("0.00", CultureInfo.InvariantCulture)}";
    public string ChangeDueDisplay => $"€{ChangeDue.ToString("0.00", CultureInfo.InvariantCulture)}";
    public string PaymentMethodLabel => PaymentMethod switch
    {
        PaymentMethod.CardContactless => "Contactless Card / EMV",
        PaymentMethod.MobilePay => "Lidl Pay / Mobile Wallet",
        PaymentMethod.Cash => "Cash (EUR)",
        _ => PaymentMethod.ToString()
    };
}
