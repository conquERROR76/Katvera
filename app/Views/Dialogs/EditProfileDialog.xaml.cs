using System.Windows;
using Katvera.App.ViewModels;

namespace Katvera.App.Views.Dialogs;

public partial class EditProfileDialog : Window
{
    private readonly EditProfileViewModel _viewModel;

    public EditProfileDialog(EditProfileViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.Validate())
        {
            return;
        }

        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
