using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Tonnetz.App.Views;

/// <summary>
/// The chord picker never scrolls: the chord types are paged. Three arrangements:
///  • wide: circle of fifths | types, footer in one row;
///  • short (landscape phones): same, with the bass as a drop-down and a slimmer footer;
///  • compact (&lt; 760 px wide): roots as a 6 × 2 grid above the types, footer in rows.
/// </summary>
public partial class ChordPickerView : UserControl
{
    public const double CompactBreakpoint = 760, ShortBreakpoint = 560;
    private string? _key;

    public ChordPickerView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => ApplyLayout(e.NewSize);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // decide before measuring, so the first layout pass already uses the right arrangement
        if (!double.IsInfinity(availableSize.Width) && !double.IsInfinity(availableSize.Height)) ApplyLayout(availableSize);
        return base.MeasureOverride(availableSize);
    }

    private void ApplyLayout(Size size)
    {
        bool compact = size.Width < CompactBreakpoint;
        bool isShort = !compact && size.Height < ShortBreakpoint;
        string key = $"{compact}|{isShort}";
        if (_key == key) return;
        _key = key;

        PickerHeaderBorder.Padding = compact ? new Thickness(16, 12) : new Thickness(24, 14);
        PickerHeader.ColumnDefinitions = new ColumnDefinitions(compact ? "*,Auto" : "*,Auto,Auto");
        Place(OnlyInKeyBox, compact ? 1 : 0, compact ? 0 : 1);
        Place(CloseButton, 0, compact ? 1 : 2);

        // body: circle beside the types, or a grid of root buttons above them
        PickerBody.Margin = compact ? new Thickness(16, 12) : new Thickness(24, isShort ? 10 : 16);
        PickerBody.ColumnDefinitions = new ColumnDefinitions(compact ? "*" : "Auto,*");
        PickerBody.RowDefinitions = new RowDefinitions(compact ? "Auto,*" : "*");
        CircleColumn.IsVisible = !compact;
        RootGrid.IsVisible = compact;
        Place(RootGrid, 0, 0);
        Place(TypesColumn, compact ? 1 : 0, compact ? 0 : 1);
        QualityList.Columns = compact ? 2 : isShort ? 4 : 3;
        QualityList.MinColumnWidth = compact ? 120 : 140;

        // bass: pills when there is room, a drop-down otherwise
        bool pills = !compact && !isShort;
        BassPills.IsVisible = pills;
        BassBox.IsVisible = !pills;

        // footer
        PickerFooter.ColumnDefinitions = new ColumnDefinitions(compact ? "*" : "Auto,*,Auto");
        PickerFooter.RowDefinitions = new RowDefinitions(compact ? "Auto,Auto,Auto" : "Auto");
        Place(TypedColumn, 0, 0);
        Place(PreviewColumn, compact ? 1 : 0, compact ? 0 : 1);
        Place(ActionsColumn, compact ? 2 : 0, compact ? 0 : 2);
        ActionsColumn.HorizontalAlignment = compact ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        TypedLabel.IsVisible = !compact && !isShort;
        TypedBox.Width = compact ? double.NaN : 220;
        PreviewDiagram.IsVisible = !compact && !isShort;
        PreviewInfoText.IsVisible = !compact;
        CancelButton.IsVisible = !compact;   // the × in the header closes it too
    }

    private static void Place(Control c, int row, int column)
    {
        Grid.SetRow(c, row);
        Grid.SetColumn(c, column);
    }
}
