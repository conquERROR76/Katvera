using Katvera.App.Infrastructure;
using Katvera.Core;

namespace Katvera.App.ViewModels;

/// <summary>What is about to open. A profile brings its own template, so only the apps are asked.</summary>
public enum SandboxPurpose { Profile, Empty, File }

/// <summary>Template is null for a profile.</summary>
public sealed record SandboxAnswer(bool WithApps, EnvironmentTemplate? Template);

public sealed class SandboxDialogViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly SandboxPurpose _purpose;
    private bool _withApps;
    private MemoryOption? _memory;
    private SandboxModeItem? _custom;

    public SandboxDialogViewModel(SandboxPurpose purpose, string? fileName, AppSettings settings,
        IReadOnlyList<EnvironmentTemplate> templates, LocalizationService localization, IDialogService dialogs)
    {
        _purpose = purpose;
        _settings = settings;
        FileName = fileName;
        _withApps = settings.SandboxStart != SandboxStart.Empty;
        Folders = new SharedFolderList(dialogs, localization, () => OnPropertyChanged(nameof(CanOpen)));
        Folders.Load(settings.SharedFolders);
        Modes = SandboxModes.All.Select(id => templates.FirstOrDefault(t => t.Id == id)).OfType<EnvironmentTemplate>()
            .Select(t => new SandboxModeItem(t, localization, ModeChanged)).ToList();
        CustomModes = templates.Where(t => t.Method == IsolationMethod.WindowsSandbox && !SandboxModes.All.Contains(t.Id))
            .Select(t => new SandboxModeItem(t, localization, ModeChanged)).ToList();
        MemoryOptions = MemoryOption.For(settings.MemoryInMB);
        _memory = MemoryOptions.First(m => m.Megabytes == settings.MemoryInMB);

        var wanted = purpose == SandboxPurpose.File ? settings.FileTemplateId : settings.SandboxTemplateId;
        _custom = CustomModes.FirstOrDefault(m => m.Id == wanted);
        if (_custom is not null) UseCustom = true;
        else (Modes.FirstOrDefault(m => m.Id == wanted) ?? Modes[0]).IsSelected = true;
    }

    public string? FileName { get; }
    public bool HasFile => FileName is not null;
    public bool AsksMode => _purpose != SandboxPurpose.Profile;
    public IReadOnlyList<SandboxModeItem> Modes { get; }
    public IReadOnlyList<SandboxModeItem> CustomModes { get; }
    public bool HasCustomModes => CustomModes.Count > 0;
    public IReadOnlyList<MemoryOption> MemoryOptions { get; }
    public SharedFolderList Folders { get; }
    public bool Remember { get; set; }

    public bool WithApps { get => _withApps; set => SetProperty(ref _withApps, value); }
    public bool IsEmptyChoice { get => !_withApps; set => WithApps = !value; }
    public MemoryOption? Memory { get => _memory; set => SetProperty(ref _memory, value); }

    private bool _useCustom;
    public bool UseCustom
    {
        get => _useCustom;
        set
        {
            if (!SetProperty(ref _useCustom, value)) return;
            if (value) _custom ??= CustomModes.FirstOrDefault();
            ModeChanged();
        }
    }

    public SandboxModeItem? Custom
    {
        get => _custom;
        set
        {
            if (SetProperty(ref _custom, value)) ModeChanged();
        }
    }

    private SandboxModeItem? Selected => UseCustom ? Custom : Modes.FirstOrDefault(m => m.IsSelected);
    public bool ShowsFolders => AsksMode && Selected?.Id == SandboxModes.Shared;
    /// <summary>A template of the user may set its own memory.</summary>
    public bool CanSetMemory => Selected?.Template.MemoryInMB is null;
    public bool CanOpen => !AsksMode || Selected is not null && (!ShowsFolders || Folders.Items.Count > 0);

    private void ModeChanged()
    {
        OnPropertyChanged(nameof(Custom));
        OnPropertyChanged(nameof(ShowsFolders));
        OnPropertyChanged(nameof(CanSetMemory));
        OnPropertyChanged(nameof(CanOpen));
    }

    public SandboxAnswer Answer
    {
        get
        {
            if (!AsksMode || Selected is not { } mode) return new(WithApps, null);
            return new(WithApps, mode.Template.MemoryInMB is null ? mode.Template with { MemoryInMB = Memory?.Megabytes } : mode.Template);
        }
    }

    /// <summary>The folder list is always kept, because the shared mode reads it from the settings.</summary>
    public AppSettings Apply(AppSettings current)
    {
        if (AsksMode) current = current with { SharedFolders = Folders.ToModel() };
        if (!Remember) return current;
        current = current with { SandboxStart = WithApps ? SandboxStart.WithApps : SandboxStart.Empty };
        if (!AsksMode || Selected is not { } mode) return current;
        current = current with { MemoryInMB = Memory?.Megabytes ?? current.MemoryInMB };
        return _purpose == SandboxPurpose.File ? current with { FileTemplateId = mode.Id } : current with { SandboxTemplateId = mode.Id };
    }

    public bool ChangesSettings => Remember || AsksMode && !Folders.ToModel().SequenceEqual(_settings.SharedFolders);
}
