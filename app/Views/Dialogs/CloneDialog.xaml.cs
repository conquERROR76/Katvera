using System.Windows;
using Katvera.App.ViewModels;

namespace Katvera.App.Views.Dialogs;

public partial class CloneDialog : Window
{
    public CloneDialog(CloneDialogViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnCancelClick(object sender, RoutedEventArgs e) => DialogResult = false;
}
