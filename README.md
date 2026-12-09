# Lidl Self-Checkout (WPF / .NET 10)

A WPF self-checkout kiosk application (`net10.0-windows`) modeled on Lidl European self-checkout lanes (`SCO-04`), powered by real Lidl EUR product and price data.

## Features

- **Real Lidl EUR Catalog (`LidlSelfCheckout/Data/lidl_catalog.json`)**: 77 real items sourced from Open Prices & Open Food Facts (29 barcoded products, 11 verified Lidl Plus promotional discounts, 3 age-restricted 18+ items, 6 loose Bakery items, and 42 loose Fruit & Veg items), plus live price sync and external EAN-8/EAN-13 barcode lookup.
- **Multilingual Kiosk UI**: Instant **EN / DE / SK** language switching across welcome, basket, checkout, payment, and receipt views.
- **Bakery & Fruit/Veg Lookup**: Category tabs, search, integrated produce weighing scale (`kg`), and bakery piece counter.
- **Lidl Plus Loyalty**: Scannable Lidl Plus card applying retroactive discounts to eligible items already in the basket.
- **Bagging Scale & Attendant Controls**: Toggleable strict bagging scale verification, own-bag tare (`+120g`), unexpected weight simulation, 18+ age verification gates, live-scan shelf price entry, and basket voiding (Demo Staff PIN: `1234`).
- **Payment & Thermal Receipt**: Card/Contactless, Lidl Pay/Mobile, and Cash (EUR tender + change calculation), generating an itemized thermal receipt with 7%/19% VAT breakdown and exit-gate barcode.
- **Keyboard & Hardware Simulator**: Bottom scanner bezel for manual/USB-wedge EAN input, random real item scan, scale actions, and `F11` fullscreen toggle.

## Quick Start

### Visual Studio
1. Open `LidlSelfCheckout.sln` in Visual Studio.
2. Press **F5** to build and run the kiosk (press **F11** to toggle fullscreen).

### .NET CLI
```powershell
dotnet run --project LidlSelfCheckout
dotnet test
```
