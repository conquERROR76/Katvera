using System.Windows;

namespace Katvera.App.Views.Dialogs;

public partial class ErrorDialog : Window
{
    public ErrorDialog(string title, string message, string? details = null)
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;

        if (!string.IsNullOrWhiteSpace(details))
        {
            DetailsPanel.Visibility = Visibility.Visible;
            DetailsText.Text = details;
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
