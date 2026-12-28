using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Katvera.App.Infrastructure;
using Katvera.App.ViewModels;
using Katvera.App.Views;
using Katvera.App.Views.Dialogs;
using Katvera.Core;

namespace Katvera.App;

public partial class App : Application
{
    private readonly LocalizationService _localization = new();
    private MainWindow? _mainWindow;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        RegisterGlobalExceptionHandlers();
        _localization.SetLanguage("tr");

        try
        {
            var args = ParseArguments(e.Args);
            var isCustomDataRoot = !string.IsNullOrWhiteSpace(args.DataRoot);
            var services = await Task.Run(() => KatveraServices.CreateDefault(args.DataRoot));

            AppSettings settings;
            try
            {
                settings = await Task.Run(() => services.Settings.Load());
            }
            catch
            {
                settings = new AppSettings();
            }

            _localization.SetLanguage(settings.Language);

            if (args.LaunchId is not null)
            {
                var exitCode = await RunHeadlessLaunchAsync(services, args.LaunchId);
                Shutdown(exitCode);
                return;
            }

#if DEBUG
            if (args.ScreenshotPage is not null && args.ScreenshotOutputPath is not null)
            {
                if (!string.IsNullOrWhiteSpace(args.DebugLanguage))
                {
                    _localization.SetLanguage(args.DebugLanguage);
                }

                await CaptureDebugScreenshotAsync(
                    services,
                    args.ScreenshotPage,
                    args.ScreenshotOutputPath,
                    args.DebugWidth,
                    args.DebugHeight,
                    args.DebugStep,
                    isCustomDataRoot);
                Shutdown(0);
                return;
            }
#endif

            await ShowMainWindowAsync(services, isCustomDataRoot);
        }
        catch (Exception ex)
        {
            ShowFatalError(ex);
            Shutdown(1);
        }
    }

    private async Task ShowMainWindowAsync(KatveraServices services, bool isCustomDataRoot)
    {
        var dialogs = new DialogService(_localization, () => _mainWindow);
        var viewModel = new MainViewModel(services, _localization, dialogs, isCustomDataRoot);
        _mainWindow = new MainWindow(viewModel);
        MainWindow = _mainWindow;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        _mainWindow.Show();
        await viewModel.NavigateAsync(AppPage.Clones);
    }

    private async Task<int> RunHeadlessLaunchAsync(KatveraServices services, string rawGuid)
    {
        if (!Guid.TryParse(rawGuid, out var profileId))
        {
            ShowStyledError(
                _localization.GetString("Clones_LaunchFailedTitle"),
                _localization.Format("Clones_InvalidGuid", rawGuid));
            return 1;
        }

        try
        {
            var profiles = await Task.Run(() => services.Profiles.GetAll());
            var profile = profiles.FirstOrDefault(p => p.Id == profileId);
            if (profile is null)
            {
                ShowStyledError(
                    _localization.GetString("Clones_LaunchFailedTitle"),
                    _localization.Format("Clones_ProfileNotFound", profileId));
                return 1;
            }

            var result = await Task.Run(() => services.Launcher.Launch(profile));
            if (!result.Success)
            {
                var message = result.Error is not null
                    ? _localization.For(result.Error)
                    : _localization.GetString("Clones_LaunchFailedTitle");
                ShowStyledError(_localization.GetString("Clones_LaunchFailedTitle"), message);
                return 1;
            }

            return 0;
        }
        catch (Exception ex)
        {
            ShowStyledError(_localization.GetString("Clones_LaunchFailedTitle"), _localization.FormatError(ex), ex.ToString());
            return 1;
        }
    }

#if DEBUG
    private async Task CaptureDebugScreenshotAsync(
        KatveraServices services,
        string pageArg,
        string outputPath,
        int? width,
        int? height,
        int? step,
        bool isCustomDataRoot)
    {
        var normalized = pageArg.ToLowerInvariant();
        if (normalized.StartsWith("dialog-", StringComparison.Ordinal))
        {
            await CaptureDialogScreenshotAsync(services, normalized, outputPath);
            return;
        }

        var page = normalized switch
        {
            "clones" => AppPage.Clones,
            "new" => AppPage.NewClone,
            "designer" => AppPage.Designer,
            "settings" => AppPage.Settings,
            "about" => AppPage.About,
            _ => AppPage.Clones
        };

        var dialogs = new DialogService(_localization, () => _mainWindow);
        var viewModel = new MainViewModel(services, _localization, dialogs, isCustomDataRoot);
        _mainWindow = new MainWindow(viewModel)
        {
            Width = width ?? 1280,
            Height = height ?? 800,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -32000,
            Top = -32000,
            ShowInTaskbar = false,
            ShowActivated = false
        };

        MainWindow = _mainWindow;
        _mainWindow.Show();
        await viewModel.NavigateAsync(page);

        if (page == AppPage.NewClone && step is 2 or 3 && viewModel.NewClone.DetectedApps.Count > 0)
        {
            var first = viewModel.NewClone.DetectedApps[0];
            await viewModel.NewClone.OpenExecutableDirectlyAsync(first.ExecutablePath, first.Name);
            if (step == 3)
            {
                if (!viewModel.NewClone.ContinueFromStep2Command.CanExecute(null))
                {
                    var available = viewModel.NewClone.MethodOptions.FirstOrDefault(o => o.Available);
                    if (available is not null)
                    {
                        viewModel.NewClone.SelectMethodCommand.Execute(available);
                    }
                }

                if (viewModel.NewClone.ContinueFromStep2Command.CanExecute(null))
                {
                    viewModel.NewClone.ContinueFromStep2Command.Execute(null);
                }
            }
        }

        await WaitForRenderAsync();
        await RenderWindowToPngAsync(_mainWindow, outputPath);
        _mainWindow.Close();
    }

    private async Task CaptureDialogScreenshotAsync(KatveraServices services, string dialogKey, string outputPath)
    {
        var profiles = await Task.Run(() => services.Profiles.GetAll());
        var templates = await Task.Run(() => services.Templates.GetAll());
        var settings = await Task.Run(() => services.Settings.Load());
        var sampleProfile = profiles.FirstOrDefault() ?? new CloneProfile
        {
            Name = "Sample Profile",
            AppName = "App",
            ExecutablePath = @"C:\Windows\System32\notepad.exe",
            Method = IsolationMethod.WindowsSandbox,
            Color = "#4CC9F0",
            Badge = "SP"
        };

        Window dialog;
        switch (dialogKey)
        {
            case "dialog-edit":
            {
                var rec = await Task.Run(() => services.Advisor.Recommend(sampleProfile.ExecutablePath));
                var vm = new EditProfileViewModel(sampleProfile, rec, templates, settings.DefaultTemplateId, _localization);
                dialog = new EditProfileDialog(vm);
                break;
            }
            case "dialog-remove":
            {
                var vm = new RemoveProfileViewModel(sampleProfile, services.Paths.ProfileData(sampleProfile.Id), _localization);
                dialog = new RemoveProfileDialog(vm);
                break;
            }
            case "dialog-import":
            {
                var template = templates.FirstOrDefault() ?? new EnvironmentTemplate
                {
                    Id = "sample-template",
                    Name = new LocalizedText("Örnek Şablon", "Sample Template")
                };
                var issues = await Task.Run(() => services.Sandbox.Validate(template with { Persistent = true }));
                var preview = new TemplateImportPreview(
                    template,
                    ReplacesExisting: true,
                    Changes: [new TemplateChange("MemoryInMB", "4096", "8192"), new TemplateChange("Networking", "False", "True")],
                    Issues: issues);
                var vm = new ImportTemplateViewModel(preview, _localization);
                dialog = new ImportTemplateDialog(vm);
                break;
            }
            case "dialog-unsaved":
            {
                var name = templates.FirstOrDefault() is { } t ? _localization.For(t.Name) : "Template";
                dialog = new UnsavedChangesDialog(_localization.Format("UnsavedDialog_Message", name), canSave: true);
                break;
            }
            case "dialog-confirm":
            {
                dialog = new ConfirmDialog(
                    _localization.GetString("Designer_DeleteTitle"),
                    _localization.Format("Designer_DeleteConfirmWithProfiles", "Minimal Windows", 2),
                    _localization.GetString("Common_Delete"),
                    isDestructive: true);
                break;
            }
            default:
            {
                dialog = new ErrorDialog(
                    _localization.GetString("ErrorDialog_DefaultTitle"),
                    _localization.GetString("Clones_LaunchFailedTitle"),
                    "System.InvalidOperationException: Example diagnostic details.");
                break;
            }
        }

        dialog.WindowStartupLocation = WindowStartupLocation.Manual;
        dialog.Left = -32000;
        dialog.Top = -32000;
        dialog.ShowInTaskbar = false;
        dialog.ShowActivated = false;
        dialog.Show();

        await WaitForRenderAsync();
        await RenderWindowToPngAsync(dialog, outputPath);
        dialog.Close();
    }

    private static async Task RenderWindowToPngAsync(Window window, string outputPath)
    {
        var dpi = VisualTreeHelper.GetDpi(window);
        var target = (FrameworkElement)window.Content;
        target.UpdateLayout();

        var pixelWidth = Math.Max(1, (int)Math.Round(target.ActualWidth * dpi.DpiScaleX));
        var pixelHeight = Math.Max(1, (int)Math.Round(target.ActualHeight * dpi.DpiScaleY));
        var bitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(target);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        var directory = Path.GetDirectoryName(Path.GetFullPath(outputPath));
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var stream = File.Create(outputPath);
        encoder.Save(stream);
    }

    private static async Task WaitForRenderAsync()
    {
        await Task.Delay(250);
        await Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        await Task.Delay(100);
        await Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
    }
#endif

    private void RegisterGlobalExceptionHandlers()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            ShowFatalError(args.Exception);
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
            {
                try
                {
                    Dispatcher.Invoke(() => ShowFatalError(ex));
                }
                catch
                {
                    // Dispatcher unavailable during catastrophic crash.
                }
            }
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            args.SetObserved();
            Dispatcher.BeginInvoke(() => ShowFatalError(args.Exception));
        };
    }

    private void ShowFatalError(Exception ex)
    {
        var title = _localization.GetString("ErrorDialog_DefaultTitle");
        ShowStyledError(title, _localization.FormatError(ex), ex.ToString());
    }

    private void ShowStyledError(string title, string message, string? details = null)
    {
        var dialog = new ErrorDialog(title, message, details);
        if (_mainWindow is not null && _mainWindow.IsLoaded && _mainWindow.IsVisible)
        {
            dialog.Owner = _mainWindow;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        dialog.ShowDialog();
    }

    private static ParsedArgs ParseArguments(string[] rawArgs)
    {
        string? dataRoot = null;
        string? launchId = null;
        string? screenshotPage = null;
        string? screenshotOut = null;
        string? debugLang = null;
        int? debugWidth = null;
        int? debugHeight = null;
        int? debugStep = null;

        for (var i = 0; i < rawArgs.Length; i++)
        {
            var arg = rawArgs[i];
            if (string.Equals(arg, "--data-root", StringComparison.OrdinalIgnoreCase) && i + 1 < rawArgs.Length)
            {
                dataRoot = rawArgs[++i];
            }
            else if (string.Equals(arg, "--launch", StringComparison.OrdinalIgnoreCase) && i + 1 < rawArgs.Length)
            {
                launchId = rawArgs[++i];
            }
#if DEBUG
            else if (string.Equals(arg, "--screenshot", StringComparison.OrdinalIgnoreCase) && i + 2 < rawArgs.Length)
            {
                screenshotPage = rawArgs[++i];
                screenshotOut = rawArgs[++i];
            }
            else if (string.Equals(arg, "--lang", StringComparison.OrdinalIgnoreCase) && i + 1 < rawArgs.Length)
            {
                debugLang = rawArgs[++i];
            }
            else if (string.Equals(arg, "--size", StringComparison.OrdinalIgnoreCase) && i + 1 < rawArgs.Length)
            {
                var parts = rawArgs[++i].Split('x', 'X');
                if (parts.Length == 2 && int.TryParse(parts[0], out var w) && int.TryParse(parts[1], out var h))
                {
                    debugWidth = w;
                    debugHeight = h;
                }
            }
            else if (string.Equals(arg, "--step", StringComparison.OrdinalIgnoreCase) && i + 1 < rawArgs.Length && int.TryParse(rawArgs[++i], out var s))
            {
                debugStep = s;
            }
#endif
        }

        return new ParsedArgs(dataRoot, launchId, screenshotPage, screenshotOut, debugLang, debugWidth, debugHeight, debugStep);
    }

    private sealed record ParsedArgs(
        string? DataRoot,
        string? LaunchId,
        string? ScreenshotPage,
        string? ScreenshotOutputPath,
        string? DebugLanguage,
        int? DebugWidth,
        int? DebugHeight,
        int? DebugStep);
}
