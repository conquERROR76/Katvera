using Katvera.App.ViewModels;
using Katvera.Core;

namespace Katvera.App.Infrastructure;

/// <summary>Asks before a sandbox opens what it should contain, until the user turns the question off.</summary>
public static class SandboxQuestion
{
    /// <summary>Null when the user cancelled.</summary>
    public static async Task<SandboxAnswer?> AskAsync(KatveraServices services, LocalizationService localization, IDialogService dialogs,
        SandboxPurpose purpose, string? fileName = null)
    {
        var (settings, templates) = await Task.Run(() =>
        {
            AppSettings loaded;
            try { loaded = services.Settings.Load(); }
            catch { loaded = new(); }
            return (loaded, services.Templates.GetAll());
        });
        var question = new SandboxDialogViewModel(purpose, fileName, settings, templates, localization, dialogs);
        if (settings.SandboxStart != SandboxStart.Ask && question.CanOpen) return question.Answer;
        if (!dialogs.ShowSandboxDialog(question)) return null;
        if (question.ChangesSettings) await Task.Run(() => services.Settings.Save(question.Apply(services.Settings.Load())));
        return question.Answer;
    }

    /// <summary>Asks, then opens a sandbox without an app. Null when cancelled.</summary>
    public static async Task<LaunchResult?> OpenEmptyAsync(KatveraServices services, LocalizationService localization, IDialogService dialogs) =>
        await AskAsync(services, localization, dialogs, SandboxPurpose.Empty) is { Template: { } template } answer
            ? await Task.Run(() => services.Sandbox.Open(template, answer.WithApps))
            : null;
}
