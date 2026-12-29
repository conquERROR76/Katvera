using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Katvera.App.ViewModels;

namespace Katvera.App.Views;

public partial class QuickLaunchWindow : Window
{
    private readonly bool _nearTray;
    private bool _closing;

    public QuickLaunchWindow(IReadOnlyList<ProfileItemViewModel> profiles, bool nearTray)
    {
        InitializeComponent();
        _nearTray = nearTray;
        ProfileList.ItemsSource = profiles;
        ProfileList.SelectedIndex = 0;
        EmptyText.Visibility = profiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SizeChanged += (_, _) => Place();
        Closing += (_, _) => _closing = true;
        Deactivated += (_, _) => { if (!_closing) Close(); };
        Loaded += (_, _) =>
        {
            Activate();
            if (ProfileList.ItemContainerGenerator.ContainerFromIndex(0) is ListBoxItem first) first.Focus();
        };
    }

    public event Action<ProfileItemViewModel>? ProfileChosen;
    public event Action? OpenAppRequested;
    public event Action? OpenSandboxRequested;
    public event Action? ExitRequested;

    private void Place()
    {
        var area = SystemParameters.WorkArea;
        Left = _nearTray ? area.Right - ActualWidth - 12 : area.Left + (area.Width - ActualWidth) / 2;
        Top = _nearTray ? area.Bottom - ActualHeight - 12 : area.Top + (area.Height - ActualHeight) / 3;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
        else if (e.Key == Key.Enter && ProfileList.IsKeyboardFocusWithin && ProfileList.SelectedItem is ProfileItemViewModel item)
        {
            e.Handled = true;
            Finish(() => ProfileChosen?.Invoke(item));
        }

        base.OnPreviewKeyDown(e);
    }

    private void OnItemClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBoxItem { DataContext: ProfileItemViewModel item }) Finish(() => ProfileChosen?.Invoke(item));
    }

    private void OnOpenSandboxClick(object sender, RoutedEventArgs e) => Finish(() => OpenSandboxRequested?.Invoke());

    private void OnOpenAppClick(object sender, RoutedEventArgs e) => Finish(() => OpenAppRequested?.Invoke());

    private void OnExitClick(object sender, RoutedEventArgs e) => Finish(() => ExitRequested?.Invoke());

    private void Finish(Action action)
    {
        Close();
        action();
    }
}
