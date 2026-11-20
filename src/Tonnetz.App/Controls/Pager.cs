using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tonnetz.App.Theme;

namespace Tonnetz.App.Controls;

/// <summary>‹ 2 / 3 › for a <see cref="PagedItems"/>. Shows itself only when there is more than one page.</summary>
public sealed class Pager : StackPanel
{
    public static readonly StyledProperty<PagedItems?> TargetProperty = AvaloniaProperty.Register<Pager, PagedItems?>(nameof(Target));
    public PagedItems? Target { get => GetValue(TargetProperty); set => SetValue(TargetProperty, value); }

    private readonly Button _prev, _next;
    private readonly TextBlock _text;

    public Pager()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 2;
        VerticalAlignment = VerticalAlignment.Center;
        _prev = Make("left", "Previous page");
        _next = Make("right", "Next page");
        _text = new TextBlock
        {
            FontFamily = Palette.Mono, FontSize = 12, Foreground = Palette.MutedBrush, MinWidth = 40,
            TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        _prev.Click += (_, _) => Target?.PreviousPage();
        _next.Click += (_, _) => Target?.NextPage();
        Children.Add(_prev);
        Children.Add(_text);
        Children.Add(_next);
        IsVisible = false;
    }

    private static Button Make(string icon, string name)
    {
        var b = new Button { Content = new StrokeIcon { Kind = icon, Width = 16, Height = 16 } };
        b.Classes.Add("ghost");
        b.Classes.Add("icon");
        b.Classes.Add("small");
        AutomationProperties.SetName(b, name);
        return b;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != TargetProperty) return;
        if (change.OldValue is PagedItems old) old.PropertyChanged -= OnTargetChanged;
        if (change.NewValue is PagedItems now) now.PropertyChanged += OnTargetChanged;
        Update();
    }

    private void OnTargetChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == PagedItems.PageProperty || e.Property == PagedItems.PageCountProperty) Update();
    }

    private void Update()
    {
        var t = Target;
        int count = t?.PageCount ?? 1, page = t?.Page ?? 0;
        IsVisible = count > 1;
        _text.Text = $"{page + 1} / {count}";
        _prev.IsEnabled = page > 0;
        _next.IsEnabled = page < count - 1;
    }
}
