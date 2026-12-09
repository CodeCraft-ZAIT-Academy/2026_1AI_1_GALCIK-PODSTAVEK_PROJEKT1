using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace LidlSelfCheckout.Controls;

/// <summary>
/// Renders a deterministic, high-contrast linear barcode (for exit-gate receipts and Lidl Plus scanning).
/// </summary>
public sealed class BarcodeVisualControl : FrameworkElement
{
    public static readonly DependencyProperty CodeProperty =
        DependencyProperty.Register(
            nameof(Code),
            typeof(string),
            typeof(BarcodeVisualControl),
            new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BarBrushProperty =
        DependencyProperty.Register(
            nameof(BarBrush),
            typeof(Brush),
            typeof(BarcodeVisualControl),
            new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));

    public string Code
    {
        get => (string)GetValue(CodeProperty);
        set => SetValue(CodeProperty, value);
    }

    public Brush BarBrush
    {
        get => (Brush)GetValue(BarBrushProperty);
        set => SetValue(BarBrushProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 10 || height <= 10) return;

        var payload = string.IsNullOrWhiteSpace(Code) ? "LIDL-SCO-0000" : Code.Trim();

        // Build deterministic bar pattern: start guard + encoded character modules + end guard
        var modules = new List<bool> { true, false, true, false };
        foreach (var ch in payload)
        {
            int val = ch;
            for (int bit = 6; bit >= 0; bit--)
            {
                modules.Add(((val >> bit) & 1) == 1);
            }
            modules.Add(false); // quiet separator between glyphs
        }
        modules.AddRange(new[] { true, false, true, true, false, true });

        double barHeight = Math.Max(14, height - 18);
        double moduleWidth = width / modules.Count;
        var brush = BarBrush ?? Brushes.Black;

        for (int i = 0; i < modules.Count; i++)
        {
            if (!modules[i]) continue;
            double x = i * moduleWidth;
            dc.DrawRectangle(brush, null, new Rect(x, 0, Math.Max(1.0, moduleWidth + 0.15), barHeight));
        }

        // Human-readable code line beneath bars
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var formatted = new FormattedText(
            payload,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Cascadia Mono, Consolas"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            11,
            brush,
            dpi);

        double textX = Math.Max(0, (width - formatted.Width) / 2.0);
        dc.DrawText(formatted, new Point(textX, barHeight + 3));
    }
}
