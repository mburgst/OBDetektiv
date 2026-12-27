using Avalonia.Controls;

namespace OBDetektiv.Desktop;

public partial class VisitManeuversView : UserControl
{
    public VisitManeuversView()
    {
        InitializeComponent();
        Metrics.PropertyChanged += (_, change) =>
        {
            if (change.Property == ItemsControl.ItemsSourceProperty) MetricsScroll.ScrollToHome();
        };
    }
}
