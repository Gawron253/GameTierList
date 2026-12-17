using System.Windows;
using System.Windows.Controls;
using GameTierList.Desktop.ViewModels;

namespace GameTierList.Desktop.Views;

public partial class BoardEntryDetailsView : UserControl, IOverlayView
{

    public BoardEntryDetailsView()
    {
        Services.ThemeManager.EnsureViewResources(this);
        InitializeComponent();
    }

    public event EventHandler? CloseRequested;

    event EventHandler? IOverlayView.FullWindowChanged
    {
        add { }
        remove { }
    }

    public bool IsFullWindow => false;

    public Size MaxCardSize => new(680, 740);

    public bool FillsHeight => false;
    public void OnOverlayClosed() { }
    private void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is BoardEntryDetailsViewModel details)
        {
            details.RemoveCopyCommand.Execute(null);
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => CloseRequested?.Invoke(this, EventArgs.Empty);
}
