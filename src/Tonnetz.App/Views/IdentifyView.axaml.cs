using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Tonnetz.App.ViewModels;

namespace Tonnetz.App.Views;

/// <summary>
/// The identify dialog never scrolls. Three arrangements:
///  • regular: three-octave keyboard, the result, other readings | add one note side by side;
///  • short (landscape phones): keyboard, input and result on the left, the lists (taking turns) on the right;
///  • compact (&lt; 700 px wide): one octave of touch-sized keys at a time (‹ ›), the lists taking turns.
/// </summary>
public partial class IdentifyView : UserControl
{
    public const double CompactBreakpoint = 700, ShortBreakpoint = 520;
    private string? _key;
    private bool _oneList;
    private int _octaveLow = 60;   // compact keyboard: C4 … C5

    public IdentifyView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => ApplyLayout(e.NewSize);
        UpdateRange(false);
        DataContextChanged += (_, _) =>
        {
            if (Vm is { } vm) vm.PropertyChanged += (_, e) =>
            {
                // compact keyboard: follow a chord played on the MIDI keyboard to its octave
                if (e.PropertyName != nameof(IdentifyViewModel.BassMidi) || !OctaveNav.IsVisible || vm.BassMidi is not int bass) return;
                if (bass >= _octaveLow && bass < _octaveLow + 12) return;
                _octaveLow = Math.Clamp(bass / 12 * 12, 48, 72);
                UpdateRange(true);
            };
        };
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (!double.IsInfinity(availableSize.Width) && !double.IsInfinity(availableSize.Height)) ApplyLayout(availableSize);
        return base.MeasureOverride(availableSize);
    }

    private IdentifyViewModel? Vm => DataContext as IdentifyViewModel;

    private void ApplyLayout(Size size)
    {
        bool compact = size.Width < CompactBreakpoint;
        bool isShort = !compact && size.Height < ShortBreakpoint;
        bool roomy = size.Height >= 760;
        // the keys get what is left after the result and the lists have their share
        double keys = isShort ? 84 : compact ? Math.Clamp(Math.Floor((size.Height - 520) * 0.6), 100, 150)
                                             : Math.Clamp(Math.Floor((size.Height - 420) * 0.5), 84, 170);
        string key = $"{compact}|{isShort}|{roomy}|{keys}";
        if (_key == key) return;
        _key = key;

        IdHeaderBorder.Padding = compact ? new Thickness(16, 12) : new Thickness(24, 14);
        IdBody.Margin = compact ? new Thickness(16, 12) : new Thickness(24, isShort ? 10 : 16);
        OctaveNav.IsVisible = compact;
        TypeLabel.IsVisible = !compact && !isShort;
        PlayedText.IsVisible = !isShort;
        TopTonesList.IsVisible = !compact && !isShort && roomy;
        TopSymbolText.FontSize = isShort ? 26 : compact ? 30 : 36;
        Keys.MaxHeight = keys;
        UpdateRange(compact);

        _oneList = compact || isShort;
        ListSwitch.IsVisible = _oneList;
        ListsArea.ColumnDefinitions = new ColumnDefinitions(_oneList ? "*" : "*,*");
        Place(OtherReadings, 1, 0);
        Place(AddOnePanel, 1, _oneList ? 0 : 1);

        if (isShort)
        {
            // two columns: what you play | what it could also be
            IdBody.ColumnDefinitions = new ColumnDefinitions("*,320");
            IdBody.RowDefinitions = new RowDefinitions("Auto,Auto,*");
            Place(Keys, 0, 0);
            Place(InputRow, 1, 0);
            Place(ResultArea, 2, 0);
            Place(ListsArea, 0, 1, 3);
            Place(OctaveNav, 2, 0);
            Place(PlayedText, 2, 0);
        }
        else
        {
            IdBody.ColumnDefinitions = new ColumnDefinitions("*");
            IdBody.RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,*");
            Place(OctaveNav, 0, 0);
            Place(Keys, 1, 0);
            Place(InputRow, 2, 0);
            Place(PlayedText, 3, 0);
            Place(ResultArea, 4, 0);
            Place(ListsArea, 5, 0);
        }
        UpdateLists();
    }

    /// <summary>Three octaves when there is room; one octave (8 white keys, ≈ 40 px each on a phone) otherwise.</summary>
    private void UpdateRange(bool compact)
    {
        int low = compact ? _octaveLow : 48, high = compact ? _octaveLow + 12 : 83;
        Keys.LowMidi = low;
        Keys.HighMidi = high;
        OctaveText.Text = $"C{low / 12 - 1} – C{high / 12 - 1}";
    }

    private void OnOctaveDown(object? sender, RoutedEventArgs e)
    {
        _octaveLow = Math.Max(48, _octaveLow - 12);
        UpdateRange(true);
    }

    private void OnOctaveUp(object? sender, RoutedEventArgs e)
    {
        _octaveLow = Math.Min(72, _octaveLow + 12);
        UpdateRange(true);
    }

    private void UpdateLists()
    {
        OtherReadings.IsVisible = !_oneList || ListTabReadings.IsChecked == true;
        AddOnePanel.IsVisible = !_oneList || ListTabAdd.IsChecked == true;
    }

    private void OnListTabChanged(object? sender, RoutedEventArgs e) => UpdateLists();

    private static void Place(Control c, int row, int column, int rowSpan = 1)
    {
        Grid.SetRow(c, row);
        Grid.SetColumn(c, column);
        Grid.SetRowSpan(c, rowSpan);
    }
}
