using System.Windows;
using Katvera.App.Infrastructure;

namespace Katvera.App.Views.Dialogs;

public partial class UnsavedChangesDialog : Window
{
    public UnsavedChangesDialog(string message, bool canSave)
    {
        InitializeComponent();
        MessageText.Text = message;
        SaveButton.IsEnabled = canSave;
    }

    public UnsavedChangesChoice Choice { get; private set; } = UnsavedChangesChoice.Cancel;

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        Choice = UnsavedChangesChoice.Save;
        DialogResult = true;
        Close();
    }

    private void OnDontSaveClick(object sender, RoutedEventArgs e)
    {
        Choice = UnsavedChangesChoice.DontSave;
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        Choice = UnsavedChangesChoice.Cancel;
        DialogResult = false;
        Close();
    }
}
