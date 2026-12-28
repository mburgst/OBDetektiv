using Avalonia.Controls;

namespace OBDetektiv.Desktop;

public partial class VisitVersionsView : UserControl
{
    public VisitVersionsView()
    {
        InitializeComponent();
        ChangeRows.PropertyChanged += (_, change) =>
        {
            if (change.Property == ItemsControl.ItemsSourceProperty) TableScroll.ScrollToHome();
        };
    }
}
