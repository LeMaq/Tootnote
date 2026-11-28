using Avalonia.Controls;
using Avalonia.Layout;
using Tonnetz.App.Controls;

namespace Tonnetz.App.Views;

public partial class QuizView : UserControl
{
    public QuizView()
    {
        InitializeComponent();
        SizeChanged += (_, e) =>
        {
            bool narrow = e.NewSize.Width < 560, low = e.NewSize.Height < 560;
            if (OptionList.ItemsPanelRoot is EvenGrid g) g.Columns = narrow ? 1 : 2;
            QuizToot.IsVisible = !low || !narrow;
            QuizToot.Width = low ? 48 : 70;
            QuizToot.Height = low ? 58 : 84;
            FeedbackActions.Orientation = narrow ? Orientation.Vertical : Orientation.Horizontal;
        };
    }
}
