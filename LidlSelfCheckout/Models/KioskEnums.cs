namespace LidlSelfCheckout.Models;

public enum KioskScreen
{
    Welcome,
    Checkout
}

public enum ActiveOverlay
{
    None,
    CatalogLookup,
    BarcodeKeypad,
    LidlPlus,
    Attendant,
    Payment,
    Receipt
}

public enum PricingMode
{
    Unit,
    WeightKg
}

public enum PaymentMethod
{
    CardContactless,
    MobilePay,
    Cash
}

public enum ScaleStatus
{
    Balanced,
    AwaitingItem,
    UnexpectedItem
}

public enum KioskLanguage
{
    EN,
    DE,
    SK
}

public enum AttendantReason
{
    StaffHelp,
    AgeVerification,
    ScaleMismatch,
    PriceEntryForLiveScan
}
