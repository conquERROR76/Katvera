using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Threading;
using Katvera.App.ViewModels;

namespace Katvera.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly DispatcherTimer _runningPollTimer;
    private readonly CancellationTokenSource _lifetimeCts = new();

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;

        _runningPollTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(4)
        };
        _runningPollTimer.Tick += OnRunningPollTick;

        Activated += (_, _) =>
        {
            if (_viewModel.CurrentPage == AppPage.Clones) _ = _viewModel.Clones.ReloadIfChangedAsync();
        };
        StateChanged += OnWindowStateChanged;
        IsVisibleChanged += OnWindowVisibilityChanged;
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;

        UpdateWindowChromeState();
    }

    private void OnRunningPollTick(object? sender, EventArgs e)
    {
        if (!IsVisible || WindowState == WindowState.Minimized || _viewModel.CurrentPage != AppPage.Clones)
        {
            return;
        }

        _ = _viewModel.Clones.RefreshRunningStatesAsync(_lifetimeCts.Token);
    }

    private void OnWindowVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        UpdatePollingTimerState();
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        UpdateWindowChromeState();
        UpdatePollingTimerState();
    }

    private void UpdatePollingTimerState()
    {
        if (IsVisible && WindowState != WindowState.Minimized)
        {
            if (!_runningPollTimer.IsEnabled)
            {
                _runningPollTimer.Start();
            }
        }
        else if (_runningPollTimer.IsEnabled)
        {
            _runningPollTimer.Stop();
        }
    }

    private void UpdateWindowChromeState()
    {
        var isMaximized = WindowState == WindowState.Maximized;
        RootFrame.Padding = isMaximized ? new Thickness(7) : new Thickness(0);
        RootFrame.BorderThickness = isMaximized ? new Thickness(0) : new Thickness(1);

        MaximizeRestoreButton.Content = FindResource(isMaximized ? "Glyph_Restore" : "Glyph_Maximize");
        var labelKey = isMaximized ? "Chrome_Restore" : "Chrome_Maximize";
        MaximizeRestoreButton.SetResourceReference(ToolTipProperty, labelKey);
        MaximizeRestoreButton.SetResourceReference(AutomationProperties.NameProperty, labelKey);
    }

    private void OnNavRadioChecked(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.RadioButton { CommandParameter: string pageName } radio &&
            Enum.TryParse<AppPage>(pageName, true, out var page) &&
            _viewModel.CurrentPage != page)
        {
            // A click also runs the command. Only arrow keys and UI automation still need this one.
            Dispatcher.BeginInvoke(() =>
            {
                if (radio.IsChecked == true && _viewModel.CurrentPage != page)
                {
                    _viewModel.NavigateCommand.Execute(pageName);
                }
            });
        }
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeRestoreClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    /// <summary>True while closing should only hide the window.</summary>
    public Func<bool> HideOnClose { get; set; } = () => false;

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (HideOnClose())
        {
            e.Cancel = true;
            Hide();
            return;
        }

        if (!_viewModel.ConfirmCanClose())
        {
            e.Cancel = true;
        }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _runningPollTimer.Stop();
        _lifetimeCts.Cancel();
        _lifetimeCts.Dispose();
        _viewModel.Dispose();
    }
}
