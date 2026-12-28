using System.Windows.Controls;
using System.Windows.Input;
using Katvera.App.ViewModels;

namespace Katvera.App.Views;

public partial class NewCloneView : UserControl
{
    public NewCloneView()
    {
        InitializeComponent();
    }

    private void OnDetectedAppDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is NewCloneViewModel vm && vm.ContinueFromStep1Command.CanExecute(null))
        {
            vm.ContinueFromStep1Command.Execute(null);
        }
    }
}
