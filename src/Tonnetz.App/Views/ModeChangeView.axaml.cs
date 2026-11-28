using Avalonia.Controls;

namespace Tonnetz.App.Views;

public partial class ModeChangeView : UserControl
{
    public ModeChangeView()
    {
        InitializeComponent();
        // short screens: two rows of modes per page at most
        SizeChanged += (_, e) =>
        {
            bool narrow = e.NewSize.Width < 560;
            ModeList.Columns = narrow ? 2 : 3;
            RelativeList.Columns = narrow ? 2 : 4;
            ShiftList.Columns = narrow ? 1 : 2;
            ModeBody.Classes.Set("short", e.NewSize.Height < 560);
        };
    }
}
