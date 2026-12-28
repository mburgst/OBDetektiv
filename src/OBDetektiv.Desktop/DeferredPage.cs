using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace OBDetektiv.Desktop;

// Tab headers and navigation exist immediately. Keep the first view for this window's
// lifetime so that switching tabs preserves local edits, focus targets and scroll offsets.
public sealed class DeferredPage : Decorator
{
    public IDataTemplate PageTemplate { get; set; } = null!;

    // The XAML template has its own namescope. Resolve anchors inside this page only.
    internal Control? Section(string name) =>
        Child?.GetLogicalDescendants().OfType<Control>().FirstOrDefault(c => c.Name == name);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (IsVisible) EnsureContent();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && IsVisible && this.IsAttachedToVisualTree())
            EnsureContent();
    }

    private void EnsureContent()
    {
        Child ??= PageTemplate.Build(DataContext)
            ?? throw new InvalidOperationException("Tab template produced no view.");
    }
}
