using System.Windows;
using Katvera.App.ViewModels;

namespace Katvera.App.Views.Dialogs;

public partial class ImportTemplateDialog : Window
{
    public ImportTemplateDialog(ImportTemplateViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnImportClick(object sender, RoutedEventArgs e)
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
