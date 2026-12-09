using System.IO;
using LidlSelfCheckout.Models;
using LidlSelfCheckout.Services;
using Xunit;

namespace LidlSelfCheckout.Tests;

public sealed class CheckoutEngineTests
{
    [Fact]
    public async Task LocalCatalogJson_LoadsRealLidlEurDatasetWithDiscountsAndAgeRestrictedItems()
    {
        var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "lidl_catalog.json");
        var service = new OpenPricesCatalogService(path);

        var catalog = await service.LoadLocalCatalogAsync();

        Assert.Equal("EUR", catalog.Currency);
        Assert.True(catalog.Items.Count >= 50, $"Expected >=50 real items, got {catalog.Items.Count}");
        Assert.Contains(catalog.Items, i => i.Category == "Bakery" && i.IsLooseItem);
        Assert.Contains(catalog.Items, i => i.Category == "Fruit & Veg" && i.IsWeighed);
        Assert.Contains(catalog.Items, i => i.HasLidlPlusDiscount);
        Assert.Contains(catalog.Items, i => i.AgeRestricted);
        Assert.All(catalog.Items, i =>
        {
            Assert.False(string.IsNullOrWhiteSpace(i.Name));
            Assert.True(i.UnitPrice > 0m);
        });
    }

    [Fact]
    public void ScanUnitItems_MergesQuantities_AndAppliesLidlPlusRetroactively()
    {
        var engine = new CheckoutEngine();
        var item = new ProductItem
        {
            Id = "ean-20005689",
            Barcode = "20005689",
            Name = "Erdnüsse geröstet und gesalzen",
            Brand = "Alesto",
            UnitPrice = 1.29m,
            LidlPlusPrice = 0.99m,
            ExpectedWeightGrams = 200,
            VatRate = 0.07m
        };

        engine.AddUnitItem(item);
        engine.AddUnitItem(item);

        Assert.Single(engine.Lines);
        Assert.Equal(2, engine.ActiveItemCount);
        Assert.Equal(2.58m, engine.TotalDue);
        Assert.Equal(0.60m, engine.PotentialLidlPlusSavings);

        engine.ActivateLidlPlus("LP-TEST");

        Assert.Equal(1.98m, engine.TotalDue);
        Assert.Equal(0.60m, engine.TotalSavings);
        Assert.Equal(0m, engine.PotentialLidlPlusSavings);

        engine.DeactivateLidlPlus();
        Assert.Equal(2.58m, engine.TotalDue);
    }

    [Fact]
    public void WeighedProduce_ComputesExactEuroLineTotalAndExpectedScaleWeight()
    {
        var engine = new CheckoutEngine();
        var bananas = new ProductItem
        {
            Id = "cat-bananas",
            LookupCode = "204",
            Name = "Bananas",
            Category = "Fruit & Veg",
            UnitPrice = 1.99m,
            PricingMode = PricingMode.WeightKg,
            IsLooseItem = true,
            VatRate = 0.07m
        };

        var line = engine.AddWeighedItem(bananas, 0.650m);

        Assert.Equal(1.29m, line.EffectiveLineTotal);
        Assert.Equal(650, engine.ExpectedBaggingWeightGrams);
        Assert.Equal(1.29m, engine.TotalDue);
    }

    [Fact]
    public void StrictBaggingScale_DetectsAwaitingAndUnexpectedWeight_AndAllowsOwnBagTareAndOverride()
    {
        var engine = new CheckoutEngine { StrictBaggingScaleEnabled = true };
        var drink = new ProductItem
        {
            Id = "ean-20036911",
            Barcode = "20036911",
            Name = "Café latte Espresso",
            UnitPrice = 0.75m,
            ExpectedWeightGrams = 250,
            VatRate = 0.19m
        };

        engine.AddOwnBagTare(120);
        Assert.Equal(ScaleStatus.Balanced, engine.CurrentScaleStatus);

        engine.AddUnitItem(drink);
        Assert.Equal(ScaleStatus.AwaitingItem, engine.CurrentScaleStatus);
        Assert.False(engine.CanProceedToPayment);

        engine.PlaceExpectedItemsOnScale();
        Assert.Equal(ScaleStatus.Balanced, engine.CurrentScaleStatus);
        Assert.True(engine.CanProceedToPayment);

        engine.SimulateUnexpectedWeight(350);
        Assert.Equal(ScaleStatus.UnexpectedItem, engine.CurrentScaleStatus);
        Assert.False(engine.OverrideScaleWithAttendantPin("9999"));
        Assert.True(engine.OverrideScaleWithAttendantPin(CheckoutEngine.DefaultAttendantPin));
        Assert.Equal(ScaleStatus.Balanced, engine.CurrentScaleStatus);
    }

    [Fact]
    public void AgeRestrictedItem_BlocksPaymentUntilAttendantPinApproves_AndReceiptCalculatesVatAndCashChange()
    {
        var engine = new CheckoutEngine();
        var beer = new ProductItem
        {
            Id = "ean-42372387",
            Barcode = "42372387",
            Name = "Premium Pils Bier",
            Brand = "Perlenbacher",
            UnitPrice = 0.39m,
            ExpectedWeightGrams = 500,
            AgeRestricted = true,
            VatRate = 0.19m
        };
        var roll = new ProductItem
        {
            Id = "cat-bread-rolls",
            LookupCode = "101",
            Name = "Bread Rolls",
            UnitPrice = 0.19m,
            ExpectedWeightGrams = 85,
            VatRate = 0.07m
        };

        engine.AddUnitItem(beer, 2);   // 0.78 @ 19%
        engine.AddUnitItem(roll, 3);   // 0.57 @ 7%

        Assert.True(engine.HasPendingAgeVerification);
        Assert.Throws<InvalidOperationException>(() => engine.CompletePayment(PaymentMethod.Cash, 5.00m));

        Assert.False(engine.ApproveAgeVerification("0000"));
        Assert.True(engine.ApproveAgeVerification(CheckoutEngine.DefaultAttendantPin));
        Assert.False(engine.HasPendingAgeVerification);

        var receipt = engine.CompletePayment(PaymentMethod.Cash, 5.00m, "SCO-04");

        Assert.Equal(1.35m, receipt.TotalPaid);
        Assert.Equal(3.65m, receipt.ChangeDue);
        Assert.Equal(2, receipt.VatSummary.Count);
        Assert.Equal(0.57m, receipt.VatSummary[0].GrossAmount);
        Assert.Equal(0.78m, receipt.VatSummary[1].GrossAmount);
        Assert.False(string.IsNullOrWhiteSpace(receipt.ExitGateBarcode));
    }
}
