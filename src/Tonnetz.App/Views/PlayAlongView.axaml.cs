using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Tonnetz.App.Controls;
using Tonnetz.App.ViewModels;

using Tonnetz.App.Localization;

namespace Tonnetz.App.Views;

public partial class PlayAlongView : UserControl
{
    private readonly Stopwatch _clock = new();
    private double _beat = -1;           // smoothed beat shown on screen
    private double _lastFrame;
    private bool _running;
    private PlayLane? _lane;
    private string _bar = "", _count = "";

    public PlayAlongView()
    {
        InitializeComponent();
        PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) Toggle(); };
        AttachedToVisualTree += (_, _) => Toggle();
        DetachedFromVisualTree += (_, _) => _running = false;
        SizeChanged += (_, e) => Arrange(e.NewSize);
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    private void Arrange(Size size)
    {
        bool narrow = size.Width < 560;
        StageCloseLabel.IsVisible = !narrow;
        StageDrumsLabel.IsVisible = !narrow;
        SheetLabel.IsVisible = !narrow;
        SheetSide.IsVisible = size.Width >= 760 && size.Height >= 560;   // the shapes need room; the sheet alone otherwise
    }

    private void Toggle()
    {
        bool want = IsEffectivelyVisible && VisualRoot is not null;
        if (want == _running) return;
        _running = want;
        if (!want) return;
        _beat = -1;
        _sideIndex = -1;
        if (Vm is { } vm) ShowSideCards(vm, 0);
        _clock.Restart();
        _lastFrame = 0;
        Request();
    }

    private void Request()
    {
        if (TopLevel.GetTopLevel(this) is { } top) top.RequestAnimationFrame(_ => Frame());
        else DispatcherTimer.RunOnce(Frame, TimeSpan.FromMilliseconds(16));
    }

    /// <summary>
    /// The engine's clock moves in steps of one audio buffer (5–20 ms). The screen runs its own clock at the tempo and is
    /// nudged toward the engine each frame, so cards glide instead of stuttering; a big difference (restart, loop) snaps.
    /// </summary>
    private void Frame()
    {
        if (!_running) return;
        var vm = Vm;
        double now = _clock.Elapsed.TotalSeconds, dt = now - _lastFrame;
        _lastFrame = now;
        if (vm is not null && vm.PlaybackBeat is { } counting && counting < -0.05 && vm.LeadInBeats > 0)
        {
            // the count-in: the first card waits, the beats count down
            _beat = -1;
            ShowCountIn(vm, counting);
        }
        else if (vm is not null && vm.PlaybackBeat is { } measured && vm.PlayLength > 0)
        {
            measured = Math.Max(0, measured);
            double length = vm.PlayLength;
            if (_beat < 0) _beat = measured;
            else
            {
                _beat += dt * vm.Bpm / 60.0;
                if (vm.Loop && _beat >= length) _beat -= length;
                double err = measured - _beat;
                if (vm.Loop)
                {
                    if (err > length / 2) err -= length;
                    else if (err < -length / 2) err += length;
                }
                if (Math.Abs(err) > 0.3) _beat = measured;
                else _beat += err * 0.12;
                if (vm.Loop && _beat < 0) _beat += length;
            }
            Show(vm, _beat);
        }
        Request();
    }

    private void ShowCountIn(MainViewModel vm, double beat)
    {
        _lane ??= Lane.ItemsPanelRoot as PlayLane;
        if (_lane is not null) _lane.Beat = 0;
        Timeline.Beat = 0;
        Sheet.Beat = -1;
        ShowSideCards(vm, 0);
        int total = (int)Math.Round(vm.LeadInBeats);
        int now = Math.Clamp(total + (int)Math.Floor(beat) + 1, 1, total);
        string bar = L.T("Count-in");
        string count = string.Join(" ", Enumerable.Range(1, total).Select(b => b == now ? b.ToString() : "·"));
        if (bar != _bar) BarText.Text = _bar = bar;
        if (count != _count) CountText.Text = _count = count;
    }

    private int _sideIndex = -1;

    /// <summary>The shapes beside the sheet: the chord being played and the next one.</summary>
    private void ShowSideCards(MainViewModel vm, int index)
    {
        var cards = vm.PlayCards;
        if (index == _sideIndex && NowCard.Content == (index < cards.Count ? cards[index] : null)) return;
        _sideIndex = index;
        NowCard.Content = index < cards.Count ? cards[index] : null;
        NextCard.Content = index + 1 < cards.Count ? cards[index + 1] : null;
    }

    private void Show(MainViewModel vm, double beat)
    {
        _lane ??= Lane.ItemsPanelRoot as PlayLane;
        if (_lane is not null) _lane.Beat = beat;
        Timeline.Beat = beat;
        if (vm.StageSheet && vm.PlayLength > 0) Sheet.Beat = beat % vm.PlayLength;

        var cards = vm.PlayCards;
        if (cards.Count == 0) return;
        var (i, _) = PlayLane.Locate(cards, beat, 1);
        var card = cards[i];
        ShowSideCards(vm, i);
        int bars = vm.Bars.Count;
        string bar = L.F("Bar {0}/{1}", card.Bar + 1, bars);
        int beatInBar = (int)Math.Floor(beat - card.Start) + 1;
        double left = card.End - beat;
        string count;
        if (i + 1 < cards.Count && left <= Math.Min(2, card.Beats) + 1e-9)
            count = "→ " + L.F("{0} in {1}", cards[i + 1].Symbol, Math.Ceiling(left - 1e-6).ToString("0"));
        else
            count = string.Join(" ", Enumerable.Range(1, Math.Max(1, (int)Math.Ceiling(card.Beats))).Select(b => b == beatInBar ? "●" : "○"));
        if (bar != _bar) BarText.Text = _bar = bar;
        if (count != _count) CountText.Text = _count = count;
    }
}
