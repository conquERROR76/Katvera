using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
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
    private EventWaitHandle? _activationSignal;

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

            if (args.Uninstall)
            {
                FileContextMenu.Set(false, _localization);
                CloneShortcut.Unregister();
                Shutdown(0);
                return;
            }

            if (args.SetupLanguage is not null)
            {
                Shutdown(await Task.Run(() => FinishSetup(services, args.SetupLanguage, args.SetupFileMenu)));
                return;
            }

            if (args.OpenFile is not null)
            {
                Shutdown(await RunHeadlessFileAsync(services, args.OpenFile));
                return;
            }

            if (args.PrepareStatus is not null)
            {
                Shutdown(await RunHeadlessPrepareAsync(services, args.PrepareStatus));
                return;
            }

            if (args.ClonePath is not null)
            {
                Shutdown(await RunHeadlessCloneAsync(services, args.ClonePath));
                return;
            }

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

            // Two windows on the same data would overwrite each other's edits.
            _activationSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ActivationName(services.Paths.Root), out var isFirst);
            if (!isFirst)
            {
                AllowSetForegroundWindow(-1);
                _activationSignal.Set();
                Shutdown(0);
                return;
            }

            await ShowMainWindowAsync(services, settings, isCustomDataRoot);
            ThreadPool.RegisterWaitForSingleObject(_activationSignal, (_, _) => Dispatcher.BeginInvoke(ActivateMainWindow), null, Timeout.Infinite, false);
        }
        catch (Exception ex)
        {
            ShowFatalError(ex);
            Shutdown(1);
        }
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    private static string ActivationName(string dataRoot) =>
        @"Local\Katvera-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(dataRoot.ToUpperInvariant())))[..32];

    private void ActivateMainWindow()
    {
        if (_mainWindow is null)
        {
            return;
        }

        _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
        {
            SystemCommands.RestoreWindow(_mainWindow);
        }

        _mainWindow.Activate();
    }

    private async Task ShowMainWindowAsync(KatveraServices services, AppSettings settings, bool isCustomDataRoot)
    {
        var dialogs = new DialogService(_localization, () => _mainWindow);
        var viewModel = new MainViewModel(services, _localization, dialogs, isCustomDataRoot);
        _mainWindow = new MainWindow(viewModel);
        MainWindow = _mainWindow;
        ShutdownMode = ShutdownMode.OnMainWindowClose;

        var exiting = false;
        void Exit()
        {
            exiting = true;
            _mainWindow.Close();
            exiting = false; // Still here only when the user kept unsaved changes.
        }

        var desktop = new DesktopIntegration(_mainWindow, nearTray => ShowQuickLaunch(services, viewModel, nearTray, Exit), ActivateMainWindow);
        _mainWindow.HideOnClose = () => desktop.HasTray && !exiting;
        _mainWindow.Closed += (_, _) => desktop.Dispose();
        SessionEnding += (_, _) => exiting = true;
        viewModel.About.ExitRequested += Exit;
        viewModel.Settings.Saved += saved =>
        {
            if (!desktop.Apply(saved)) viewModel.Settings.ShowError(_localization.GetString("Settings_HotkeyTaken"));
        };

        _mainWindow.Show();
        await viewModel.NavigateAsync(AppPage.Clones);
        if (!desktop.Apply(settings)) viewModel.Clones.ShowStatus(_localization.GetString("Settings_HotkeyTaken"));
        _ = PrepareReadyAppsAsync(services, viewModel);
        if (settings.CheckUpdates && !isCustomDataRoot) _ = CheckForUpdateAsync(services, viewModel);
    }

    /// <summary>Prepares what is missing and renews old copies. Costs nothing when all is ready.</summary>
    private async Task PrepareReadyAppsAsync(KatveraServices services, MainViewModel viewModel)
    {
        var first = !await Task.Run(() => services.Sandbox.ReadyAppsPrepared);
        if (first) viewModel.Clones.ShowStatus(_localization.GetString("Settings_ReadyDownloading"));
        var complete = await PrepareUntilDoneAsync(services, null);
        if (first) viewModel.Clones.ShowStatus(_localization.GetString(complete ? "Settings_ReadyDone" : "Settings_ReadyMissing"));
    }

    private static async Task<bool> PrepareUntilDoneAsync(KatveraServices services, IProgress<PrepareProgress>? progress)
    {
        var complete = await Task.Run(() => services.Sandbox.PrepareReadyApps(progress));
        // An opened sandbox stops the preparation, so go on once it is closed. It needs a few seconds to show up as running.
        // Other failures, such as a lost connection, get three more tries.
        for (var tries = 3; !complete && tries > 0;)
        {
            await Task.Delay(TimeSpan.FromSeconds(10));
            if (await Task.Run(services.Sandbox.IsRunning))
            {
                tries = 3;
                continue;
            }

            tries--;
            complete = await Task.Run(() => services.Sandbox.PrepareReadyApps(progress));
        }

        return complete;
    }

    /// <summary>At most once a day. Being offline is normal, so failures stay silent here.</summary>
    private async Task CheckForUpdateAsync(KatveraServices services, MainViewModel viewModel)
    {
        try
        {
            if (services.Settings.Load().LastUpdateCheck > DateTimeOffset.Now.AddDays(-1)) return;
            var update = await services.Updates.CheckAsync(AboutViewModel.CurrentVersion);
            await Task.Run(() => services.Settings.Save(services.Settings.Load() with { LastUpdateCheck = DateTimeOffset.Now }));
            if (update is null) return;
            viewModel.About.SetUpdate(update);
            viewModel.Clones.ShowStatus(_localization.Format("Update_AvailableStatus", update.Version));
        }
        catch
        {
            // The About page shows the reason when the user checks by hand.
        }
    }

    private QuickLaunchWindow? _quickLaunch;

    private async void ShowQuickLaunch(KatveraServices services, MainViewModel viewModel, bool nearTray, Action exit)
    {
        if (_quickLaunch is not null)
        {
            _quickLaunch.Close();
            return;
        }

        List<ProfileItemViewModel> items;
        try
        {
            var profiles = await Task.Run(() => services.Profiles.GetAll());
            items = profiles.OrderByDescending(p => p.LastLaunchedAt ?? p.CreatedAt).Select(p => new ProfileItemViewModel(p, _localization, false)).ToList();
        }
        catch (Exception ex)
        {
            ShowStyledError(_localization.GetString("ErrorDialog_DefaultTitle"), _localization.FormatError(ex));
            return;
        }

        if (_quickLaunch is not null) return;
        _quickLaunch = new QuickLaunchWindow(items, nearTray);
        _quickLaunch.Closed += (_, _) => _quickLaunch = null;
        _quickLaunch.OpenAppRequested += ActivateMainWindow;
        _quickLaunch.ExitRequested += exit;
        _quickLaunch.OpenSandboxRequested += async () =>
        {
            try
            {
                if (await SandboxQuestion.OpenEmptyAsync(services, _localization, new DialogService(_localization, () => _mainWindow)) is { Success: false } failed)
                    ShowStyledError(_localization.GetString("Clones_OpenSandbox"), _localization.For(failed.Error));
            }
            catch (Exception ex)
            {
                ShowStyledError(_localization.GetString("Clones_OpenSandbox"), _localization.FormatError(ex));
            }
        };
        _quickLaunch.ProfileChosen += async item =>
        {
            await RunHeadlessLaunchAsync(services, item.Id.ToString());
            if (viewModel.CurrentPage == AppPage.Clones) await viewModel.Clones.LoadAsync();
        };
        _quickLaunch.Show();
    }

    /// <summary>The setup passes its language and the right-click menu choice. An update keeps the language that the user picked in the app.</summary>
    private int FinishSetup(KatveraServices services, string language, bool fileMenu)
    {
        if (!File.Exists(services.Paths.SettingsFile)) services.Settings.Save(new AppSettings { Language = language });
        _localization.SetLanguage(services.Settings.Load().Language);
        FileContextMenu.Set(fileMenu, _localization);
        return 0;
    }

    /// <summary>The setup runs this and reads "percent|installing" from the status file, and "done" at the end.</summary>
    private static async Task<int> RunHeadlessPrepareAsync(KatveraServices services, string statusFile)
    {
        var progress = new StatusFile(statusFile);
        try { return await PrepareUntilDoneAsync(services, progress) ? 0 : 1; }
        finally { progress.Write("done"); }
    }

    private sealed class StatusFile(string path) : IProgress<PrepareProgress>
    {
        public void Report(PrepareProgress value) => Write($"{value.Percent}|{(value.Installing ? 1 : 0)}");

        public void Write(string text)
        {
            // The setup may be reading right now. The next report comes soon.
            try { File.WriteAllText(path, text); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private async Task<int> RunHeadlessFileAsync(KatveraServices services, string file)
    {
        file = Path.GetFullPath(file);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var dialogs = new DialogService(_localization, () => _mainWindow);
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(file));
        if (await SandboxQuestion.AskAsync(services, _localization, dialogs, SandboxPurpose.File, name) is not { Template: { } template } answer) return 0;
        var result = await Task.Run(() => services.Sandbox.OpenFile(file, template, answer.WithApps));
        if (result.Success) return 0;
        ShowStyledError(_localization.GetString("Shell_OpenInSandbox"),
            result.Error is not null ? _localization.For(result.Error) : _localization.GetString("Clones_LaunchFailedTitle"));
        return 1;
    }

    /// <summary>"Clone this app" from the right-click menu.</summary>
    private async Task<int> RunHeadlessCloneAsync(KatveraServices services, string path)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try
        {
            var dialogs = new DialogService(_localization, () => null);
            var program = await Task.Run(() => AppFinder.Find(path)) ?? dialogs.PickExecutableFile(_localization.GetString("NewClone_PickExeTitle"));
            if (program is null) return 0;
            var (recommendation, profiles) = await Task.Run(() => (services.Advisor.Recommend(program), services.Profiles.GetAll()));
            var question = new CloneDialogViewModel(program, recommendation, profiles, _localization);
            if (new CloneDialog(question) { WindowStartupLocation = WindowStartupLocation.CenterScreen }.ShowDialog() != true) return 0;
            var profile = question.Build();
            await Task.Run(() => services.Profiles.Save(profile));
            if (question.Shortcut) CloneShortcut.Create(profile);
            return question.OpenNow ? await RunHeadlessLaunchAsync(services, profile.Id.ToString()) : 0;
        }
        catch (Exception ex)
        {
            ShowStyledError(_localization.GetString("Shell_Clone"), _localization.FormatError(ex), ex.ToString());
            return 1;
        }
    }

    private async Task<int> RunHeadlessLaunchAsync(KatveraServices services, string rawGuid)
    {
        if (rawGuid.EndsWith(CloneShortcut.Extension, StringComparison.OrdinalIgnoreCase)) rawGuid = CloneShortcut.Read(rawGuid)?.ToString() ?? rawGuid;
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

            bool? withApps = null;
            if (profile.Method is IsolationMethod.WindowsSandbox or IsolationMethod.IsolatedClone)
            {
                if (_mainWindow is null) ShutdownMode = ShutdownMode.OnExplicitShutdown;
                if (await SandboxQuestion.AskAsync(services, _localization, new DialogService(_localization, () => _mainWindow), SandboxPurpose.Profile) is not { } answer) return 0;
                withApps = answer.WithApps;
            }

            var result = await Task.Run(() => services.Launcher.Launch(profile, withApps));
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
            "help" => AppPage.Help,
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
            case "dialog-password":
            {
                dialog = new PasswordDialog(_localization.GetString("Backup_Title"), _localization.GetString("Backup_Message"),
                    _localization.GetString("Backup_Confirm"), true, _localization);
                break;
            }
            case "dialog-sandbox":
            case "dialog-sandbox-file":
            {
                var isFile = dialogKey.EndsWith("file", StringComparison.Ordinal);
                dialog = new SandboxDialog(new SandboxDialogViewModel(isFile ? SandboxPurpose.File : SandboxPurpose.Empty, isFile ? "fatura.pdf.exe" : null,
                    settings, templates, _localization, new DialogService(_localization, () => null)));
                break;
            }
            case "dialog-clone":
            {
                var rec = await Task.Run(() => services.Advisor.Recommend(sampleProfile.ExecutablePath));
                dialog = new CloneDialog(new CloneDialogViewModel(sampleProfile.ExecutablePath, rec, profiles, _localization));
                break;
            }
            case "dialog-quick":
            {
                dialog = new QuickLaunchWindow(profiles.Select(p => new ProfileItemViewModel(p, _localization, false)).ToList(), false);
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
        // Windows itself mirrors a right-to-left window, so the rendered content is still unmirrored.
        BitmapSource image = window.FlowDirection == FlowDirection.RightToLeft ? new TransformedBitmap(bitmap, new ScaleTransform(-1, 1)) : bitmap;
        encoder.Frames.Add(BitmapFrame.Create(image));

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
        string? openFile = null;
        string? prepareStatus = null;
        string? clonePath = null;
        string? setupLanguage = null;
        var setupFileMenu = false;
        var uninstall = false;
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
            else if (string.Equals(arg, "--open-file", StringComparison.OrdinalIgnoreCase) && i + 1 < rawArgs.Length)
            {
                openFile = rawArgs[++i];
            }
            else if (string.Equals(arg, "--uninstall", StringComparison.OrdinalIgnoreCase))
            {
                uninstall = true;
            }
            else if (string.Equals(arg, "--setup", StringComparison.OrdinalIgnoreCase) && i + 2 < rawArgs.Length)
            {
                setupLanguage = rawArgs[++i];
                setupFileMenu = rawArgs[++i] == "1";
            }
            else if (string.Equals(arg, "--clone", StringComparison.OrdinalIgnoreCase) && i + 1 < rawArgs.Length)
            {
                clonePath = rawArgs[++i];
            }
            else if (string.Equals(arg, "--prepare", StringComparison.OrdinalIgnoreCase) && i + 1 < rawArgs.Length)
            {
                prepareStatus = rawArgs[++i];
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

        return new ParsedArgs(dataRoot, launchId, openFile, prepareStatus, clonePath, setupLanguage, setupFileMenu, uninstall, screenshotPage, screenshotOut, debugLang, debugWidth, debugHeight, debugStep);
    }

    private sealed record ParsedArgs(
        string? DataRoot,
        string? LaunchId,
        string? OpenFile,
        string? PrepareStatus,
        string? ClonePath,
        string? SetupLanguage,
        bool SetupFileMenu,
        bool Uninstall,
        string? ScreenshotPage,
        string? ScreenshotOutputPath,
        string? DebugLanguage,
        int? DebugWidth,
        int? DebugHeight,
        int? DebugStep);
}
