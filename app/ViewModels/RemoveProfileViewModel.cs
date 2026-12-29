using Katvera.App.Infrastructure;
using Katvera.Core;

namespace Katvera.App.ViewModels;

public sealed class RemoveProfileViewModel : ObservableObject
{
    private bool _deleteData;

    public RemoveProfileViewModel(CloneProfile profile, string dataPath, LocalizationService localization)
    {
        var isVm = profile.Method == IsolationMethod.PersistentVm;
        MessageText = localization.Format(isVm ? "RemoveDialog_VmMessage" : "RemoveDialog_Message", profile.Name);
        CheckText = localization.GetString(isVm ? "RemoveDialog_VmCheck" : "RemoveDialog_DeleteDataCheck");
        DataPathText = isVm ? localization.GetString("RemoveDialog_VmDetail") : localization.Format("RemoveDialog_DataPathLabel", dataPath);
    }

    public string MessageText { get; }
    public string CheckText { get; }
    public string DataPathText { get; }

    public bool DeleteData
    {
        get => _deleteData;
        set => SetProperty(ref _deleteData, value);
    }
}
