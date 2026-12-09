using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using LidlSelfCheckout.Models;
using LidlSelfCheckout.Services;

namespace LidlSelfCheckout.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly ICatalogService _catalogService;
    private readonly KioskSoundService _sound;
    private readonly Random _rng = new();
    private readonly Func<double> _crashRollProvider;
    private readonly double _crashChance;

    private KioskScreen _currentScreen = KioskScreen.Welcome;
    private ActiveOverlay _activeOverlay = ActiveOverlay.None;

    private bool _isCrashed;
    private string _crashErrorCode = string.Empty;
    private string _crashActionName = string.Empty;
    private string _crashTimestampDisplay = string.Empty;
    private string _crashDiagnosticDetails = string.Empty;

    private string _statusMessage = "Ready — scan an item or select Bakery / Fruit & Veg.";
    private bool _isStatusError;
    private string _catalogSummaryText = "Loading real Lidl EUR catalog...";
    private bool _isCatalogLoading = true;
    private bool _isSyncingPrices;
    private bool _isMuted;
    private CartLineItem? _lastScannedLine;

    // Catalog Lookup overlay state
    private string _selectedCatalogCategory = "All";
    private string _catalogSearchQuery = string.Empty;
    private ProductItem? _pendingLooseProduct;
    private decimal _pendingWeightKg = 0.500m;
    private int _pendingLooseQuantity = 1;

    // Barcode Keypad overlay state
    private string _barcodeInput = string.Empty;
    private string _barcodeLookupStatus = string.Empty;
    private bool _isBarcodeLookupLoading;

    // Attendant Modal state
    private AttendantReason _attendantReason = AttendantReason.StaffHelp;
    private string _attendantPinInput = string.Empty;
    private string _attendantError = string.Empty;
    private ProductItem? _pendingPricelessProduct;
    private string _attendantShelfPriceInput = string.Empty;

    // Payment Overlay state
    private PaymentMethod _selectedPaymentMethod = PaymentMethod.CardContactless;
    private decimal _cashInsertedEur;
    private bool _isPaymentProcessing;
    private string _paymentStatusMessage = string.Empty;

    // Hardware scanner simulator quick bar
    private string _quickScanCode = string.Empty;

    public MainViewModel(
        ICatalogService catalogService,
        CheckoutEngine engine,
        KioskSoundService sound,
        LocalizationService loc,
        Func<double>? crashRollProvider = null,
        double crashChance = 0.50)
    {
        _catalogService = catalogService;
        Engine = engine;
        _sound = sound;
        Loc = loc;
        _crashRollProvider = crashRollProvider ?? (() => _rng.NextDouble());
        _crashChance = Math.Clamp(crashChance, 0.0, 1.0);

        Engine.PropertyChanged += (_, _) => OnEngineStateChanged();
        Loc.PropertyChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(ScaleBannerText));
            OnPropertyChanged(nameof(CurrentLanguage));
        };

        CatalogCategories = new ObservableCollection<string>
        {
            "All",
            "Bakery",
            "Fruit & Veg",
            "Lidl Plus",
            "Drinks",
            "Chilled & Dairy",
            "Snacks & Sweets",
            "Pantry & Grocery"
        };

        // Navigation & Header commands
        StartCheckoutCommand = new RelayCommand(StartCheckout, () => !IsCrashed);
        ReturnToWelcomeCommand = new RelayCommand(ReturnToWelcome, () => !IsCrashed && !Engine.HasActiveItems);
        SetLanguageCommand = new RelayCommand(p => SetLanguage(p?.ToString()));
        ToggleMuteCommand = new RelayCommand(ToggleMute);
        SyncLivePricesCommand = new AsyncRelayCommand(SyncLivePricesAsync);

        // Checkout Action commands
        OpenCatalogCommand = new RelayCommand(p => OpenCatalog(p?.ToString() ?? "All"));
        OpenBarcodeKeypadCommand = new RelayCommand(OpenBarcodeKeypad);
        OpenLidlPlusCommand = new RelayCommand(OpenLidlPlus);
        OpenAttendantHelpCommand = new RelayCommand(() => OpenAttendantModal(AttendantReason.StaffHelp));
        UseOwnBagCommand = new RelayCommand(UseOwnBag);
        ProceedToPaymentCommand = new RelayCommand(ProceedToPayment, () => !IsCrashed && Engine.CanProceedToPayment);
        CloseOverlayCommand = new RelayCommand(CloseOverlay, () => !IsCrashed && !IsPaymentProcessing);

        // Cart line commands
        IncrementLineCommand = new RelayCommand(p => { if (p is CartLineItem line) { _sound.PlayTap(); Engine.IncrementLine(line); } });
        DecrementLineCommand = new RelayCommand(p => { if (p is CartLineItem line) { _sound.PlayTap(); Engine.DecrementLine(line); } });
        VoidLineCommand = new RelayCommand(p => { if (p is CartLineItem line) { _sound.PlayTap(); Engine.VoidLine(line); SetStatus($"Removed '{line.Product.Name}' from basket."); } });

        // Catalog overlay commands
        SelectCatalogCategoryCommand = new RelayCommand(p => { SelectedCatalogCategory = p?.ToString() ?? "All"; _sound.PlayTap(); });
        ClearCatalogSearchCommand = new RelayCommand(() => CatalogSearchQuery = string.Empty);
        SelectCatalogProductCommand = new RelayCommand(p => { if (p is ProductItem item) SelectCatalogProduct(item); });
        CancelLooseSelectionCommand = new RelayCommand(() => { PendingLooseProduct = null; _sound.PlayTap(); });
        SetWeightPresetCommand = new RelayCommand(p =>
        {
            if (p is not null && decimal.TryParse(p.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var kg))
            {
                PendingWeightKg = kg;
                _sound.PlayTap();
            }
        });
        IncrementLooseQtyCommand = new RelayCommand(() => { PendingLooseQuantity = Math.Min(24, PendingLooseQuantity + 1); _sound.PlayTap(); });
        DecrementLooseQtyCommand = new RelayCommand(() => { PendingLooseQuantity = Math.Max(1, PendingLooseQuantity - 1); _sound.PlayTap(); });
        ConfirmLooseProductCommand = new RelayCommand(ConfirmLooseProduct, () => !IsCrashed && PendingLooseProduct is not null);

        // Barcode keypad commands
        AppendBarcodeDigitCommand = new RelayCommand(p =>
        {
            var digit = p?.ToString();
            if (!string.IsNullOrEmpty(digit) && BarcodeInput.Length < 14)
            {
                BarcodeInput += digit;
                _sound.PlayTap();
            }
        });
        BackspaceBarcodeCommand = new RelayCommand(() =>
        {
            if (BarcodeInput.Length > 0)
            {
                BarcodeInput = BarcodeInput[..^1];
                _sound.PlayTap();
            }
        });
        ClearBarcodeCommand = new RelayCommand(() => { BarcodeInput = string.Empty; BarcodeLookupStatus = string.Empty; _sound.PlayTap(); });
        SubmitBarcodeCommand = new AsyncRelayCommand(() => ScanBarcodeStringAsync(BarcodeInput, fromKeypadOverlay: true), () => !IsCrashed && !string.IsNullOrWhiteSpace(BarcodeInput));
        FillSampleBarcodeCommand = new RelayCommand(p =>
        {
            if (p is ProductItem item)
            {
                BarcodeInput = item.Barcode;
                _sound.PlayTap();
            }
        });

        // Lidl Plus commands
        ActivateLidlPlusCommand = new RelayCommand(ActivateLidlPlus);
        DeactivateLidlPlusCommand = new RelayCommand(DeactivateLidlPlus);

        // Attendant commands
        AppendAttendantPinCommand = new RelayCommand(p =>
        {
            var d = p?.ToString();
            if (!string.IsNullOrEmpty(d) && AttendantPinInput.Length < 6)
            {
                AttendantPinInput += d;
                AttendantError = string.Empty;
                _sound.PlayTap();
            }
        });
        ClearAttendantPinCommand = new RelayCommand(() => { AttendantPinInput = string.Empty; AttendantError = string.Empty; _sound.PlayTap(); });
        ConfirmAttendantActionCommand = new RelayCommand(ConfirmAttendantAction);
        CancelTransactionCommand = new RelayCommand(CancelEntireTransaction);

        // Payment commands
        SelectPaymentMethodCommand = new RelayCommand(p =>
        {
            if (Enum.TryParse<PaymentMethod>(p?.ToString(), out var method))
            {
                SelectedPaymentMethod = method;
                PaymentStatusMessage = string.Empty;
                _sound.PlayTap();
            }
        });
        AddCashTenderCommand = new RelayCommand(p =>
        {
            if (p is not null && decimal.TryParse(p.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var amt))
            {
                CashInsertedEur = Math.Round(CashInsertedEur + amt, 2);
                _sound.PlayTap();
            }
        });
        SetExactCashCommand = new RelayCommand(() => { CashInsertedEur = Engine.TotalDue; _sound.PlayTap(); });
        ResetCashTenderCommand = new RelayCommand(() => { CashInsertedEur = 0m; _sound.PlayTap(); });
        ExecutePaymentCommand = new AsyncRelayCommand(ExecutePaymentAsync, CanExecutePayment);

        // Receipt command
        StartNewCustomerCommand = new RelayCommand(StartNewCustomer);

        // Hardware Simulator Bezel commands
        ScanRandomRealItemCommand = new RelayCommand(ScanRandomRealItem, () => !IsCrashed && _catalogService.Items.Count > 0);
        QuickScanSubmitCommand = new AsyncRelayCommand(() => ScanBarcodeStringAsync(QuickScanCode, fromKeypadOverlay: false), () => !IsCrashed && !string.IsNullOrWhiteSpace(QuickScanCode));
        PlaceItemsOnScaleCommand = new RelayCommand(PlaceItemsOnScale);
        SimulateUnexpectedItemCommand = new RelayCommand(SimulateUnexpectedItem);
        ToggleStrictScaleCommand = new RelayCommand(() =>
        {
            Engine.StrictBaggingScaleEnabled = !Engine.StrictBaggingScaleEnabled;
            _sound.PlayTap();
            SetStatus(Engine.StrictBaggingScaleEnabled
                ? "Strict bagging scale enabled — place scanned items on scale to verify weight."
                : "Auto bagging scale enabled — items settle automatically.");
        });
    }

    public CheckoutEngine Engine { get; }
    public LocalizationService Loc { get; }

    public ObservableCollection<string> CatalogCategories { get; }
    public ObservableCollection<ProductItem> FilteredCatalogItems { get; } = new();
    public ObservableCollection<ProductItem> LidlPlusOfferItems { get; } = new();
    public ObservableCollection<ProductItem> SampleBarcodeItems { get; } = new();

    public KioskLanguage CurrentLanguage => Loc.Language;

    public KioskScreen CurrentScreen
    {
        get => _currentScreen;
        set => SetProperty(ref _currentScreen, value);
    }

    public ActiveOverlay ActiveOverlay
    {
        get => _activeOverlay;
        set
        {
            if (SetProperty(ref _activeOverlay, value))
            {
                OnPropertyChanged(nameof(HasActiveOverlay));
            }
        }
    }

    public bool HasActiveOverlay => ActiveOverlay != ActiveOverlay.None;

    public bool IsCrashed
    {
        get => _isCrashed;
        private set
        {
            if (SetProperty(ref _isCrashed, value))
            {
                OnPropertyChanged(nameof(IsOperational));
            }
        }
    }

    public bool IsOperational => !IsCrashed;

    public string CrashErrorCode
    {
        get => _crashErrorCode;
        private set => SetProperty(ref _crashErrorCode, value);
    }

    public string CrashActionName
    {
        get => _crashActionName;
        private set => SetProperty(ref _crashActionName, value);
    }

    public string CrashTimestampDisplay
    {
        get => _crashTimestampDisplay;
        private set => SetProperty(ref _crashTimestampDisplay, value);
    }

    public string CrashDiagnosticDetails
    {
        get => _crashDiagnosticDetails;
        private set => SetProperty(ref _crashDiagnosticDetails, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public bool IsStatusError
    {
        get => _isStatusError;
        set => SetProperty(ref _isStatusError, value);
    }

    public string CatalogSummaryText
    {
        get => _catalogSummaryText;
        set => SetProperty(ref _catalogSummaryText, value);
    }

    public bool IsCatalogLoading
    {
        get => _isCatalogLoading;
        set => SetProperty(ref _isCatalogLoading, value);
    }

    public bool IsSyncingPrices
    {
        get => _isSyncingPrices;
        set => SetProperty(ref _isSyncingPrices, value);
    }

    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            if (SetProperty(ref _isMuted, value))
            {
                _sound.IsMuted = value;
                OnPropertyChanged(nameof(MuteButtonLabel));
            }
        }
    }

    public string MuteButtonLabel => IsMuted ? "Sound Off" : "Sound On";

    public CartLineItem? LastScannedLine
    {
        get => _lastScannedLine;
        set => SetProperty(ref _lastScannedLine, value);
    }

    public string ScaleBannerText => Engine.CurrentScaleStatus switch
    {
        ScaleStatus.AwaitingItem => Loc.BaggingAwaitingLabel,
        ScaleStatus.UnexpectedItem => Loc.BaggingUnexpectedLabel,
        _ => Loc.BaggingBalancedLabel
    };

    // Catalog overlay bindings
    public string SelectedCatalogCategory
    {
        get => _selectedCatalogCategory;
        set
        {
            if (SetProperty(ref _selectedCatalogCategory, value))
                RefreshCatalogFilter();
        }
    }

    public string CatalogSearchQuery
    {
        get => _catalogSearchQuery;
        set
        {
            if (SetProperty(ref _catalogSearchQuery, value))
                RefreshCatalogFilter();
        }
    }

    public ProductItem? PendingLooseProduct
    {
        get => _pendingLooseProduct;
        set
        {
            if (SetProperty(ref _pendingLooseProduct, value))
            {
                OnPropertyChanged(nameof(HasPendingLooseProduct));
                OnPropertyChanged(nameof(IsPendingLooseWeighed));
                OnPropertyChanged(nameof(IsPendingLooseCounted));
                OnPropertyChanged(nameof(PendingLooseTotalDisplay));
                ConfirmLooseProductCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasPendingLooseProduct => PendingLooseProduct is not null;
    public bool IsPendingLooseWeighed => PendingLooseProduct?.IsWeighed == true;
    public bool IsPendingLooseCounted => PendingLooseProduct is not null && !PendingLooseProduct.IsWeighed;

    public decimal PendingWeightKg
    {
        get => _pendingWeightKg;
        set
        {
            var clamped = Math.Clamp(Math.Round(value, 3), 0.050m, 5.000m);
            if (SetProperty(ref _pendingWeightKg, clamped))
            {
                OnPropertyChanged(nameof(PendingWeightDisplay));
                OnPropertyChanged(nameof(PendingLooseTotalDisplay));
            }
        }
    }

    public string PendingWeightDisplay => $"{PendingWeightKg.ToString("0.000", CultureInfo.InvariantCulture)} kg";

    public int PendingLooseQuantity
    {
        get => _pendingLooseQuantity;
        set
        {
            var clamped = Math.Clamp(value, 1, 24);
            if (SetProperty(ref _pendingLooseQuantity, clamped))
            {
                OnPropertyChanged(nameof(PendingLooseTotalDisplay));
            }
        }
    }

    public string PendingLooseTotalDisplay
    {
        get
        {
            if (PendingLooseProduct is null) return "€0.00";
            var total = PendingLooseProduct.IsWeighed
                ? Math.Round(PendingLooseProduct.UnitPrice * PendingWeightKg, 2, MidpointRounding.AwayFromZero)
                : Math.Round(PendingLooseProduct.UnitPrice * PendingLooseQuantity, 2, MidpointRounding.AwayFromZero);
            return $"€{total.ToString("0.00", CultureInfo.InvariantCulture)}";
        }
    }

    // Barcode keypad bindings
    public string BarcodeInput
    {
        get => _barcodeInput;
        set
        {
            if (SetProperty(ref _barcodeInput, value))
                SubmitBarcodeCommand.RaiseCanExecuteChanged();
        }
    }

    public string BarcodeLookupStatus
    {
        get => _barcodeLookupStatus;
        set => SetProperty(ref _barcodeLookupStatus, value);
    }

    public bool IsBarcodeLookupLoading
    {
        get => _isBarcodeLookupLoading;
        set => SetProperty(ref _isBarcodeLookupLoading, value);
    }

    // Attendant Modal bindings
    public AttendantReason AttendantReason
    {
        get => _attendantReason;
        set
        {
            if (SetProperty(ref _attendantReason, value))
            {
                OnPropertyChanged(nameof(AttendantHeading));
                OnPropertyChanged(nameof(AttendantDescription));
                OnPropertyChanged(nameof(IsPriceEntryMode));
            }
        }
    }

    public bool IsPriceEntryMode => AttendantReason == AttendantReason.PriceEntryForLiveScan;

    public string AttendantHeading => AttendantReason switch
    {
        AttendantReason.AgeVerification => "Age Verification Required (18+)",
        AttendantReason.ScaleMismatch => "Bagging Scale Override",
        AttendantReason.PriceEntryForLiveScan => "Verified Shelf Price Entry",
        _ => "Store Attendant Assistance"
    };

    public string AttendantDescription => AttendantReason switch
    {
        AttendantReason.AgeVerification => "This basket contains an age-restricted alcoholic product. Verify customer ID (18+) and enter attendant PIN.",
        AttendantReason.ScaleMismatch => "A bagging area weight mismatch was detected. Inspect items on the scale and enter attendant PIN to clear.",
        AttendantReason.PriceEntryForLiveScan => $"'{PendingPricelessProduct?.Name}' was found via Open Food Facts, but has no EUR price on Open Prices yet. Enter verified shelf price and attendant PIN.",
        _ => "A store colleague has been notified. Enter staff PIN to manage transaction or void basket."
    };

    public string AttendantPinInput
    {
        get => _attendantPinInput;
        set
        {
            if (SetProperty(ref _attendantPinInput, value))
                OnPropertyChanged(nameof(AttendantPinMasked));
        }
    }

    public string AttendantPinMasked => new('●', AttendantPinInput.Length);

    public string AttendantError
    {
        get => _attendantError;
        set => SetProperty(ref _attendantError, value);
    }

    public ProductItem? PendingPricelessProduct
    {
        get => _pendingPricelessProduct;
        set
        {
            if (SetProperty(ref _pendingPricelessProduct, value))
                OnPropertyChanged(nameof(AttendantDescription));
        }
    }

    public string AttendantShelfPriceInput
    {
        get => _attendantShelfPriceInput;
        set => SetProperty(ref _attendantShelfPriceInput, value);
    }

    // Payment overlay bindings
    public PaymentMethod SelectedPaymentMethod
    {
        get => _selectedPaymentMethod;
        set
        {
            if (SetProperty(ref _selectedPaymentMethod, value))
            {
                OnPropertyChanged(nameof(IsCashPaymentSelected));
                OnPropertyChanged(nameof(IsElectronicPaymentSelected));
                ExecutePaymentCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsCashPaymentSelected => SelectedPaymentMethod == PaymentMethod.Cash;
    public bool IsElectronicPaymentSelected => SelectedPaymentMethod != PaymentMethod.Cash;

    public decimal CashInsertedEur
    {
        get => _cashInsertedEur;
        set
        {
            if (SetProperty(ref _cashInsertedEur, Math.Max(0m, value)))
            {
                OnPropertyChanged(nameof(CashInsertedDisplay));
                OnPropertyChanged(nameof(CashRemainingDisplay));
                OnPropertyChanged(nameof(CashChangeDisplay));
                OnPropertyChanged(nameof(HasCashChange));
                ExecutePaymentCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string CashInsertedDisplay => $"€{CashInsertedEur.ToString("0.00", CultureInfo.InvariantCulture)}";
    public string CashRemainingDisplay => $"€{Math.Max(0m, Engine.TotalDue - CashInsertedEur).ToString("0.00", CultureInfo.InvariantCulture)}";
    public string CashChangeDisplay => $"€{Math.Max(0m, CashInsertedEur - Engine.TotalDue).ToString("0.00", CultureInfo.InvariantCulture)}";
    public bool HasCashChange => CashInsertedEur > Engine.TotalDue;

    public bool IsPaymentProcessing
    {
        get => _isPaymentProcessing;
        set
        {
            if (SetProperty(ref _isPaymentProcessing, value))
            {
                CloseOverlayCommand.RaiseCanExecuteChanged();
                ExecutePaymentCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string PaymentStatusMessage
    {
        get => _paymentStatusMessage;
        set => SetProperty(ref _paymentStatusMessage, value);
    }

    public string QuickScanCode
    {
        get => _quickScanCode;
        set
        {
            if (SetProperty(ref _quickScanCode, value))
                QuickScanSubmitCommand.RaiseCanExecuteChanged();
        }
    }

    // Commands
    public RelayCommand StartCheckoutCommand { get; }
    public RelayCommand ReturnToWelcomeCommand { get; }
    public RelayCommand SetLanguageCommand { get; }
    public RelayCommand ToggleMuteCommand { get; }
    public AsyncRelayCommand SyncLivePricesCommand { get; }
    public RelayCommand OpenCatalogCommand { get; }
    public RelayCommand OpenBarcodeKeypadCommand { get; }
    public RelayCommand OpenLidlPlusCommand { get; }
    public RelayCommand OpenAttendantHelpCommand { get; }
    public RelayCommand UseOwnBagCommand { get; }
    public RelayCommand ProceedToPaymentCommand { get; }
    public RelayCommand CloseOverlayCommand { get; }
    public RelayCommand IncrementLineCommand { get; }
    public RelayCommand DecrementLineCommand { get; }
    public RelayCommand VoidLineCommand { get; }
    public RelayCommand SelectCatalogCategoryCommand { get; }
    public RelayCommand ClearCatalogSearchCommand { get; }
    public RelayCommand SelectCatalogProductCommand { get; }
    public RelayCommand CancelLooseSelectionCommand { get; }
    public RelayCommand SetWeightPresetCommand { get; }
    public RelayCommand IncrementLooseQtyCommand { get; }
    public RelayCommand DecrementLooseQtyCommand { get; }
    public RelayCommand ConfirmLooseProductCommand { get; }
    public RelayCommand AppendBarcodeDigitCommand { get; }
    public RelayCommand BackspaceBarcodeCommand { get; }
    public RelayCommand ClearBarcodeCommand { get; }
    public AsyncRelayCommand SubmitBarcodeCommand { get; }
    public RelayCommand FillSampleBarcodeCommand { get; }
    public RelayCommand ActivateLidlPlusCommand { get; }
    public RelayCommand DeactivateLidlPlusCommand { get; }
    public RelayCommand AppendAttendantPinCommand { get; }
    public RelayCommand ClearAttendantPinCommand { get; }
    public RelayCommand ConfirmAttendantActionCommand { get; }
    public RelayCommand CancelTransactionCommand { get; }
    public RelayCommand SelectPaymentMethodCommand { get; }
    public RelayCommand AddCashTenderCommand { get; }
    public RelayCommand SetExactCashCommand { get; }
    public RelayCommand ResetCashTenderCommand { get; }
    public AsyncRelayCommand ExecutePaymentCommand { get; }
    public RelayCommand StartNewCustomerCommand { get; }
    public RelayCommand ScanRandomRealItemCommand { get; }
    public AsyncRelayCommand QuickScanSubmitCommand { get; }
    public RelayCommand PlaceItemsOnScaleCommand { get; }
    public RelayCommand SimulateUnexpectedItemCommand { get; }
    public RelayCommand ToggleStrictScaleCommand { get; }

    public async Task InitializeAsync()
    {
        IsCatalogLoading = true;
        try
        {
            var doc = await _catalogService.LoadLocalCatalogAsync();
            RebuildDerivedCollections();
            CatalogSummaryText = $"{doc.Items.Count} real Lidl EUR items · Open Prices ({doc.FetchedAtUtc})";
            SetStatus($"Loaded {doc.Items.Count} real Lidl EUR products from Open Prices catalog.");
        }
        catch (Exception ex)
        {
            CatalogSummaryText = "Catalog file missing";
            SetStatus($"Could not load Lidl catalog: {ex.Message}", isError: true);
        }
        finally
        {
            IsCatalogLoading = false;
            ScanRandomRealItemCommand.RaiseCanExecuteChanged();
        }
    }

    private void RebuildDerivedCollections()
    {
        RefreshCatalogFilter();

        LidlPlusOfferItems.Clear();
        foreach (var item in _catalogService.Items.Where(i => i.HasLidlPlusDiscount).OrderByDescending(i => i.LidlPlusSavingsPerUnit))
        {
            LidlPlusOfferItems.Add(item);
        }

        SampleBarcodeItems.Clear();
        var samples = new List<ProductItem>();
        var firstDiscounted = _catalogService.Items.FirstOrDefault(i => !i.IsLooseItem && i.HasLidlPlusDiscount);
        if (firstDiscounted is not null) samples.Add(firstDiscounted);
        var firstAge = _catalogService.Items.FirstOrDefault(i => !i.IsLooseItem && i.AgeRestricted);
        if (firstAge is not null) samples.Add(firstAge);
        foreach (var extra in _catalogService.Items.Where(i => !i.IsLooseItem && !samples.Contains(i)).Take(2))
            samples.Add(extra);

        foreach (var s in samples) SampleBarcodeItems.Add(s);
    }

    private void RefreshCatalogFilter()
    {
        FilteredCatalogItems.Clear();
        IEnumerable<ProductItem> query = _catalogService.Items;

        if (!string.Equals(SelectedCatalogCategory, "All", StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(SelectedCatalogCategory, "Lidl Plus", StringComparison.OrdinalIgnoreCase))
                query = query.Where(i => i.HasLidlPlusDiscount);
            else
                query = query.Where(i => string.Equals(i.Category, SelectedCatalogCategory, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(CatalogSearchQuery))
        {
            var term = CatalogSearchQuery.Trim();
            query = query.Where(i =>
                i.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                i.Brand.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                i.Barcode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (i.LookupCode?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        foreach (var item in query.OrderBy(i => i.IsLooseItem ? 0 : 1).ThenBy(i => i.Name))
        {
            FilteredCatalogItems.Add(item);
        }
    }

    private void StartCheckout()
    {
        if (TryTriggerRandomCrash("Start Checkout", "ERR_POS_SESSION_INIT_0xC0000409")) return;
        _sound.PlayTap();
        CurrentScreen = KioskScreen.Checkout;
        SetStatus("Scan your first item or tap Bakery / Fruit & Veg.");
    }

    private void ReturnToWelcome()
    {
        if (IsCrashed || Engine.HasActiveItems) return;
        _sound.PlayTap();
        ActiveOverlay = ActiveOverlay.None;
        CurrentScreen = KioskScreen.Welcome;
    }

    private void SetLanguage(string? code)
    {
        if (Enum.TryParse<KioskLanguage>(code, out var lang))
        {
            _sound.PlayTap();
            Loc.Language = lang;
        }
    }

    private void ToggleMute()
    {
        IsMuted = !IsMuted;
        if (!IsMuted) _sound.PlayTap();
    }

    private async Task SyncLivePricesAsync()
    {
        IsSyncingPrices = true;
        _sound.PlayTap();
        try
        {
            var result = await _catalogService.SyncLiveLidlPricesAsync();
            RebuildDerivedCollections();
            CatalogSummaryText = $"{_catalogService.Items.Count} real Lidl EUR items · Synced {result.SyncedAtUtc:HH:mm} UTC";
            SetStatus(result.Message, isError: !result.Success);
            if (result.Success) _sound.PlaySuccessChime();
            else _sound.PlayErrorTone();
        }
        finally
        {
            IsSyncingPrices = false;
        }
    }

    private void OpenCatalog(string category)
    {
        if (IsCrashed) return;
        _sound.PlayTap();
        CurrentScreen = KioskScreen.Checkout;
        PendingLooseProduct = null;
        CatalogSearchQuery = string.Empty;
        SelectedCatalogCategory = CatalogCategories.Contains(category) ? category : "All";
        ActiveOverlay = ActiveOverlay.CatalogLookup;
    }

    private void OpenBarcodeKeypad()
    {
        if (IsCrashed) return;
        _sound.PlayTap();
        CurrentScreen = KioskScreen.Checkout;
        BarcodeInput = string.Empty;
        BarcodeLookupStatus = "Type an EAN-8/13 barcode (local or live Open Food Facts) or a loose lookup code (#101–#242).";
        ActiveOverlay = ActiveOverlay.BarcodeKeypad;
    }

    private void OpenLidlPlus()
    {
        if (IsCrashed) return;
        _sound.PlayTap();
        CurrentScreen = KioskScreen.Checkout;
        ActiveOverlay = ActiveOverlay.LidlPlus;
    }

    private void OpenAttendantModal(AttendantReason reason)
    {
        if (IsCrashed) return;
        _sound.PlayTap();
        AttendantReason = reason;
        AttendantPinInput = string.Empty;
        AttendantError = string.Empty;
        ActiveOverlay = ActiveOverlay.Attendant;
    }

    private void CloseOverlay()
    {
        if (IsCrashed || IsPaymentProcessing) return;
        _sound.PlayTap();
        PendingLooseProduct = null;
        ActiveOverlay = ActiveOverlay.None;
    }

    private void SelectCatalogProduct(ProductItem item)
    {
        if (IsCrashed) return;
        if (item.IsWeighed)
        {
            _sound.PlayTap();
            PendingLooseProduct = item;
            PendingWeightKg = 0.550m;
            return;
        }

        if (item.IsLooseItem)
        {
            _sound.PlayTap();
            PendingLooseProduct = item;
            PendingLooseQuantity = 1;
            return;
        }

        AddScannedUnitProduct(item);
        if (!IsCrashed) ActiveOverlay = ActiveOverlay.None;
    }

    private void ConfirmLooseProduct()
    {
        if (IsCrashed || PendingLooseProduct is null) return;
        if (TryTriggerRandomCrash($"Weigh / Add Item ({PendingLooseProduct.Name})", "ERR_SCALE_ADC_OVERFLOW_0x0000001E")) return;
        var item = PendingLooseProduct;

        CartLineItem line;
        if (item.IsWeighed)
        {
            line = Engine.AddWeighedItem(item, PendingWeightKg);
            SetStatus($"Weighed {item.Name}: {PendingWeightDisplay} → {line.EffectiveLineTotalDisplay}.");
        }
        else
        {
            line = Engine.AddUnitItem(item, PendingLooseQuantity);
            SetStatus($"Added {PendingLooseQuantity} × {item.Name} → {line.EffectiveLineTotalDisplay}.");
        }

        LastScannedLine = line;
        _sound.PlayScanBeep();
        PendingLooseProduct = null;
        ActiveOverlay = ActiveOverlay.None;
    }

    private void AddScannedUnitProduct(ProductItem item)
    {
        if (TryTriggerRandomCrash($"Scan Item ({item.Name})", "ERR_SCANNER_BUS_FAULT_0x800705B4")) return;
        CurrentScreen = KioskScreen.Checkout;
        var line = Engine.AddUnitItem(item, 1);
        LastScannedLine = line;

        if (item.AgeRestricted && line.NeedsAgeApproval)
        {
            _sound.PlayErrorTone();
            SetStatus($"Scanned {item.Name} — 18+ age verification required before payment.", isError: true);
        }
        else
        {
            _sound.PlayScanBeep();
            var discountNote = Engine.IsLidlPlusActive && item.HasLidlPlusDiscount
                ? $" (Lidl Plus {item.LidlPlusPriceDisplay})"
                : string.Empty;
            SetStatus($"Scanned {item.Name} ({item.Brand}) — {item.PriceDisplay}{discountNote}");
        }
    }

    public async Task ScanBarcodeStringAsync(string code, bool fromKeypadOverlay)
    {
        if (IsCrashed) return;
        var clean = (code ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(clean)) return;

        if (fromKeypadOverlay) IsBarcodeLookupLoading = true;
        BarcodeLookupStatus = $"Looking up '{clean}'...";

        try
        {
            var result = await _catalogService.LookupCodeAsync(clean);

            if (!result.Found || result.Product is null)
            {
                _sound.PlayErrorTone();
                BarcodeLookupStatus = result.StatusMessage;
                SetStatus(result.StatusMessage, isError: true);
                return;
            }

            if (result.NeedsAttendantPrice)
            {
                _sound.PlayErrorTone();
                PendingPricelessProduct = result.Product;
                AttendantShelfPriceInput = string.Empty;
                OpenAttendantModal(AttendantReason.PriceEntryForLiveScan);
                SetStatus(result.StatusMessage, isError: true);
                return;
            }

            QuickScanCode = string.Empty;
            BarcodeInput = string.Empty;

            if (result.Product.IsLooseItem || result.Product.IsWeighed)
            {
                CurrentScreen = KioskScreen.Checkout;
                ActiveOverlay = ActiveOverlay.CatalogLookup;
                SelectCatalogProduct(result.Product);
                return;
            }

            AddScannedUnitProduct(result.Product);
            if (!IsCrashed && fromKeypadOverlay) ActiveOverlay = ActiveOverlay.None;
        }
        finally
        {
            if (fromKeypadOverlay) IsBarcodeLookupLoading = false;
        }
    }

    private void ScanRandomRealItem()
    {
        if (IsCrashed) return;
        var barcoded = _catalogService.Items.Where(i => !i.IsLooseItem).ToList();
        if (barcoded.Count == 0) return;

        var chosen = barcoded[_rng.Next(barcoded.Count)];
        AddScannedUnitProduct(chosen);
    }

    private void UseOwnBag()
    {
        _sound.PlayTap();
        Engine.AddOwnBagTare(120);
        SetStatus($"Own bag tared (+120g). Total tare offset: {Engine.OwnBagTareGrams}g.");
    }

    private void PlaceItemsOnScale()
    {
        _sound.PlayTap();
        Engine.PlaceExpectedItemsOnScale();
        SetStatus($"Bagging area verified ({Engine.ActualWeightDisplay}).");
    }

    private void SimulateUnexpectedItem()
    {
        _sound.PlayErrorTone();
        Engine.SimulateUnexpectedWeight(350);
        SetStatus("Unexpected item (+350g) detected in the bagging area! Remove item or request attendant override.", isError: true);
    }

    private void ActivateLidlPlus()
    {
        Engine.ActivateLidlPlus($"LP-{DateTime.Now:HHmmss}");
        _sound.PlaySuccessChime();
        ActiveOverlay = ActiveOverlay.None;
        SetStatus(Engine.HasAppliedSavings
            ? $"Lidl Plus activated — saving {Engine.TotalSavingsDisplay} on your basket!"
            : "Lidl Plus card linked! Discounts on eligible Lidl Plus products apply automatically.");
    }

    private void DeactivateLidlPlus()
    {
        _sound.PlayTap();
        Engine.DeactivateLidlPlus();
        ActiveOverlay = ActiveOverlay.None;
        SetStatus("Lidl Plus disconnected from this transaction.");
    }

    private void ProceedToPayment()
    {
        if (IsCrashed) return;
        if (!Engine.HasActiveItems)
        {
            _sound.PlayErrorTone();
            SetStatus("Scan at least one item before paying.", isError: true);
            return;
        }

        if (TryTriggerRandomCrash("Finish & Pay", "ERR_EMV_PINPAD_DEADLOCK_0xE0434352")) return;

        if (Engine.IsScaleBlocked)
        {
            _sound.PlayErrorTone();
            OpenAttendantModal(AttendantReason.ScaleMismatch);
            return;
        }

        if (Engine.HasPendingAgeVerification)
        {
            _sound.PlayErrorTone();
            OpenAttendantModal(AttendantReason.AgeVerification);
            return;
        }

        _sound.PlayTap();
        SelectedPaymentMethod = PaymentMethod.CardContactless;
        CashInsertedEur = 0m;
        PaymentStatusMessage = string.Empty;
        ActiveOverlay = ActiveOverlay.Payment;
    }

    private void ConfirmAttendantAction()
    {
        if (!CheckoutEngine.ValidateAttendantPin(AttendantPinInput))
        {
            _sound.PlayErrorTone();
            AttendantError = $"Invalid PIN. Use demo attendant PIN: {CheckoutEngine.DefaultAttendantPin}";
            AttendantPinInput = string.Empty;
            return;
        }

        switch (AttendantReason)
        {
            case AttendantReason.AgeVerification:
                Engine.ApproveAgeVerification(AttendantPinInput);
                _sound.PlaySuccessChime();
                ActiveOverlay = ActiveOverlay.None;
                SetStatus("18+ age verification approved by store attendant.");
                break;

            case AttendantReason.ScaleMismatch:
                Engine.OverrideScaleWithAttendantPin(AttendantPinInput);
                _sound.PlaySuccessChime();
                ActiveOverlay = ActiveOverlay.None;
                SetStatus("Bagging scale discrepancy cleared by store attendant.");
                break;

            case AttendantReason.PriceEntryForLiveScan:
                if (PendingPricelessProduct is null) return;
                if (!decimal.TryParse(AttendantShelfPriceInput.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsedPrice) || parsedPrice <= 0m || parsedPrice > 999m)
                {
                    _sound.PlayErrorTone();
                    AttendantError = "Enter a valid EUR price (e.g. 1.49).";
                    return;
                }

                PendingPricelessProduct.UnitPrice = Math.Round(parsedPrice, 2);
                _catalogService.UpsertProduct(PendingPricelessProduct);
                RebuildDerivedCollections();
                var addedProduct = PendingPricelessProduct;
                PendingPricelessProduct = null;
                ActiveOverlay = ActiveOverlay.None;
                AddScannedUnitProduct(addedProduct);
                break;

            case AttendantReason.StaffHelp:
                if (Engine.HasPendingAgeVerification) Engine.ApproveAgeVerification(AttendantPinInput);
                if (Engine.IsScaleBlocked) Engine.OverrideScaleWithAttendantPin(AttendantPinInput);
                _sound.PlaySuccessChime();
                ActiveOverlay = ActiveOverlay.None;
                SetStatus("Attendant session authenticated — pending alerts cleared.");
                break;
        }
    }

    private void CancelEntireTransaction()
    {
        if (!CheckoutEngine.ValidateAttendantPin(AttendantPinInput))
        {
            _sound.PlayErrorTone();
            AttendantError = $"Enter attendant PIN ({CheckoutEngine.DefaultAttendantPin}) before voiding the whole basket.";
            return;
        }

        _sound.PlayTap();
        Engine.ResetTransaction();
        LastScannedLine = null;
        ActiveOverlay = ActiveOverlay.None;
        CurrentScreen = KioskScreen.Welcome;
        SetStatus("Transaction voided by attendant. Lane ready for next customer.");
    }

    private bool CanExecutePayment()
    {
        if (IsCrashed || IsPaymentProcessing || !Engine.CanProceedToPayment || Engine.HasPendingAgeVerification)
            return false;

        if (SelectedPaymentMethod == PaymentMethod.Cash)
            return CashInsertedEur >= Engine.TotalDue;

        return true;
    }

    private async Task ExecutePaymentAsync()
    {
        if (IsCrashed || !CanExecutePayment()) return;

        IsPaymentProcessing = true;
        _sound.PlayTap();
        try
        {
            if (SelectedPaymentMethod == PaymentMethod.CardContactless)
            {
                PaymentStatusMessage = "Present card or phone to contactless reader...";
                await Task.Delay(750);
                PaymentStatusMessage = $"Authorizing {Engine.TotalDueDisplay} via EMV terminal...";
                await Task.Delay(650);
            }
            else if (SelectedPaymentMethod == PaymentMethod.MobilePay)
            {
                PaymentStatusMessage = "Confirming Lidl Pay digital wallet token...";
                await Task.Delay(900);
            }
            else
            {
                PaymentStatusMessage = "Counting EUR cash drawer & calculating change...";
                await Task.Delay(500);
            }

            var tendered = SelectedPaymentMethod == PaymentMethod.Cash ? CashInsertedEur : Engine.TotalDue;
            var lane = _catalogService.CurrentCatalog.StoreHeader?.LaneNumber ?? "SCO-04";
            var receipt = Engine.CompletePayment(SelectedPaymentMethod, tendered, lane);

            _sound.PlaySuccessChime();
            PaymentStatusMessage = "Payment approved!";
            ActiveOverlay = ActiveOverlay.Receipt;
            SetStatus($"Payment complete ({receipt.ReceiptNumber}) — {receipt.TotalPaidDisplay}.");
        }
        catch (Exception ex)
        {
            _sound.PlayErrorTone();
            PaymentStatusMessage = ex.Message;
        }
        finally
        {
            IsPaymentProcessing = false;
        }
    }

    private void StartNewCustomer()
    {
        _sound.PlayTap();
        Engine.ResetTransaction();
        LastScannedLine = null;
        CashInsertedEur = 0m;
        ActiveOverlay = ActiveOverlay.None;
        CurrentScreen = KioskScreen.Welcome;
        SetStatus("Ready — scan your first item or tap Start Scanning.");
    }

    private void OnEngineStateChanged()
    {
        OnPropertyChanged(nameof(ScaleBannerText));
        ReturnToWelcomeCommand.RaiseCanExecuteChanged();
        ProceedToPaymentCommand.RaiseCanExecuteChanged();
        ExecutePaymentCommand.RaiseCanExecuteChanged();
    }

    private void SetStatus(string msg, bool isError = false)
    {
        StatusMessage = msg;
        IsStatusError = isError;
    }

    private bool TryTriggerRandomCrash(string actionName, string faultCode)
    {
        if (IsCrashed) return true;
        if (_crashRollProvider() >= _crashChance) return false;

        CrashActionName = actionName;
        CrashErrorCode = faultCode;
        CrashTimestampDisplay = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        CrashDiagnosticDetails =
            $"Lane: SCO-04\n" +
            $"Action: {actionName}\n" +
            $"Fault: {faultCode}\n" +
            $"Basket: {Engine.ActiveItemCount} item(s) ({Engine.TotalDueDisplay})\n" +
            $"Scale: {Engine.ActualWeightDisplay} (expected {Engine.ExpectedWeightDisplay})\n" +
            $"Status: KERNEL HALTED — MANUAL RESTART REQUIRED";

        PendingLooseProduct = null;
        ActiveOverlay = ActiveOverlay.None;
        IsCrashed = true;
        _sound.PlayFatalCrashTone();

        RaiseAllCommandStates();
        return true;
    }

    private void RaiseAllCommandStates()
    {
        StartCheckoutCommand.RaiseCanExecuteChanged();
        ProceedToPaymentCommand.RaiseCanExecuteChanged();
        ExecutePaymentCommand.RaiseCanExecuteChanged();
        ScanRandomRealItemCommand.RaiseCanExecuteChanged();
        QuickScanSubmitCommand.RaiseCanExecuteChanged();
        SubmitBarcodeCommand.RaiseCanExecuteChanged();
        ConfirmLooseProductCommand.RaiseCanExecuteChanged();
        CloseOverlayCommand.RaiseCanExecuteChanged();
        ReturnToWelcomeCommand.RaiseCanExecuteChanged();
    }
}
