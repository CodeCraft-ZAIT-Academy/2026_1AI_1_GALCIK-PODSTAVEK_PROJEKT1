using System.Windows;
using System.Windows.Media;

namespace LidlSelfCheckout.Controls;

public static class ButtonAssist
{
    public static readonly DependencyProperty IsLoadingProperty =
        DependencyProperty.RegisterAttached(
            "IsLoading",
            typeof(bool),
            typeof(ButtonAssist),
            new PropertyMetadata(false));

    public static bool GetIsLoading(DependencyObject obj) => (bool)obj.GetValue(IsLoadingProperty);
    public static void SetIsLoading(DependencyObject obj, bool value) => obj.SetValue(IsLoadingProperty, value);

    public static readonly DependencyProperty BadgeTextProperty =
        DependencyProperty.RegisterAttached(
            "BadgeText",
            typeof(string),
            typeof(ButtonAssist),
            new PropertyMetadata(string.Empty));

    public static string GetBadgeText(DependencyObject obj) => (string)obj.GetValue(BadgeTextProperty);
    public static void SetBadgeText(DependencyObject obj, string value) => obj.SetValue(BadgeTextProperty, value);

    public static readonly DependencyProperty IconDataProperty =
        DependencyProperty.RegisterAttached(
            "IconData",
            typeof(Geometry),
            typeof(ButtonAssist),
            new PropertyMetadata(null));

    public static Geometry? GetIconData(DependencyObject obj) => (Geometry?)obj.GetValue(IconDataProperty);
    public static void SetIconData(DependencyObject obj, Geometry? value) => obj.SetValue(IconDataProperty, value);
}
