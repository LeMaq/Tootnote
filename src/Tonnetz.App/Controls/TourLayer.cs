using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tonnetz.App.Localization;
using Tonnetz.App.Theme;

namespace Tonnetz.App.Controls;

/// <summary>
/// Coach marks: dims everything except one rectangle (the thing being explained) and puts Toot's speech bubble next
/// to it — below when there is room, otherwise above, kept inside the window.
/// </summary>
public sealed class TourLayer : Panel
{
    private readonly Border _bubble;
    private readonly TextBlock _title, _text, _step;
    private readonly Button _next, _skip;
    private Rect _hole;
    private readonly TourDim _dim = new();

    public event Action? NextClicked;
    public event Action? SkipClicked;

    public TourLayer()
    {
        _title = new TextBlock { Classes = { "head", "wrap" }, FontSize = 17 };
        _text = new TextBlock { Classes = { "wrap" }, FontSize = 14 };
        _step = new TextBlock { Classes = { "faint" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        _next = new Button { Classes = { "primary" } };
        _skip = new Button { Classes = { "ghost" } };
        _next.Click += (_, _) => NextClicked?.Invoke();
        _skip.Click += (_, _) => SkipClicked?.Invoke();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(_skip);
        buttons.Children.Add(_next);
        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        footer.Children.Add(_step);
        Grid.SetColumn(buttons, 1);
        footer.Children.Add(buttons);
        var words = new StackPanel { Spacing = 6 };
        words.Children.Add(_title);
        words.Children.Add(_text);
        words.Children.Add(footer);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
        row.Children.Add(new TootView { Mood = TootMood.Point, Width = 54, Height = 65, VerticalAlignment = VerticalAlignment.Top });
        Grid.SetColumn(words, 1);
        row.Children.Add(words);
        _bubble = new Border
        {
            Background = Palette.PanelBrush, BorderBrush = Palette.AccentBrush, BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 12), Child = row,
        };
        Children.Add(_dim);
        Children.Add(_bubble);
        Background = Brushes.Transparent;            // takes the clicks: the app waits while the tour talks
    }

    public void Show(Rect hole, string title, string text, int step, int count)
    {
        _hole = hole.Inflate(6);
        _dim.Hole = _hole;
        _dim.InvalidateVisual();
        _title.Text = title;
        _text.Text = text;
        _step.Text = $"{step} / {count}";
        _next.Content = step == count ? L.T("Done") : L.T("Next");
        _skip.Content = L.T("Skip");
        _skip.IsVisible = step < count;
        IsVisible = true;
        InvalidateArrange();
    }

    protected override Size MeasureOverride(Size available)
    {
        double w = Math.Min(420, Math.Max(200, (double.IsInfinity(available.Width) ? 800 : available.Width) - 24));
        _bubble.Measure(new Size(w, double.PositiveInfinity));
        _dim.Measure(available);
        return new Size(double.IsInfinity(available.Width) ? 800 : available.Width, double.IsInfinity(available.Height) ? 600 : available.Height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var size = _bubble.DesiredSize;
        double x = Math.Clamp(_hole.Center.X - size.Width / 2, 12, Math.Max(12, final.Width - size.Width - 12));
        double below = _hole.Bottom + 12, above = _hole.Top - 12 - size.Height;
        double y = below + size.Height <= final.Height - 12 ? below
                 : above >= 12 ? above
                 : Math.Max(12, final.Height - size.Height - 12);     // no room either side: over the bottom of the target
        _dim.Arrange(new Rect(final));
        _bubble.Arrange(new Rect(x, y, size.Width, size.Height));
        return final;
    }

}

/// <summary>The dimmed window with a lit rectangle.</summary>
internal sealed class TourDim : Control
{
    public Rect Hole { get; set; }

    public override void Render(DrawingContext ctx)
    {
        var all = new RectangleGeometry(new Rect(Bounds.Size));
        var hole = new RectangleGeometry(Hole, 10, 10);
        ctx.DrawGeometry(new SolidColorBrush(Color.FromArgb(170, 6, 7, 9)), null, new CombinedGeometry(GeometryCombineMode.Exclude, all, hole));
        ctx.DrawRectangle(null, new Pen(Palette.AccentBrush, 2), Hole, 10, 10);
    }
}
