using System.Windows;
using Katvera.App.Infrastructure;

namespace Katvera.App.Views.Dialogs;

public partial class PasswordDialog : Window
{
    private readonly LocalizationService _localization;
    private readonly bool _isNew;

    public PasswordDialog(string title, string message, string confirmLabel, bool isNew, LocalizationService localization)
    {
        InitializeComponent();
        _localization = localization;
        _isNew = isNew;
        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        ConfirmButton.Content = confirmLabel;
        RepeatPanel.Visibility = isNew ? Visibility.Visible : Visibility.Collapsed;
        Loaded += (_, _) => PasswordInput.Focus();
    }

    public string Password => PasswordInput.Password;

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        var error = Password.Length < 8 ? "Password_TooShort" : _isNew && Password != RepeatInput.Password ? "Password_Mismatch" : null;
        if (error is not null)
        {
            ErrorText.Text = _localization.GetString(error);
            ErrorText.Visibility = Visibility.Visible;
            return;
        }

        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => DialogResult = false;
}
