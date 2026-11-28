using Avalonia;
using Avalonia.Controls;

namespace Tonnetz.App.Views;

public partial class TuningEditorView : UserControl
{
    public TuningEditorView()
    {
        InitializeComponent();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        bool compact = availableSize.Width < 600;
        var pad = compact ? new Thickness(16, 10) : new Thickness(20, 12);
        TunHeader.Padding = pad;
        TunBody.Margin = pad;
        return base.MeasureOverride(availableSize);
    }
}
