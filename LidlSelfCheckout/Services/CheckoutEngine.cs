using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using LidlSelfCheckout.Models;

namespace LidlSelfCheckout.Services;

/// <summary>
/// Pure, deterministic Lidl self-checkout state machine managing cart lines, Lidl Plus discounts,
/// bagging scale verification, 18+ age verification gates, VAT breakdown, and receipt issuance.
/// </summary>
public sealed class CheckoutEngine : INotifyPropertyChanged
{
    public const string DefaultAttendantPin = "1234";
    public const int ScaleToleranceGrams = 35;

    private bool _isLidlPlusActive;
    private string _lidlPlusMemberCode = string.Empty;
    private bool _strictBaggingScaleEnabled;
    private int _baggingScaleActualGrams;
    private int _ownBagTareGrams;
    private int _receiptSequence = 1;
    private ReceiptModel? _lastReceipt;

    public ObservableCollection<CartLineItem> Lines { get; } = new();

    public bool IsLidlPlusActive
    {
        get => _isLidlPlusActive;
        private set
        {
            if (_isLidlPlusActive == value) return;
            _isLidlPlusActive = value;
            OnPropertyChanged();
            NotifySummaryChanged();
        }
    }

    public string LidlPlusMemberCode
    {
        get => _lidlPlusMemberCode;
        private set
        {
            if (_lidlPlusMemberCode == value) return;
            _lidlPlusMemberCode = value;
            OnPropertyChanged();
        }
    }

    public bool StrictBaggingScaleEnabled
    {
        get => _strictBaggingScaleEnabled;
        set
        {
            if (_strictBaggingScaleEnabled == value) return;
            _strictBaggingScaleEnabled = value;
            if (!value)
            {
                // Auto-sync actual bagging scale weight to expected weight when relaxed
                _baggingScaleActualGrams = ExpectedBaggingWeightGrams + _ownBagTareGrams;
                foreach (var line in Lines.Where(l => !l.IsVoided)) line.IsPlacedOnScale = true;
            }
            OnPropertyChanged();
            NotifyScaleAndSummaryChanged();
        }
    }

    public int OwnBagTareGrams
    {
        get => _ownBagTareGrams;
        private set
        {
            if (_ownBagTareGrams == value) return;
            _ownBagTareGrams = value;
            OnPropertyChanged();
            NotifyScaleAndSummaryChanged();
        }
    }

    public int BaggingScaleActualGrams
    {
        get => _baggingScaleActualGrams;
        private set
        {
            if (_baggingScaleActualGrams == value) return;
            _baggingScaleActualGrams = Math.Max(0, value);
            OnPropertyChanged();
            NotifyScaleAndSummaryChanged();
        }
    }

    public ReceiptModel? LastReceipt
    {
        get => _lastReceipt;
        private set
        {
            _lastReceipt = value;
            OnPropertyChanged();
        }
    }

    public int ActiveItemCount => Lines.Where(l => !l.IsVoided).Sum(l => l.Product.IsWeighed ? 1 : l.Quantity);
    public bool HasActiveItems => Lines.Any(l => !l.IsVoided);

    public decimal SubtotalBeforeDiscounts =>
        Math.Round(Lines.Where(l => !l.IsVoided).Sum(l => l.RegularLineTotal), 2);

    public decimal TotalSavings =>
        Math.Round(Lines.Where(l => !l.IsVoided).Sum(l => l.LineSavings), 2);

    public decimal TotalDue =>
        Math.Round(Lines.Where(l => !l.IsVoided).Sum(l => l.EffectiveLineTotal), 2);

    public decimal PotentialLidlPlusSavings =>
        IsLidlPlusActive
            ? 0m
            : Math.Round(Lines
                .Where(l => !l.IsVoided && l.Product.HasLidlPlusDiscount)
                .Sum(l => l.Product.LidlPlusSavingsPerUnit * l.Quantity), 2);

    public bool HasPotentialLidlPlusSavings => PotentialLidlPlusSavings > 0m;
    public bool HasAppliedSavings => TotalSavings > 0m;

    public bool HasPendingAgeVerification => Lines.Any(l => l.NeedsAgeApproval);

    public int ExpectedBaggingWeightGrams => Lines.Where(l => !l.IsVoided).Sum(l => l.ExpectedTotalWeightGrams);

    public int NetBaggingWeightGrams => Math.Max(0, BaggingScaleActualGrams - OwnBagTareGrams);

    public int BaggingWeightDeltaGrams => NetBaggingWeightGrams - ExpectedBaggingWeightGrams;

    public ScaleStatus CurrentScaleStatus
    {
        get
        {
            int delta = BaggingWeightDeltaGrams;
            if (delta > ScaleToleranceGrams) return ScaleStatus.UnexpectedItem;
            if (StrictBaggingScaleEnabled && delta < -ScaleToleranceGrams) return ScaleStatus.AwaitingItem;
            return ScaleStatus.Balanced;
        }
    }

    public bool IsScaleBlocked => CurrentScaleStatus != ScaleStatus.Balanced;

    public bool CanProceedToPayment => HasActiveItems && !IsScaleBlocked;

    public string ExpectedWeightDisplay => $"{(ExpectedBaggingWeightGrams / 1000.0).ToString("0.000", CultureInfo.InvariantCulture)} kg";
    public string ActualWeightDisplay => $"{(NetBaggingWeightGrams / 1000.0).ToString("0.000", CultureInfo.InvariantCulture)} kg";
    public string TotalDueDisplay => $"€{TotalDue.ToString("0.00", CultureInfo.InvariantCulture)}";
    public string TotalSavingsDisplay => $"-€{TotalSavings.ToString("0.00", CultureInfo.InvariantCulture)}";
    public string PotentialSavingsDisplay => $"€{PotentialLidlPlusSavings.ToString("0.00", CultureInfo.InvariantCulture)}";

    public CartLineItem AddUnitItem(ProductItem product, int quantity = 1)
    {
        ArgumentNullException.ThrowIfNull(product);
        if (product.IsWeighed)
            throw new InvalidOperationException($"Product '{product.Name}' is weighed and requires AddWeighedItem.");

        int qty = Math.Max(1, quantity);

        // Merge with existing active line of same product if not age-restricted or already verified
        var existing = Lines.FirstOrDefault(l =>
            !l.IsVoided &&
            string.Equals(l.Product.Id, product.Id, StringComparison.OrdinalIgnoreCase) &&
            !l.Product.IsWeighed);

        CartLineItem target;
        if (existing is not null)
        {
            existing.Quantity += qty;
            if (StrictBaggingScaleEnabled) existing.IsPlacedOnScale = false;
            target = existing;
        }
        else
        {
            target = new CartLineItem(product, qty, 0m, IsLidlPlusActive)
            {
                IsPlacedOnScale = !StrictBaggingScaleEnabled
            };
            Lines.Add(target);
        }

        if (!StrictBaggingScaleEnabled)
        {
            _baggingScaleActualGrams = ExpectedBaggingWeightGrams + OwnBagTareGrams;
        }

        NotifyScaleAndSummaryChanged();
        return target;
    }

    public CartLineItem AddWeighedItem(ProductItem product, decimal weightKg)
    {
        ArgumentNullException.ThrowIfNull(product);
        if (weightKg <= 0m)
            throw new ArgumentOutOfRangeException(nameof(weightKg), "Weight must be positive.");

        var line = new CartLineItem(product, 1, weightKg, IsLidlPlusActive)
        {
            IsPlacedOnScale = !StrictBaggingScaleEnabled
        };
        Lines.Add(line);

        if (!StrictBaggingScaleEnabled)
        {
            _baggingScaleActualGrams = ExpectedBaggingWeightGrams + OwnBagTareGrams;
        }

        NotifyScaleAndSummaryChanged();
        return line;
    }

    public void IncrementLine(CartLineItem line)
    {
        if (line.IsVoided || line.Product.IsWeighed) return;
        line.Quantity += 1;
        if (!StrictBaggingScaleEnabled)
            _baggingScaleActualGrams = ExpectedBaggingWeightGrams + OwnBagTareGrams;
        else
            line.IsPlacedOnScale = false;
        NotifyScaleAndSummaryChanged();
    }

    public void DecrementLine(CartLineItem line)
    {
        if (line.IsVoided || line.Product.IsWeighed) return;
        if (line.Quantity <= 1)
        {
            VoidLine(line);
            return;
        }

        line.Quantity -= 1;
        if (!StrictBaggingScaleEnabled)
            _baggingScaleActualGrams = ExpectedBaggingWeightGrams + OwnBagTareGrams;
        NotifyScaleAndSummaryChanged();
    }

    public void VoidLine(CartLineItem line)
    {
        if (line.IsVoided) return;
        line.IsVoided = true;
        if (!StrictBaggingScaleEnabled)
            _baggingScaleActualGrams = ExpectedBaggingWeightGrams + OwnBagTareGrams;
        NotifyScaleAndSummaryChanged();
    }

    public void ActivateLidlPlus(string memberCode = "LIDLPLUS-EUR-ACTIVE")
    {
        LidlPlusMemberCode = string.IsNullOrWhiteSpace(memberCode) ? "LIDLPLUS-EUR-ACTIVE" : memberCode.Trim();
        foreach (var line in Lines)
        {
            line.IsLidlPlusActive = true;
        }
        IsLidlPlusActive = true;
    }

    public void DeactivateLidlPlus()
    {
        LidlPlusMemberCode = string.Empty;
        foreach (var line in Lines)
        {
            line.IsLidlPlusActive = false;
        }
        IsLidlPlusActive = false;
    }

    public void PlaceExpectedItemsOnScale()
    {
        foreach (var line in Lines.Where(l => !l.IsVoided))
            line.IsPlacedOnScale = true;
        BaggingScaleActualGrams = ExpectedBaggingWeightGrams + OwnBagTareGrams;
    }

    public void AddOwnBagTare(int bagWeightGrams = 120)
    {
        int added = Math.Clamp(bagWeightGrams, 20, 1500);
        _ownBagTareGrams += added;
        _baggingScaleActualGrams += added;
        OnPropertyChanged(nameof(OwnBagTareGrams));
        OnPropertyChanged(nameof(BaggingScaleActualGrams));
        NotifyScaleAndSummaryChanged();
    }

    public void SimulateUnexpectedWeight(int extraGrams = 350)
    {
        BaggingScaleActualGrams = Math.Max(BaggingScaleActualGrams, ExpectedBaggingWeightGrams + OwnBagTareGrams) + Math.Max(80, extraGrams);
    }

    public bool OverrideScaleWithAttendantPin(string pin)
    {
        if (!ValidateAttendantPin(pin)) return false;
        PlaceExpectedItemsOnScale();
        return true;
    }

    public bool ApproveAgeVerification(string pin)
    {
        if (!ValidateAttendantPin(pin)) return false;
        foreach (var line in Lines.Where(l => l.NeedsAgeApproval))
        {
            line.IsAgeVerified = true;
        }
        NotifySummaryChanged();
        return true;
    }

    public static bool ValidateAttendantPin(string? pin) =>
        string.Equals(pin?.Trim(), DefaultAttendantPin, StringComparison.Ordinal);

    public ReceiptModel CompletePayment(PaymentMethod method, decimal tenderedAmount, string laneNumber = "SCO-04")
    {
        if (!HasActiveItems)
            throw new InvalidOperationException("Cannot complete payment with an empty basket.");
        if (HasPendingAgeVerification)
            throw new InvalidOperationException("Age verification (18+) is still pending.");
        if (IsScaleBlocked)
            throw new InvalidOperationException("Resolve bagging area scale discrepancy before payment.");

        decimal total = TotalDue;
        decimal paid = method == PaymentMethod.Cash ? Math.Round(tenderedAmount, 2) : total;
        if (paid < total)
            throw new InvalidOperationException($"Tendered amount (€{paid:0.00}) is less than total due (€{total:0.00}).");

        decimal change = Math.Round(paid - total, 2);
        var activeLines = Lines.Where(l => !l.IsVoided).ToList();

        // Compute VAT breakdown (EU retail prices are VAT-inclusive)
        var vatSummary = activeLines
            .GroupBy(l => l.Product.VatRate)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                decimal gross = Math.Round(g.Sum(x => x.EffectiveLineTotal), 2);
                decimal net = Math.Round(gross / (1m + g.Key), 2, MidpointRounding.AwayFromZero);
                decimal vat = Math.Round(gross - net, 2);
                return new VatSummaryLine
                {
                    VatRate = g.Key,
                    GrossAmount = gross,
                    NetAmount = net,
                    VatAmount = vat
                };
            })
            .ToList();

        var now = DateTime.Now;
        var receiptNum = $"{laneNumber.Replace("-", "")}-{now:yyyyMMdd}-{_receiptSequence:0000}";
        _receiptSequence++;

        var receipt = new ReceiptModel
        {
            ReceiptNumber = receiptNum,
            IssuedAt = now,
            StoreName = "Lidl",
            LaneNumber = laneNumber,
            Lines = activeLines.Select(l => new ReceiptLineSnapshot
            {
                Name = l.Product.Name,
                Detail = l.QuantitySubtitle,
                LineTotal = l.EffectiveLineTotal,
                Savings = l.LineSavings,
                VatRate = l.Product.VatRate
            }).ToList(),
            VatSummary = vatSummary,
            SubtotalBeforeDiscounts = SubtotalBeforeDiscounts,
            LidlPlusSavings = TotalSavings,
            TotalPaid = total,
            PaymentMethod = method,
            AmountTendered = paid,
            ChangeDue = change,
            IsLidlPlusMember = IsLidlPlusActive,
            ExitGateBarcode = $"LIDL{now:yyMMddHHmm}{_receiptSequence:000}",
            AuthorizationCode = method == PaymentMethod.Cash ? "CASH-DRAWER-OK" : $"AUTH-{Random.Shared.Next(100000, 999999)}",
            DataSourceAttribution = "Prices sourced from Open Prices & Open Food Facts (EUR)"
        };

        LastReceipt = receipt;
        return receipt;
    }

    public void ResetTransaction()
    {
        Lines.Clear();
        _isLidlPlusActive = false;
        _lidlPlusMemberCode = string.Empty;
        _ownBagTareGrams = 0;
        _baggingScaleActualGrams = 0;

        OnPropertyChanged(nameof(IsLidlPlusActive));
        OnPropertyChanged(nameof(LidlPlusMemberCode));
        OnPropertyChanged(nameof(OwnBagTareGrams));
        OnPropertyChanged(nameof(BaggingScaleActualGrams));
        NotifyScaleAndSummaryChanged();
    }

    private void NotifyScaleAndSummaryChanged()
    {
        OnPropertyChanged(nameof(ExpectedBaggingWeightGrams));
        OnPropertyChanged(nameof(NetBaggingWeightGrams));
        OnPropertyChanged(nameof(BaggingWeightDeltaGrams));
        OnPropertyChanged(nameof(CurrentScaleStatus));
        OnPropertyChanged(nameof(IsScaleBlocked));
        OnPropertyChanged(nameof(ExpectedWeightDisplay));
        OnPropertyChanged(nameof(ActualWeightDisplay));
        NotifySummaryChanged();
    }

    private void NotifySummaryChanged()
    {
        OnPropertyChanged(nameof(ActiveItemCount));
        OnPropertyChanged(nameof(HasActiveItems));
        OnPropertyChanged(nameof(SubtotalBeforeDiscounts));
        OnPropertyChanged(nameof(TotalSavings));
        OnPropertyChanged(nameof(TotalDue));
        OnPropertyChanged(nameof(PotentialLidlPlusSavings));
        OnPropertyChanged(nameof(HasPotentialLidlPlusSavings));
        OnPropertyChanged(nameof(HasAppliedSavings));
        OnPropertyChanged(nameof(HasPendingAgeVerification));
        OnPropertyChanged(nameof(CanProceedToPayment));
        OnPropertyChanged(nameof(TotalDueDisplay));
        OnPropertyChanged(nameof(TotalSavingsDisplay));
        OnPropertyChanged(nameof(PotentialSavingsDisplay));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
