using System.Windows;
using LidlSelfCheckout.Views;
using Xunit;

namespace LidlSelfCheckout.Tests;

public sealed class WpfViewsSmokeTests
{
    [Fact]
    public void AllKioskViewsAndResourceDictionaries_InstantiateWithoutXamlErrors()
    {
        Exception? caught = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (Application.Current is null)
                {
                    var app = new App();
                    app.InitializeComponent();
                }

                var window = new MainWindow();
                Assert.NotNull(window.DataContext);
                Assert.Equal("Lidl Self-Checkout — Lane SCO-04", window.Title);

                // Force layout measure/arrange on the full visual tree (including all overlays)
                window.Measure(new Size(1366, 860));
                window.Arrange(new Rect(0, 0, 1366, 860));

                // Directly instantiate every view to confirm clean templates & StaticResource resolution
                _ = new WelcomeView();
                _ = new CheckoutView();
                _ = new CatalogLookupOverlay();
                _ = new BarcodeKeypadOverlay();
                _ = new LidlPlusOverlay();
                _ = new AttendantModalOverlay();
                _ = new PaymentOverlay();
                _ = new ReceiptOverlay();
                _ = new FatalCrashOverlay();
            }
            catch (Exception ex)
            {
                caught = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(caught);
    }
}
