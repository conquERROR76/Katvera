using System.Windows;
using Katvera.App.ViewModels;
using Katvera.App.Views.Dialogs;
using Katvera.Core;
using Microsoft.Win32;

namespace Katvera.App.Infrastructure;

public sealed class DialogService(LocalizationService localization, Func<Window?> ownerProvider) : IDialogService
{
    public RemoveProfileResult ShowRemoveProfileDialog(CloneProfile profile, string dataPath)
    {
        var vm = new RemoveProfileViewModel(profile, dataPath, localization);
        var dialog = new RemoveProfileDialog(vm);
        SetOwner(dialog);
        var confirmed = dialog.ShowDialog() == true;
        return new RemoveProfileResult(confirmed, confirmed && vm.DeleteData);
    }

    public CloneProfile? ShowEditProfileDialog(
        CloneProfile profile,
        MethodRecommendation recommendation,
        IReadOnlyList<EnvironmentTemplate> templates,
        string? defaultTemplateId)
    {
        var vm = new EditProfileViewModel(profile, recommendation, templates, defaultTemplateId, localization);
        var dialog = new EditProfileDialog(vm);
        SetOwner(dialog);
        return dialog.ShowDialog() == true ? vm.BuildUpdatedProfile() : null;
    }

    public bool ShowImportTemplateDialog(TemplateImportPreview preview)
    {
        var vm = new ImportTemplateViewModel(preview, localization);
        var dialog = new ImportTemplateDialog(vm);
        SetOwner(dialog);
        return dialog.ShowDialog() == true;
    }

    public UnsavedChangesChoice ShowUnsavedChangesDialog(string templateName, bool canSave)
    {
        var message = localization.Format("UnsavedDialog_Message", templateName);
        var dialog = new UnsavedChangesDialog(message, canSave);
        SetOwner(dialog);
        dialog.ShowDialog();
        return dialog.Choice;
    }

    public bool ShowConfirmDialog(string title, string message, string confirmLabel, bool isDestructive = false)
    {
        var dialog = new ConfirmDialog(title, message, confirmLabel, isDestructive);
        SetOwner(dialog);
        return dialog.ShowDialog() == true;
    }

    public void ShowErrorDialog(string title, string message, string? details = null)
    {
        var dialog = new ErrorDialog(title, message, details);
        SetOwner(dialog);
        dialog.ShowDialog();
    }

    public string? PickExecutableFile(string title)
    {
        var dlg = new OpenFileDialog
        {
            Title = title,
            Filter = $"{localization.GetString("Filter_Programs")} (*.exe)|*.exe|{localization.GetString("Filter_AllFiles")} (*.*)|*.*",
            CheckFileExists = true
        };
        var owner = ownerProvider();
        return (owner is not null ? dlg.ShowDialog(owner) : dlg.ShowDialog()) == true ? dlg.FileName : null;
    }

    public string? PickJsonFileToOpen(string title)
    {
        var dlg = new OpenFileDialog
        {
            Title = title,
            Filter = $"JSON (*.json)|*.json|{localization.GetString("Filter_AllFiles")} (*.*)|*.*",
            CheckFileExists = true
        };
        var owner = ownerProvider();
        return (owner is not null ? dlg.ShowDialog(owner) : dlg.ShowDialog()) == true ? dlg.FileName : null;
    }

    public string? PickJsonFileToSave(string title, string defaultFileName)
    {
        var dlg = new SaveFileDialog
        {
            Title = title,
            FileName = defaultFileName,
            DefaultExt = ".json",
            Filter = $"JSON (*.json)|*.json|{localization.GetString("Filter_AllFiles")} (*.*)|*.*"
        };
        var owner = ownerProvider();
        return (owner is not null ? dlg.ShowDialog(owner) : dlg.ShowDialog()) == true ? dlg.FileName : null;
    }

    public string? PickFile(string title, string typeName, string extension) =>
        Pick(new OpenFileDialog { Title = title, Filter = $"{typeName} (*{extension})|*{extension}", CheckFileExists = true });

    public string? PickFileToSave(string title, string typeName, string extension, string defaultFileName) =>
        Pick(new SaveFileDialog { Title = title, Filter = $"{typeName} (*{extension})|*{extension}", DefaultExt = extension, FileName = defaultFileName });

    private string? Pick(FileDialog dialog)
    {
        var owner = ownerProvider();
        return (owner is not null ? dialog.ShowDialog(owner) : dialog.ShowDialog()) == true ? dialog.FileName : null;
    }

    public string? ShowPasswordDialog(string title, string message, string confirmLabel, bool isNew)
    {
        var dialog = new PasswordDialog(title, message, confirmLabel, isNew, localization);
        SetOwner(dialog);
        return dialog.ShowDialog() == true ? dialog.Password : null;
    }

    public bool ShowSandboxDialog(SandboxDialogViewModel viewModel)
    {
        var dialog = new SandboxDialog(viewModel);
        SetOwner(dialog);
        return dialog.ShowDialog() == true;
    }

    public string? PickFolder(string title, string? initialDirectory = null)
    {
        var dlg = new OpenFolderDialog
        {
            Title = title
        };
        if (!string.IsNullOrWhiteSpace(initialDirectory) && System.IO.Directory.Exists(initialDirectory))
        {
            dlg.InitialDirectory = initialDirectory;
        }

        var owner = ownerProvider();
        return (owner is not null ? dlg.ShowDialog(owner) : dlg.ShowDialog()) == true ? dlg.FolderName : null;
    }

    private void SetOwner(Window dialog)
    {
        var owner = ownerProvider();
        // A dialog opened from another dialog belongs on top of that one.
        owner = Application.Current.Windows.OfType<Window>().LastOrDefault(w => w != dialog && w.IsActive && w.IsVisible) ?? owner;
        if (owner is not null && owner.IsLoaded && owner.IsVisible)
        {
            dialog.Owner = owner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
    }
}
