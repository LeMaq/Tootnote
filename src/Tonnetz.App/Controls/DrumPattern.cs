using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Tonnetz.App.Audio;
using Tonnetz.App.Theme;

namespace Tonnetz.App.Controls;

/// <summary>
/// One bar of a drum groove as a step grid: a row per drum (cymbals, snare, kick), a cell per sixteenth,
/// brighter for louder hits; the first sixteenth of each beat has a lighter cell so the beats can be counted.
/// </summary>
public sealed class DrumPattern : Control
{
    public static readonly StyledProperty<IReadOnlyList<DrumGridRow>?> RowsProperty =
        AvaloniaProperty.Register<DrumPattern, IReadOnlyList<DrumGridRow>?>(nameof(Rows));

    public IReadOnlyList<DrumGridRow>? Rows { get => GetValue(RowsProperty); set => SetValue(RowsProperty, value); }

    private const double RowHeight = 16, RowGap = 5, LabelWidth = 58, CellGap = 3;

    static DrumPattern() => AffectsRender<DrumPattern>(RowsProperty);

    public static Color ColorOf(DrumRow row) => row switch
    {
        DrumRow.Kick => Palette.Accent,
        DrumRow.Snare => Palette.Text,
        _ => Palette.Faint,
    };

    protected override Size MeasureOverride(Size available)
    {
        int n = Rows?.Count ?? 3;
        return new Size(double.IsInfinity(available.Width) ? 300 : available.Width, n * RowHeight + (n - 1) * RowGap);
    }

    public override void Render(DrawingContext ctx)
    {
        var rows = Rows;
        if (rows is null || rows.Count == 0 || Bounds.Width <= LabelWidth) return;
        double y = 0;
        foreach (var row in rows)
        {
            Palette.DrawCentered(ctx, row.Name, new Point(LabelWidth / 2 - 4, y + RowHeight / 2), Palette.Body, 11.5, Palette.MutedBrush);
            int steps = row.Steps.Count;
            double cell = (Bounds.Width - LabelWidth - CellGap * (steps - 1)) / steps;
            var color = ColorOf(row.Row);
            for (int i = 0; i < steps; i++)
            {
                double v = row.Steps[i];
                var r = new Rect(LabelWidth + i * (cell + CellGap), y, cell, RowHeight);
                IBrush brush = v > 0
                    ? new SolidColorBrush(color, 0.35 + 0.65 * Math.Clamp(v, 0, 1))
                    : i % 4 == 0 ? Palette.Line2Brush : Palette.Panel2Brush;
                ctx.DrawRectangle(brush, null, r, 3, 3);
            }
            y += RowHeight + RowGap;
        }
    }
}
