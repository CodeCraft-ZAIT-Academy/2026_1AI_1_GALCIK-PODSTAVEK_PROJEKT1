using System.ComponentModel;
using LidlSelfCheckout.Models;

namespace LidlSelfCheckout.Services;

/// <summary>
/// Live kiosk localization for English (EN), German (DE), and Slovak (SK) — standard European Lidl lanes.
/// </summary>
public sealed class LocalizationService : INotifyPropertyChanged
{
    private KioskLanguage _language = KioskLanguage.EN;

    public KioskLanguage Language
    {
        get => _language;
        set
        {
            if (_language == value) return;
            _language = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        }
    }

    public string WelcomeTitle => Language switch
    {
        KioskLanguage.DE => "Willkommen bei Lidl",
        KioskLanguage.SK => "Vitajte v Lidli",
        _ => "Welcome to Lidl"
    };

    public string WelcomeSubtitle => Language switch
    {
        KioskLanguage.DE => "Artikel scannen oder auf Start tippen, um den Einkauf zu beginnen.",
        KioskLanguage.SK => "Naskenujte prvý tovar alebo ťuknite na Štart pre začatie nákupu.",
        _ => "Scan your first item or tap Start to begin self-checkout."
    };

    public string StartButton => Language switch
    {
        KioskLanguage.DE => "Einkauf starten",
        KioskLanguage.SK => "Začať nákup",
        _ => "Start Scanning"
    };

    public string ScanLidlPlus => Language switch
    {
        KioskLanguage.DE => "Lidl Plus scannen",
        KioskLanguage.SK => "Naskenovať Lidl Plus",
        _ => "Scan Lidl Plus"
    };

    public string LidlPlusActiveLabel => Language switch
    {
        KioskLanguage.DE => "Lidl Plus aktiv",
        KioskLanguage.SK => "Lidl Plus aktívne",
        _ => "Lidl Plus Active"
    };

    public string BakeryLabel => Language switch
    {
        KioskLanguage.DE => "Backshop",
        KioskLanguage.SK => "Pekáreň",
        _ => "Bakery"
    };

    public string ProduceLabel => Language switch
    {
        KioskLanguage.DE => "Obst & Gemüse",
        KioskLanguage.SK => "Ovocie a zelenina",
        _ => "Fruit & Veg"
    };

    public string SearchCatalogLabel => Language switch
    {
        KioskLanguage.DE => "Artikel suchen",
        KioskLanguage.SK => "Vyhľadať tovar",
        _ => "Search Products"
    };

    public string EnterBarcodeLabel => Language switch
    {
        KioskLanguage.DE => "Barcode eingeben",
        KioskLanguage.SK => "Zadať čiarový kód",
        _ => "Enter Barcode"
    };

    public string OwnBagLabel => Language switch
    {
        KioskLanguage.DE => "Eigene Tasche",
        KioskLanguage.SK => "Vlastná taška",
        _ => "Use Own Bag"
    };

    public string CallAttendantLabel => Language switch
    {
        KioskLanguage.DE => "Hilfe rufen",
        KioskLanguage.SK => "Privolať obsluhu",
        _ => "Call Assistance"
    };

    public string FinishAndPayLabel => Language switch
    {
        KioskLanguage.DE => "Bezahlen",
        KioskLanguage.SK => "Dokončiť a zaplatiť",
        _ => "Finish & Pay"
    };

    public string TotalLabel => Language switch
    {
        KioskLanguage.DE => "Gesamtbetrag",
        KioskLanguage.SK => "Spolu na úhradu",
        _ => "Total to Pay"
    };

    public string YourBasketLabel => Language switch
    {
        KioskLanguage.DE => "Ihr Warenkorb",
        KioskLanguage.SK => "Váš nákupný košík",
        _ => "Your Shopping Basket"
    };

    public string EmptyBasketPrompt => Language switch
    {
        KioskLanguage.DE => "Scannen Sie einen Artikel oder wählen Sie Backshop / Obst & Gemüse.",
        KioskLanguage.SK => "Naskenujte tovar alebo vyberte Pekáreň či Ovocie a zeleninu.",
        _ => "Scan an item or choose Bakery, Fruit & Veg, or Search Products."
    };

    public string PaymentTitle => Language switch
    {
        KioskLanguage.DE => "Zahlungsart wählen",
        KioskLanguage.SK => "Vyberte spôsob platby",
        _ => "Choose Payment Method"
    };

    public string CardPaymentLabel => Language switch
    {
        KioskLanguage.DE => "Karte / Kontaktlos",
        KioskLanguage.SK => "Karta / Bezkontaktne",
        _ => "Card / Contactless"
    };

    public string MobilePayLabel => Language switch
    {
        KioskLanguage.DE => "Lidl Pay / Smartphone",
        KioskLanguage.SK => "Lidl Pay / Mobil",
        _ => "Lidl Pay / Mobile"
    };

    public string CashPaymentLabel => Language switch
    {
        KioskLanguage.DE => "Bargeld (EUR)",
        KioskLanguage.SK => "Hotovosť (EUR)",
        _ => "Cash (EUR)"
    };

    public string ThankYouTitle => Language switch
    {
        KioskLanguage.DE => "Vielen Dank für Ihren Einkauf!",
        KioskLanguage.SK => "Ďakujeme za váš nákup!",
        _ => "Thank you for shopping at Lidl!"
    };

    public string ExitGateHint => Language switch
    {
        KioskLanguage.DE => "Bitte scannen Sie den Kassenbon an der Ausgangsschranke.",
        KioskLanguage.SK => "Prosím, naskenujte bloček na výstupnej bráne.",
        _ => "Please scan your receipt barcode at the exit gate."
    };

    public string NewCustomerLabel => Language switch
    {
        KioskLanguage.DE => "Neuen Einkauf starten",
        KioskLanguage.SK => "Nový zákazník",
        _ => "Start New Customer"
    };

    public string BaggingBalancedLabel => Language switch
    {
        KioskLanguage.DE => "Ablagewaage OK",
        KioskLanguage.SK => "Váha v poriadku",
        _ => "Bagging scale balanced"
    };

    public string BaggingAwaitingLabel => Language switch
    {
        KioskLanguage.DE => "Bitte Artikel auf die Ablagefläche legen",
        KioskLanguage.SK => "Položte naskenovaný tovar na odkladaciu váhu",
        _ => "Please place scanned item in the bagging area"
    };

    public string BaggingUnexpectedLabel => Language switch
    {
        KioskLanguage.DE => "Unerwarteter Artikel in der Ablagefläche",
        KioskLanguage.SK => "Neočakávaný predmet na odkladacej ploche",
        _ => "Unexpected item in the bagging area"
    };

    public string AgeAlertLabel => Language switch
    {
        KioskLanguage.DE => "Altersprüfung (18+) erforderlich",
        KioskLanguage.SK => "Vyžaduje sa overenie veku (18+)",
        _ => "Age verification (18+) required before payment"
    };

    public event PropertyChangedEventHandler? PropertyChanged;
}
