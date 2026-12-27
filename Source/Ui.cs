using System.Windows;

namespace SaveTransfer
{
    /// <summary>Lets each glossy button choose how round it is: Ui.Radius="14".</summary>
    public static class Ui
    {
        public static readonly DependencyProperty RadiusProperty = DependencyProperty.RegisterAttached(
            "Radius", typeof(CornerRadius), typeof(Ui),
            new FrameworkPropertyMetadata(new CornerRadius(14)));

        public static CornerRadius GetRadius(DependencyObject o) => (CornerRadius)o.GetValue(RadiusProperty);
        public static void SetRadius(DependencyObject o, CornerRadius value) => o.SetValue(RadiusProperty, value);
    }
}
