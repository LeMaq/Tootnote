using Avalonia.Controls;

namespace Tonnetz.App.Views;

public partial class WelcomeView : UserControl
{
    public WelcomeView()
    {
        InitializeComponent();
        SizeChanged += (_, e) =>
        {
            bool narrow = e.NewSize.Width < 560, low = e.NewSize.Height < 520;
            LevelGrid.Columns = narrow ? 1 : 3;
            WelcomeToot.Width = low || narrow ? 60 : 96;
            WelcomeToot.Height = low || narrow ? 72 : 115;
        };
    }
}
