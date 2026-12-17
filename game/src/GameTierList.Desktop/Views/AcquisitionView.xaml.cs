using System.Windows.Controls;
using System.Windows.Input;
using GameTierList.Desktop.ViewModels;

namespace GameTierList.Desktop.Views;

public partial class AcquisitionView : UserControl
{
    public AcquisitionView()
    {
        Services.ThemeManager.EnsureViewResources(this);
        InitializeComponent();
    }

    private void OnNameKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is AcquisitionViewModel vm && vm.CreateCommand.CanExecute(null))
        {
            vm.CreateCommand.Execute(null);
            e.Handled = true;
        }
    }
}
