using Avalonia;
using Avalonia.Controls;

namespace Tonnetz.App.Controls;

/// <summary>
/// Equal-width cells like UniformGrid, but cell edges are placed on whole pixels (floor(i · w / n)), so the cells
/// always add up to exactly the available width. UniformGrid rounds every cell up and can overflow by a pixel.
/// </summary>
public sealed class EvenGrid : Panel
{
    public static readonly StyledProperty<int> ColumnsProperty = AvaloniaProperty.Register<EvenGrid, int>(nameof(Columns), 1);
    public static readonly StyledProperty<int> RowsProperty = AvaloniaProperty.Register<EvenGrid, int>(nameof(Rows));
    public static readonly StyledProperty<double> SpacingProperty = AvaloniaProperty.Register<EvenGrid, double>(nameof(Spacing));
    /// <summary>When set, uses fewer columns (down to 1) so no cell gets narrower than this.</summary>
    public static readonly StyledProperty<double> MinColumnWidthProperty = AvaloniaProperty.Register<EvenGrid, double>(nameof(MinColumnWidth));

    /// <summary>Number of columns. With Rows = 1, the column count follows the number of children.</summary>
    public int Columns { get => GetValue(ColumnsProperty); set => SetValue(ColumnsProperty, value); }
    public int Rows { get => GetValue(RowsProperty); set => SetValue(RowsProperty, value); }
    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }
    public double MinColumnWidth { get => GetValue(MinColumnWidthProperty); set => SetValue(MinColumnWidthProperty, value); }

    static EvenGrid() => AffectsMeasure<EvenGrid>(ColumnsProperty, RowsProperty, SpacingProperty, MinColumnWidthProperty);

    private double _width = double.PositiveInfinity;

    private int Cols(int count)
    {
        int cols = Rows == 1 ? Math.Max(1, count) : Math.Max(1, Columns);
        if (MinColumnWidth > 0 && !double.IsInfinity(_width))
            cols = Math.Clamp((int)Math.Floor((_width + Spacing) / (MinColumnWidth + Spacing)), 1, cols);
        return cols;
    }

    private static double Edge(int i, int n, double width, double spacing)
        => Math.Floor(i * (width + spacing) / n);

    protected override Size MeasureOverride(Size availableSize)
    {
        _width = availableSize.Width;
        var kids = Children.Where(c => c.IsVisible).ToList();
        int cols = Cols(kids.Count);
        int rows = (kids.Count + cols - 1) / cols;
        double cellW = double.IsInfinity(availableSize.Width) ? double.PositiveInfinity
            : Math.Max(0, Math.Floor((availableSize.Width - Spacing * (cols - 1)) / cols));
        double maxW = 0, rowsH = 0;
        for (int r = 0; r < rows; r++)
        {
            double rowH = 0;
            for (int c = 0; c < cols && r * cols + c < kids.Count; c++)
            {
                var k = kids[r * cols + c];
                k.Measure(new Size(cellW, double.PositiveInfinity));
                maxW = Math.Max(maxW, k.DesiredSize.Width);
                rowH = Math.Max(rowH, k.DesiredSize.Height);
            }
            rowsH += rowH;
        }
        double width = double.IsInfinity(availableSize.Width) ? maxW * cols + Spacing * (cols - 1) : availableSize.Width;
        return new Size(width, rowsH + Spacing * Math.Max(0, rows - 1));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _width = finalSize.Width;
        var kids = Children.Where(c => c.IsVisible).ToList();
        int cols = Cols(kids.Count);
        int rows = (kids.Count + cols - 1) / cols;
        double y = 0;
        for (int r = 0; r < rows; r++)
        {
            double rowH = 0;
            for (int c = 0; c < cols && r * cols + c < kids.Count; c++) rowH = Math.Max(rowH, kids[r * cols + c].DesiredSize.Height);
            for (int c = 0; c < cols && r * cols + c < kids.Count; c++)
            {
                double x0 = Edge(c, cols, finalSize.Width, Spacing);
                double x1 = Edge(c + 1, cols, finalSize.Width, Spacing) - Spacing;
                kids[r * cols + c].Arrange(new Rect(x0, y, Math.Max(0, x1 - x0), rowH));
            }
            y += rowH + Spacing;
        }
        return finalSize;
    }
}
