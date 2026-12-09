using System.IO;
using LidlSelfCheckout.Models;
using LidlSelfCheckout.Services;
using LidlSelfCheckout.ViewModels;
using Xunit;

namespace LidlSelfCheckout.Tests;

public sealed class KioskCrashTests
{
    private static async Task<(MainViewModel ViewModel, ICatalogService Catalog)> CreateViewModelAsync(Func<double> rollProvider)
    {
        var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "lidl_catalog.json");
        var catalogService = new OpenPricesCatalogService(path);
        var engine = new CheckoutEngine();
        var sound = new KioskSoundService { IsMuted = true };
        var loc = new LocalizationService();

        var vm = new MainViewModel(catalogService, engine, sound, loc, crashRollProvider: rollProvider, crashChance: 0.50);
        await vm.InitializeAsync();
        return (vm, catalogService);
    }

    private static Func<double> CreateRollQueue(params double[] rolls)
    {
        var queue = new Queue<double>(rolls);
        return () => queue.Count > 0 ? queue.Dequeue() : 0.99;
    }

    [Fact]
    public async Task StartCheckout_WhenRollBelowHalf_TriggersIrreversibleCrashAndLocksControls()
    {
        var (vm, _) = await CreateViewModelAsync(() => 0.49);

        Assert.False(vm.IsCrashed);
        Assert.True(vm.IsOperational);
        Assert.True(vm.StartCheckoutCommand.CanExecute(null));

        vm.StartCheckoutCommand.Execute(null);

        Assert.True(vm.IsCrashed);
        Assert.False(vm.IsOperational);
        Assert.Equal(KioskScreen.Welcome, vm.CurrentScreen);
        Assert.False(string.IsNullOrWhiteSpace(vm.CrashErrorCode));
        Assert.False(string.IsNullOrWhiteSpace(vm.CrashDiagnosticDetails));
        Assert.False(vm.StartCheckoutCommand.CanExecute(null));
    }

    [Fact]
    public async Task StartCheckout_WhenRollAtOrAboveHalf_SucceedsWithoutCrashing()
    {
        var (vm, _) = await CreateViewModelAsync(() => 0.50);

        vm.StartCheckoutCommand.Execute(null);

        Assert.False(vm.IsCrashed);
        Assert.True(vm.IsOperational);
        Assert.Equal(KioskScreen.Checkout, vm.CurrentScreen);
    }

    [Fact]
    public async Task ScanItem_WhenRollBelowHalf_TriggersFatalCrashWithoutAddingToBasket()
    {
        var (vm, catalog) = await CreateViewModelAsync(CreateRollQueue(0.80, 0.25));

        vm.StartCheckoutCommand.Execute(null);
        Assert.False(vm.IsCrashed);
        Assert.Equal(KioskScreen.Checkout, vm.CurrentScreen);

        vm.ScanRandomRealItemCommand.Execute(null);

        Assert.True(vm.IsCrashed);
        Assert.False(vm.IsOperational);
        Assert.Equal(0, vm.Engine.ActiveItemCount);
        Assert.False(vm.ScanRandomRealItemCommand.CanExecute(null));

        var barcoded = catalog.Items.First(i => !i.IsLooseItem);
        await vm.ScanBarcodeStringAsync(barcoded.Barcode, fromKeypadOverlay: false);
        Assert.Equal(0, vm.Engine.ActiveItemCount);
        Assert.True(vm.IsCrashed);
    }

    [Fact]
    public async Task FinishAndPay_WhenRollBelowHalf_TriggersFatalCrashAndBlocksPayment()
    {
        var (vm, catalog) = await CreateViewModelAsync(CreateRollQueue(0.80, 0.80, 0.10));

        vm.StartCheckoutCommand.Execute(null);
        var sample = catalog.Items.First(i => !i.IsLooseItem && !i.AgeRestricted);
        await vm.ScanBarcodeStringAsync(sample.Barcode, fromKeypadOverlay: false);

        Assert.False(vm.IsCrashed);
        Assert.Equal(1, vm.Engine.ActiveItemCount);
        Assert.True(vm.ProceedToPaymentCommand.CanExecute(null));

        vm.ProceedToPaymentCommand.Execute(null);

        Assert.True(vm.IsCrashed);
        Assert.False(vm.IsOperational);
        Assert.Equal(ActiveOverlay.None, vm.ActiveOverlay);
        Assert.False(vm.ProceedToPaymentCommand.CanExecute(null));
    }
}
