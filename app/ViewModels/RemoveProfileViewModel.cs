using Katvera.App.Infrastructure;
using Katvera.Core;

namespace Katvera.App.ViewModels;

public sealed class RemoveProfileViewModel : ObservableObject
{
    private bool _deleteData;

    public RemoveProfileViewModel(CloneProfile profile, string dataPath, LocalizationService localization)
    {
        MessageText = localization.Format("RemoveDialog_Message", profile.Name);
        DataPathText = localization.Format("RemoveDialog_DataPathLabel", dataPath);
    }

    public string MessageText { get; }
    public string DataPathText { get; }

    public bool DeleteData
    {
        get => _deleteData;
        set => SetProperty(ref _deleteData, value);
    }
}
