using Avalonia.Controls;

namespace Tonnetz.App.Views;

/// <summary>Concept card. Tall enough: all three sections. Short (landscape phone): one section at a time, as tabs.</summary>
public partial class ConceptCardView : UserControl
{
    public ConceptCardView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => Arrange(e.NewSize);
        foreach (var tab in new[] { TabWhat, TabWhy, TabHow }) tab.IsCheckedChanged += (_, _) => Arrange(Bounds.Size);
    }

    private void Arrange(Avalonia.Size size)
    {
        bool tabs = size.Height < 600 || size.Width < 420;
        CardTabs.IsVisible = tabs;
        SecWhat.IsVisible = !tabs || TabWhat.IsChecked == true;
        SecWhy.IsVisible = !tabs || TabWhy.IsChecked == true;
        SecHow.IsVisible = !tabs || TabHow.IsChecked == true;
        CardToot.Width = size.Width < 420 ? 44 : 64;
        CardToot.Height = size.Width < 420 ? 52 : 76;
        CardLinks.IsVisible = size.Width >= 560;
    }
}
