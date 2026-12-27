using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace SaveTransfer
{
    /// <summary>A confirmation window in the launcher's glass style, instead of the grey Windows message box.</summary>
    public static class NeonDialog
    {
        private static T Res<T>(string key) => (T)Application.Current.FindResource(key);

        public static bool Show(Window owner, string title, string message, string ok, string cancel = null)
        {
            var hasOwner = owner != null && owner.IsLoaded;
            var win = new Window
            {
                Owner = hasOwner ? owner : null,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.Height,
                Width = 520,
                ShowInTaskbar = false,
                WindowStartupLocation = hasOwner ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                FontFamily = Res<FontFamily>("TextFont"),
            };

            var okButton = new Button
            {
                Content = ok,
                Style = Res<Style>("BlueButton"),
                IsDefault = cancel == null,
                MinWidth = 150,
                Height = 52,
            };
            okButton.Click += (_, __) => win.DialogResult = true;

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) };
            if (cancel != null)
            {
                buttons.Children.Add(new Button
                {
                    Content = cancel,
                    Style = Res<Style>("LinkButton"),
                    FontSize = 14,
                    IsCancel = true,
                    IsDefault = true,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 16, 0),
                });
            }
            buttons.Children.Add(okButton);

            var content = new StackPanel();
            content.Children.Add(new TextBlock
            {
                Text = title,
                FontFamily = Res<FontFamily>("GtaFont"),
                FontSize = 28,
                Foreground = Brushes.White,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12),
            });
            content.Children.Add(new TextBlock
            {
                Text = message,
                FontSize = 14,
                LineHeight = 21,
                Foreground = Res<Brush>("TextBrush"),
                TextWrapping = TextWrapping.Wrap,
            });
            content.Children.Add(buttons);

            var glass = new Grid { Margin = new Thickness(24) };
            glass.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(28),
                Background = new SolidColorBrush(Color.FromRgb(0x0C, 0x18, 0x48)),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 30, ShadowDepth = 8, Direction = 270, Opacity = 0.6 },
            });
            glass.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(28),
                Background = Res<Brush>("PanelBody"),
                BorderBrush = Res<Brush>("PanelRim"),
                BorderThickness = new Thickness(2.5),
            });
            glass.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(28),
                Padding = new Thickness(32, 28, 32, 24),
                Background = Res<Brush>("PanelSheen"),
                Child = content,
            });
            win.Content = glass;
            win.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) win.DragMove(); };
            return win.ShowDialog() == true;
        }
    }
}
