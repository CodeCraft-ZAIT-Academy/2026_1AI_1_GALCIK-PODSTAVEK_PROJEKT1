using System.Windows;
using System.Windows.Input;
using LidlSelfCheckout.Services;
using LidlSelfCheckout.ViewModels;

namespace LidlSelfCheckout;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private bool _isFullscreen;

    public MainWindow()
    {
        InitializeComponent();

        var catalogService = new OpenPricesCatalogService();
        var engine = new CheckoutEngine();
        var sound = new KioskSoundService();
        var loc = new LocalizationService();

        _viewModel = new MainViewModel(catalogService, engine, sound, loc);
        DataContext = _viewModel;

        Loaded += async (_, _) => await _viewModel.InitializeAsync();
    }

    private void QuickScannerInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (_viewModel.IsCrashed)
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter && _viewModel.QuickScanSubmitCommand.CanExecute(null))
        {
            _viewModel.QuickScanSubmitCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_viewModel.IsCrashed)
        {
            if (e.Key == Key.System && e.SystemKey == Key.F4)
                return;

            e.Handled = true;
            return;
        }

        if (e.Key == Key.F11)
        {
            ToggleFullscreen();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && _viewModel.HasActiveOverlay && _viewModel.CloseOverlayCommand.CanExecute(null))
        {
            _viewModel.CloseOverlayCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void ToggleFullscreen()
    {
        _isFullscreen = !_isFullscreen;
        if (_isFullscreen)
        {
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowStyle = WindowStyle.SingleBorderWindow;
            WindowState = WindowState.Normal;
        }
    }
}
