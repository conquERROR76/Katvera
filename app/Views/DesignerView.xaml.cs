using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Katvera.App.Views;

public partial class DesignerView : UserControl
{
    public static readonly DependencyProperty IsCompactLayoutProperty = DependencyProperty.Register(
        nameof(IsCompactLayout),
        typeof(bool),
        typeof(DesignerView),
        new PropertyMetadata(false));

    public DesignerView()
    {
        InitializeComponent();
        SizeChanged += OnDesignerSizeChanged;
    }

    public bool IsCompactLayout
    {
        get => (bool)GetValue(IsCompactLayoutProperty);
        private set => SetValue(IsCompactLayoutProperty, value);
    }

    private void OnDesignerSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var compact = e.NewSize.Width < 980;
        if (IsCompactLayout != compact)
        {
            IsCompactLayout = compact;
            ListColumn.Width = new GridLength(compact ? 188 : 220);
        }
    }

    private void OnOverflowButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.PlacementTarget = button;
            menu.Placement = PlacementMode.Bottom;
            menu.DataContext = DataContext;
            menu.IsOpen = true;
        }
    }
}
