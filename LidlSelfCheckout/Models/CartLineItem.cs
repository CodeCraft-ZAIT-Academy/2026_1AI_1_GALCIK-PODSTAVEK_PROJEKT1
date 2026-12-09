using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace LidlSelfCheckout.Models;

public sealed class CartLineItem : INotifyPropertyChanged
{
    private int _quantity;
    private decimal _weightKg;
    private bool _isVoided;
    private bool _isAgeVerified;
    private bool _isLidlPlusActive;
    private bool _isPlacedOnScale;

    public Guid LineId { get; } = Guid.NewGuid();
    public ProductItem Product { get; }
    public DateTime ScannedAt { get; } = DateTime.Now;

    public CartLineItem(ProductItem product, int quantity = 1, decimal weightKg = 0m, bool isLidlPlusActive = false)
    {
        Product = product;
        _quantity = product.IsWeighed ? 1 : Math.Max(1, quantity);
        _weightKg = product.IsWeighed ? Math.Max(0.01m, Math.Round(weightKg, 3)) : 0m;
        _isLidlPlusActive = isLidlPlusActive;
        _isAgeVerified = !product.AgeRestricted;
    }

    public int Quantity
    {
        get => _quantity;
        set
        {
            if (_quantity == value) return;
            _quantity = Math.Max(1, value);
            OnPropertyChanged();
            NotifyComputedTotals();
        }
    }

    public decimal WeightKg
    {
        get => _weightKg;
        set
        {
            var rounded = Math.Max(0.01m, Math.Round(value, 3));
            if (_weightKg == rounded) return;
            _weightKg = rounded;
            OnPropertyChanged();
            NotifyComputedTotals();
        }
    }

    public bool IsVoided
    {
        get => _isVoided;
        set
        {
            if (_isVoided == value) return;
            _isVoided = value;
            OnPropertyChanged();
            NotifyComputedTotals();
        }
    }

    public bool IsAgeVerified
    {
        get => _isAgeVerified;
        set
        {
            if (_isAgeVerified == value) return;
            _isAgeVerified = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(NeedsAgeApproval));
        }
    }

    public bool IsPlacedOnScale
    {
        get => _isPlacedOnScale;
        set
        {
            if (_isPlacedOnScale == value) return;
            _isPlacedOnScale = value;
            OnPropertyChanged();
        }
    }

    public bool IsLidlPlusActive
    {
        get => _isLidlPlusActive;
        set
        {
            if (_isLidlPlusActive == value) return;
            _isLidlPlusActive = value;
            OnPropertyChanged();
            NotifyComputedTotals();
        }
    }

    public bool NeedsAgeApproval => Product.AgeRestricted && !IsAgeVerified && !IsVoided;
    public bool IsDiscountApplied => !IsVoided && IsLidlPlusActive && Product.HasLidlPlusDiscount;
    public bool CanAdjustQuantity => !IsVoided && !Product.IsWeighed;

    public decimal RegularLineTotal
    {
        get
        {
            if (IsVoided) return 0m;
            return Product.IsWeighed
                ? Math.Round(Product.UnitPrice * WeightKg, 2, MidpointRounding.AwayFromZero)
                : Math.Round(Product.UnitPrice * Quantity, 2, MidpointRounding.AwayFromZero);
        }
    }

    public decimal EffectiveUnitPrice =>
        IsLidlPlusActive && Product.HasLidlPlusDiscount ? Product.LidlPlusPrice!.Value : Product.UnitPrice;

    public decimal EffectiveLineTotal
    {
        get
        {
            if (IsVoided) return 0m;
            return Product.IsWeighed
                ? Math.Round(EffectiveUnitPrice * WeightKg, 2, MidpointRounding.AwayFromZero)
                : Math.Round(EffectiveUnitPrice * Quantity, 2, MidpointRounding.AwayFromZero);
        }
    }

    public decimal LineSavings => Math.Max(0m, Math.Round(RegularLineTotal - EffectiveLineTotal, 2));

    public int ExpectedTotalWeightGrams
    {
        get
        {
            if (IsVoided) return 0;
            if (Product.IsWeighed)
                return (int)Math.Round(WeightKg * 1000m);
            return Math.Max(50, Product.ExpectedWeightGrams) * Quantity;
        }
    }

    public string QuantitySubtitle
    {
        get
        {
            if (Product.IsWeighed)
            {
                return $"{WeightKg.ToString("0.000", CultureInfo.InvariantCulture)} kg × €{Product.UnitPrice.ToString("0.00", CultureInfo.InvariantCulture)}/kg";
            }

            if (Quantity > 1)
            {
                return $"{Quantity} × €{EffectiveUnitPrice.ToString("0.00", CultureInfo.InvariantCulture)}";
            }

            return !string.IsNullOrWhiteSpace(Product.QuantityLabel)
                ? $"{Product.Brand} · {Product.QuantityLabel}"
                : Product.Brand;
        }
    }

    public string EffectiveLineTotalDisplay => $"€{EffectiveLineTotal.ToString("0.00", CultureInfo.InvariantCulture)}";
    public string RegularLineTotalDisplay => $"€{RegularLineTotal.ToString("0.00", CultureInfo.InvariantCulture)}";
    public string LineSavingsDisplay => $"-€{LineSavings.ToString("0.00", CultureInfo.InvariantCulture)}";

    private void NotifyComputedTotals()
    {
        OnPropertyChanged(nameof(NeedsAgeApproval));
        OnPropertyChanged(nameof(IsDiscountApplied));
        OnPropertyChanged(nameof(CanAdjustQuantity));
        OnPropertyChanged(nameof(RegularLineTotal));
        OnPropertyChanged(nameof(EffectiveUnitPrice));
        OnPropertyChanged(nameof(EffectiveLineTotal));
        OnPropertyChanged(nameof(LineSavings));
        OnPropertyChanged(nameof(ExpectedTotalWeightGrams));
        OnPropertyChanged(nameof(QuantitySubtitle));
        OnPropertyChanged(nameof(EffectiveLineTotalDisplay));
        OnPropertyChanged(nameof(RegularLineTotalDisplay));
        OnPropertyChanged(nameof(LineSavingsDisplay));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
