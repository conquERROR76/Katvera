using System.Windows;
using Katvera.App.ViewModels;

namespace Katvera.App.Views.Dialogs;

public partial class RemoveProfileDialog : Window
{
    public RemoveProfileDialog(RemoveProfileViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
