using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Tonnetz.App.Learn;
using Tonnetz.App.Localization;
using Tonnetz.App.Theme;

namespace Tonnetz.App.Controls;

/// <summary>
/// The small "?" that opens a concept card. Shown while the Learn lens is on (or always, with <see cref="Always"/>).
/// It sits inline in headers, so it takes space only when it is shown.
/// </summary>
public sealed class HelpBadge : Button
{
    public static readonly StyledProperty<string> ConceptProperty = AvaloniaProperty.Register<HelpBadge, string>(nameof(Concept), "");
    public static readonly StyledProperty<bool> AlwaysProperty = AvaloniaProperty.Register<HelpBadge, bool>(nameof(Always));

    public string Concept { get => GetValue(ConceptProperty); set => SetValue(ConceptProperty, value); }
    public bool Always { get => GetValue(AlwaysProperty); set => SetValue(AlwaysProperty, value); }

    protected override Type StyleKeyOverride => typeof(Button);

    public HelpBadge()
    {
        Classes.Add("helpbadge");
        Width = 22; Height = 22;
        Padding = new Thickness(0);
        Content = new TextBlock
        {
            Text = "?", FontWeight = FontWeight.Bold, FontSize = 13,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Foreground = Palette.InkBrush,
        };
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        Click += (_, e) => { LearnHub.Instance.Open(Concept); e.Handled = true; };
        Update();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        LearnHub.Instance.PropertyChanged += OnHub;
        Update();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        LearnHub.Instance.PropertyChanged -= OnHub;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == AlwaysProperty || change.Property == ConceptProperty) Update();
    }

    private void OnHub(object? s, System.ComponentModel.PropertyChangedEventArgs e) => Update();

    private void Update()
    {
        IsVisible = Always || LearnHub.Instance.LensOn;
        ToolTip.SetTip(this, Concept.Length == 0 ? null : L.F("What is this? {0}", Concepts.Title(Concept)));
        Avalonia.Automation.AutomationProperties.SetName(this, L.F("Explain: {0}", Concepts.Title(Concept)));
    }
}
