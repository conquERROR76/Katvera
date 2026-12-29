using System.Windows;
using Katvera.App.ViewModels;

namespace Katvera.App.Views.Dialogs;

public partial class SandboxDialog : Window
{
    public SandboxDialog(SandboxDialogViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnOpenClick(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnCancelClick(object sender, RoutedEventArgs e) => DialogResult = false;
}
