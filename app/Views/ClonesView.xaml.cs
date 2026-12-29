using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Katvera.App.Views;

public partial class ClonesView : UserControl
{
    public ClonesView() => InitializeComponent();

    private void OnMoreClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            // A menu lives outside the page, so it gets the profile and the page's commands by hand.
            menu.DataContext = button.DataContext;
            menu.Tag = DataContext;
            menu.PlacementTarget = button;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }
}
