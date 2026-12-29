using Katvera.App.ViewModels;
using Katvera.Core;

namespace Katvera.App.Infrastructure;

public sealed record RemoveProfileResult(bool Confirmed, bool DeleteData);

public enum UnsavedChangesChoice
{
    Save,
    DontSave,
    Cancel
}

public interface IDialogService
{
    RemoveProfileResult ShowRemoveProfileDialog(CloneProfile profile, string dataPath);
    CloneProfile? ShowEditProfileDialog(
        CloneProfile profile,
        MethodRecommendation recommendation,
        IReadOnlyList<EnvironmentTemplate> templates,
        string? defaultTemplateId);
    bool ShowImportTemplateDialog(TemplateImportPreview preview);
    UnsavedChangesChoice ShowUnsavedChangesDialog(string templateName, bool canSave);
    bool ShowConfirmDialog(string title, string message, string confirmLabel, bool isDestructive = false);
    void ShowErrorDialog(string title, string message, string? details = null);
    string? PickExecutableFile(string title);
    string? PickJsonFileToOpen(string title);
    string? PickJsonFileToSave(string title, string defaultFileName);
    string? PickFile(string title, string typeName, string extension);
    string? PickFileToSave(string title, string typeName, string extension, string defaultFileName);
    /// <summary>Null when cancelled. A new password is typed twice.</summary>
    string? ShowPasswordDialog(string title, string message, string confirmLabel, bool isNew);
    bool ShowSandboxDialog(SandboxDialogViewModel viewModel);
    string? PickFolder(string title, string? initialDirectory = null);
}
