using System.Collections.ObjectModel;
using Katvera.App.Infrastructure;
using Katvera.Core;

namespace Katvera.App.ViewModels;

/// <summary>One template that can be picked as the mode of a sandbox.</summary>
public sealed class SandboxModeItem(EnvironmentTemplate template, LocalizationService localization, Action changed) : ObservableObject
{
    private bool _isSelected;
    public EnvironmentTemplate Template => template;
    public string Id => template.Id;
    public string DisplayName => localization.For(template.Name);
    public string Description => localization.For(template.Description);
    public override string ToString() => DisplayName;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value) && value) changed();
        }
    }

    public void RefreshLocalizedText()
    {
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(Description));
    }
}

public sealed class MemoryOption(int megabytes)
{
    public int Megabytes { get; } = megabytes;
    public string DisplayName { get; } = $"\u200E{megabytes / 1024.0:0.#} GB";
    public override string ToString() => DisplayName;

    /// <summary>Windows needs the other half. A stored value that is not in the list is added.</summary>
    public static IReadOnlyList<MemoryOption> For(int current)
    {
        var half = (int)(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 2 / (1024 * 1024));
        return new[] { 2048, 4096, 6144, 8192, 12288, 16384, 24576, 32768 }.Where(m => m <= Math.Max(4096, half + 512))
            .Append(current).Distinct().Order().Select(m => new MemoryOption(m)).ToList();
    }
}

public sealed class SharedFolderItem(string path, bool writable, Action changed) : ObservableObject
{
    private bool _writable = writable;
    public string Path { get; } = path;

    public bool Writable
    {
        get => _writable;
        set
        {
            if (SetProperty(ref _writable, value)) changed();
        }
    }
}

/// <summary>The general list of shared folders, used by Settings and by the question before a sandbox opens.</summary>
public sealed class SharedFolderList
{
    private readonly Action _changed;

    public SharedFolderList(IDialogService dialogs, LocalizationService localization, Action changed)
    {
        _changed = changed;
        AddCommand = new RelayCommand(() =>
        {
            var path = dialogs.PickFolder(localization.GetString("Folders_Pick"));
            if (string.IsNullOrWhiteSpace(path) || Items.Any(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase))) return;
            Items.Add(new SharedFolderItem(path, false, changed));
            changed();
        });
        RemoveCommand = new RelayCommand<SharedFolderItem>(item =>
        {
            if (item is not null && Items.Remove(item)) changed();
        });
    }

    public ObservableCollection<SharedFolderItem> Items { get; } = [];
    public RelayCommand AddCommand { get; }
    public RelayCommand<SharedFolderItem> RemoveCommand { get; }

    public void Load(IEnumerable<SharedFolder> folders)
    {
        Items.Clear();
        foreach (var folder in folders) Items.Add(new SharedFolderItem(folder.HostPath, !folder.ReadOnly, _changed));
    }

    public IReadOnlyList<SharedFolder> ToModel() => Items.Select(i => new SharedFolder(i.Path, !i.Writable)).ToArray();
}
