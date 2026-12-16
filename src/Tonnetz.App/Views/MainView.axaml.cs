using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Tonnetz.App.ViewModels;

namespace Tonnetz.App.Views;

/// <summary>How the widgets are arranged; chosen from the view's width and height (desktop window or phone screen alike).</summary>
public enum LayoutMode
{
    /// <summary>≥ 1180 × 620: everything at once — key + progression on top, shape | piano &amp; fretboard | theory below.</summary>
    Workstation,
    /// <summary>
    /// Tablets and small windows. ≥ 1000 px tall (portrait): progression on top, key + shape | theory, piano / fretboard tabs.
    /// Otherwise: key + progression on top, a navigation rail and one widget (shape pinned beside it when wide).
    /// </summary>
    Stacked,
    /// <summary>Wide but short (a phone on its side): the progression on the left, the chosen widget on the right.</summary>
    Side,
    /// <summary>Phones (&lt; 700 px wide): the progression on top, one widget, a navigation bar at the bottom.</summary>
    Phone,
}

/// <summary>The widgets that take turns in one place when there is no room to show them all.</summary>
public enum DeckPage { Key, Shape, Keyboard, Neck, Theory }

/// <summary>
/// The main screen is a fixed frame: it never scrolls. Every widget has a fixed place for a given window size,
/// and what does not fit is paged inside its widget or one tap away (tabs / navigation bar). See docs/UX.md.
/// </summary>
public partial class MainView : UserControl
{
    public const double PhoneMaxWidth = 700, WorkstationMinWidth = 1180, WorkstationMinHeight = 620, StackedMinHeight = 560;
    private const int RailWidth = 76;

    public LayoutMode Mode { get; private set; } = LayoutMode.Workstation;
    /// <summary>Workstation only: piano and fretboard are both shown (tall windows) instead of taking turns.</summary>
    public bool MiddleSplit { get; private set; }
    /// <summary>The widget shown in the shared place (when the layout has one).</summary>
    public DeckPage Page { get; private set; } = DeckPage.Shape;
    /// <summary>The widgets that currently take turns, in navigation order (empty when everything is visible).</summary>
    public IReadOnlyList<DeckPage> DeckPages => _deck;

    private List<DeckPage> _deck = new();
    private string? _layoutKey;
    private bool _syncingNav;
    private double _captionReserve;
    private MainViewModel? _vm;

    public MainView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => HookViewModel();
        ShapeWidget.SizeChanged += (_, e) => ArrangeShape(e.NewSize);
        KeyboardWidget.SizeChanged += (_, e) => ArrangeKeyboard(e.NewSize);
        ProgressionWidget.SizeChanged += (_, e) => ArrangeProgressionHeader(e.NewSize.Width);
        ChordPage.SizeChanged += (_, _) => SplitChordPage();
        CirclePage.SizeChanged += (_, e) => ArrangeCirclePage(e.NewSize);
    }

    public static LayoutMode ModeFor(double width, double height)
        => width < PhoneMaxWidth ? LayoutMode.Phone
         : width >= WorkstationMinWidth && height >= WorkstationMinHeight ? LayoutMode.Workstation
         : height >= StackedMinHeight ? LayoutMode.Stacked
         : LayoutMode.Side;

    /// <summary>Called by the desktop window when it draws its own title bar: keeps the window buttons clear.</summary>
    /// <summary>In full screen the window's caption buttons are gone: show our own way back.</summary>
    public void SetFullScreen(bool fullScreen) => ExitFullScreenButton.IsVisible = fullScreen;

    private void OnExitFullScreen(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is MainWindow w) w.ExitFullScreen();
    }

    public void SetCaptionReserve(double width)
    {
        _captionReserve = width;
        _layoutKey = null;
        InvalidateMeasure();
    }

    /// <summary>Shows one of the widgets that take turns (also used by the navigation bar).</summary>
    public void ShowPage(DeckPage page)
    {
        if (!_deck.Contains(page)) return;
        Page = page;
        UpdateDeck();
    }

    private void HookViewModel()
    {
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnViewModelChanged;
            _vm.PanelsChanged -= OnPanelsChanged;
            _vm.RevealRequested -= Reveal;
            _vm.TourRequested -= StartTour;
        }
        _vm = DataContext as MainViewModel;
        if (_vm is not null)
        {
            _vm.PropertyChanged += OnViewModelChanged;
            _vm.PanelsChanged += OnPanelsChanged;
            _vm.RevealRequested += Reveal;
            _vm.TourRequested += StartTour;
        }
        _layoutKey = null;
        InvalidateMeasure();
    }

    private void OnPanelsChanged()
    {
        _layoutKey = null;
        InvalidateMeasure();
    }

    /// <summary>Bring a panel into sight (phones and rails show one at a time).</summary>
    public void Reveal(string target)
    {
        var page = target switch
        {
            "theory" => DeckPage.Theory, "keyboard" => DeckPage.Keyboard, "shape" => DeckPage.Shape, "key" => DeckPage.Key,
            _ => (DeckPage?)null,
        };
        if (page is { } p && _deck.Contains(p)) ShowPage(p);
    }

    // ───────────────────────── tour ─────────────────────────

    private int _tourStep = -1;
    private List<(Func<Control?> Target, string Title, string Text)>? _tour;

    public void StartTour()
    {
        HideFlyouts();
        _tour = new()
        {
            (() => TopBarControls, "Your instrument", "Guitar, bass or piano, with any tuning. Everything else follows it."),
            (() => ProgressionWidget, "Your progression", "Tap a bar to select it, double-tap to replace it, + to add. The colours show each chord’s job."),
            (() => PlayButton, "Play it", "Hear it with the tempo and rhythm you like; the chords scroll by so you can play along."),
            (() => TheoryWidget.IsEffectivelyVisible ? TheoryWidget : NavBar, "Understand it", "What the chord is made of, what can come next, and the circle of fifths."),
            (() => LearnButton, "Learn", "Turn this on and every ? explains the idea behind what you see — with the math."),
            (() => ViewButton, "Your way", "Level, language, which panels you see, the knowledge test and this tour."),
        };
        _tourStep = -1;
        Tour.NextClicked -= NextTourStep; Tour.NextClicked += NextTourStep;
        Tour.SkipClicked -= EndTour; Tour.SkipClicked += EndTour;
        NextTourStep();
    }

    private void NextTourStep()
    {
        if (_tour is null) return;
        while (++_tourStep < _tour.Count)
        {
            var target = _tour[_tourStep].Target();
            if (target is null || !target.IsEffectivelyVisible || target.Bounds.Width < 1) continue;
            var origin = target.TranslatePoint(new Point(0, 0), this) ?? new Point(0, 0);
            var (_, title, text) = _tour[_tourStep];
            Tour.Show(new Rect(origin, target.Bounds.Size), Localization.L.T(title), Localization.L.T(text), _tourStep + 1, _tour.Count);
            return;
        }
        EndTour();
    }

    private void EndTour()
    {
        Tour.IsVisible = false;
        _tour = null;
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        // a dialog opened from inside a menu (View › Learn › Test, Sound › Keyboard › Identify): close the menu
        if (e.PropertyName is nameof(MainViewModel.Overlay) or nameof(MainViewModel.Concept)) HideFlyouts();
        if (e.PropertyName is nameof(MainViewModel.ToneRows) or nameof(MainViewModel.Completions)) SplitChordPage();
        if (e.PropertyName is nameof(MainViewModel.IsFretted) or nameof(MainViewModel.IsPiano))
        {
            _layoutKey = null;
            InvalidateMeasure();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // decide before measuring, so the first layout pass already uses the right arrangement
        if (!double.IsInfinity(availableSize.Width) && !double.IsInfinity(availableSize.Height)) ApplyLayout(availableSize);
        return base.MeasureOverride(availableSize);
    }

    // ───────────────────────── the frame ─────────────────────────

    private void ApplyLayout(Size size)
    {
        double w = size.Width, h = size.Height;
        var mode = ModeFor(w, h);
        bool fretted = _vm?.IsFretted ?? true;
        double topH = mode == LayoutMode.Phone ? 100 : 52;
        bool split = mode == LayoutMode.Workstation && h - topH - 230 - 36 >= 560;
        bool pin = mode switch
        {
            LayoutMode.Stacked => w - RailWidth - 330 - 48 >= 560,
            LayoutMode.Side => w - 320 - RailWidth - 48 >= 900,
            _ => false,
        };
        int bar = w < PhoneMaxWidth ? 0 : w < 1280 ? 1 : 2;
        bool tallStack = mode == LayoutMode.Stacked && h >= 1000;
        bool wideColumns = w >= 1600;
        bool showKey = _vm?.ShowKeyPanel ?? true, showTheory = _vm?.ShowTheoryPanel ?? true;
        string key = $"{mode}|{fretted}|{split}|{pin}|{tallStack}|{bar}|{wideColumns}|{_captionReserve}|{showKey}|{showTheory}";
        if (key == _layoutKey) return;
        _layoutKey = key;
        Mode = mode;
        MiddleSplit = split;

        ApplyTopBar(bar, wideColumns);

        foreach (var c in Widgets) { c.IsVisible = false; Place(c, 0, 0); }
        Body.Margin = new Thickness(mode == LayoutMode.Phone ? 10 : 12);
        OverlayContent.Margin = new Thickness(mode is LayoutMode.Phone or LayoutMode.Side ? 8 : 24);
        ConceptContent.Margin = OverlayContent.Margin;
        var deck = new List<DeckPage>();
        int deckRow = 0, deckCol = 0, deckColSpan = 1;

        switch (mode)
        {
            case LayoutMode.Workstation:
            {
                string sw = wideColumns ? "380" : "340", tw = wideColumns ? "380" : "330";
                Body.ColumnDefinitions = new ColumnDefinitions(showTheory ? $"{sw},*,{tw}" : $"{sw},*");
                int cols = showTheory ? 3 : 2;
                if (showKey) { Show(KeyWidget, 0, 0); Show(ProgressionWidget, 0, 1, 1, cols - 1); }
                else Show(ProgressionWidget, 0, 0, 1, cols);
                if (split || !fretted)
                {
                    Body.RowDefinitions = new RowDefinitions(fretted ? "Auto,*,Auto" : "Auto,*");
                    Show(ShapeWidget, 1, 0, fretted ? 2 : 1);
                    if (showTheory) Show(TheoryWidget, 1, 2, fretted ? 2 : 1);
                    Show(KeyboardWidget, 1, 1);
                    if (fretted) Show(NeckWidget, 2, 1);
                }
                else
                {
                    Body.RowDefinitions = new RowDefinitions("Auto,Auto,*");
                    Show(ShapeWidget, 1, 0, 2);
                    if (showTheory) Show(TheoryWidget, 1, 2, 2);
                    Show(NavBar, 1, 1);
                    deck.AddRange(new[] { DeckPage.Keyboard, DeckPage.Neck });
                    (deckRow, deckCol) = (2, 1);
                }
                break;
            }
            case LayoutMode.Stacked when tallStack:
                // portrait tablets: the progression across the top, key + shape | theory in the middle,
                // piano / fretboard at the bottom (taking turns when fretted)
                Body.ColumnDefinitions = new ColumnDefinitions("*,*");
                Body.RowDefinitions = new RowDefinitions(fretted ? "Auto,Auto,3*,Auto,2*" : "Auto,Auto,3*,2*");
                Show(ProgressionWidget, 0, 0, 1, 2);
                int span = showTheory ? 1 : 2;
                if (showKey) { Show(KeyWidget, 1, 0, 1, span); Show(ShapeWidget, 2, 0, 1, span); }
                else Show(ShapeWidget, 1, 0, 2, span);
                if (showTheory) Show(TheoryWidget, 1, 1, 2);
                if (fretted)
                {
                    Show(NavBar, 3, 0, 1, 2);
                    deck.AddRange(new[] { DeckPage.Keyboard, DeckPage.Neck });
                    (deckRow, deckCol, deckColSpan) = (4, 0, 2);
                }
                else Show(KeyboardWidget, 3, 0, 1, 2);
                break;

            case LayoutMode.Stacked:
                // a navigation rail on the left of the shared place (Material's medium-width pattern)
                Body.ColumnDefinitions = new ColumnDefinitions(pin ? $"{RailWidth},330,*" : $"{RailWidth},190,*");
                Body.RowDefinitions = new RowDefinitions("Auto,*");
                if (showKey) { Show(KeyWidget, 0, 0, 1, 2); Show(ProgressionWidget, 0, 2); }
                else Show(ProgressionWidget, 0, 0, 1, 3);
                Show(NavBar, 1, 0);
                if (pin)
                {
                    Show(ShapeWidget, 1, 1);
                    (deckRow, deckCol) = (1, 2);
                }
                else
                {
                    deck.Add(DeckPage.Shape);
                    (deckRow, deckCol, deckColSpan) = (1, 1, 2);
                }
                deck.Add(DeckPage.Keyboard);
                if (fretted) deck.Add(DeckPage.Neck);
                if (showTheory) deck.Add(DeckPage.Theory);
                break;

            case LayoutMode.Side:
                Body.ColumnDefinitions = new ColumnDefinitions(pin ? $"320,{RailWidth},330,*" : $"320,{RailWidth},*");
                Body.RowDefinitions = new RowDefinitions("*");
                Show(ProgressionWidget, 0, 0);
                Show(NavBar, 0, 1);
                if (showKey) deck.Add(DeckPage.Key);
                if (pin) Show(ShapeWidget, 0, 2);
                else deck.Add(DeckPage.Shape);
                (deckRow, deckCol) = (0, pin ? 3 : 2);
                deck.Add(DeckPage.Keyboard);
                if (fretted) deck.Add(DeckPage.Neck);
                if (showTheory) deck.Add(DeckPage.Theory);
                break;

            default:   // phone
                Body.ColumnDefinitions = new ColumnDefinitions("*");
                Body.RowDefinitions = new RowDefinitions("Auto,*,Auto");
                Show(ProgressionWidget, 0, 0);
                Show(NavBar, 2, 0);
                (deckRow, deckCol) = (1, 0);
                if (showKey) deck.Add(DeckPage.Key);
                deck.AddRange(new[] { DeckPage.Shape, DeckPage.Keyboard });
                if (fretted) deck.Add(DeckPage.Neck);
                if (showTheory) deck.Add(DeckPage.Theory);
                break;
        }

        foreach (var p in deck) Place(WidgetFor(p), deckRow, deckCol, 1, deckColSpan);
        _deck = deck;
        if (!deck.Contains(Page))
            Page = deck.Count == 0 ? Page
                 : mode == LayoutMode.Workstation || tallStack ? (fretted ? DeckPage.Neck : DeckPage.Keyboard)
                 : pin ? DeckPage.Theory
                 : DeckPage.Shape;

        // the key gets a page of its own on phones and in the side layout: its details are shown inline there
        bool keyInDeck = deck.Contains(DeckPage.Key);
        KeyDetails.IsVisible = keyInDeck;
        KeyDetailsPager.IsVisible = keyInDeck;
        KeyWhyButton.IsVisible = !keyInDeck;
        KeyChip.IsVisible = keyInDeck;

        // progression tiles: the shape diagrams need height; phones and the side column show symbol-only tiles
        bool mini = mode is LayoutMode.Side or LayoutMode.Phone;
        BarList.Classes.Set("mini", mini);
        BarList.Orientation = mode == LayoutMode.Side ? Orientation.Vertical : Orientation.Horizontal;
        BarList.Columns = mode == LayoutMode.Side ? 2 : 1;
        BarList.ItemWidth = mode switch { LayoutMode.Side => double.NaN, LayoutMode.Phone => 96, _ => 124 };
        BarList.Spacing = mode == LayoutMode.Workstation ? 10 : 8;

        // navigation: tabs (workstation), a rail (stacked / side) or a bottom bar (phone)
        bool rail = (mode == LayoutMode.Stacked && !tallStack) || mode == LayoutMode.Side;
        bool stackedLabels = rail || mode == LayoutMode.Phone;
        NavGrid.Rows = rail ? 0 : 1;
        NavGrid.Columns = rail ? 1 : 0;
        NavGrid.VerticalAlignment = rail ? VerticalAlignment.Top : VerticalAlignment.Stretch;
        foreach (var rb in NavButtons)
        {
            if (rb.Content is StackPanel sp)
            {
                sp.Orientation = stackedLabels ? Orientation.Vertical : Orientation.Horizontal;
                sp.Spacing = stackedLabels ? 3 : 7;
            }
            rb.FontSize = stackedLabels ? 11 : 13;
            rb.Padding = stackedLabels ? new Thickness(1, 6) : new Thickness(6, 4);
            rb.MinHeight = stackedLabels ? 52 : 36;
        }
        NavBar.IsVisible = deck.Count > 1;
        UpdateDeck();
        if (ProgressionWidget.Bounds.Width > 0) ArrangeProgressionHeader(ProgressionWidget.Bounds.Width);
    }

    private void ApplyTopBar(int bar, bool wide)
    {
        bool phone = bar == 0;
        TopBarGrid.ColumnDefinitions = new ColumnDefinitions(phone ? "*,Auto,Auto" : "Auto,*,Auto,Auto");
        Place(Brand, 0, 0);
        if (phone)
        {
            Place(TopBarRight, 0, 1);
            Place(CaptionSpace, 0, 2);
            Place(TopBarControls, 1, 0, 1, 3);
        }
        else
        {
            Place(TopBarControls, 0, 1);
            Place(TopBarRight, 0, 2);
            Place(CaptionSpace, 0, 3);
        }
        // the tuning box takes what is left (up to 300 px); labels go first when space is short
        IdentifyLabel.IsVisible = bar == 2;
        LearnLabel.IsVisible = bar == 2;
        // phones: the name is on the launcher already; the lens switch is in the View menu
        BrandText.IsVisible = bar > 0;
        LearnButton.IsVisible = bar > 0;
        ViewLabel.IsVisible = bar == 2;
        StageLabel.IsVisible = bar == 2;
        PlayLabel.IsVisible = bar == 2;
        DrumsLabel.IsVisible = bar == 2;
        TempoLabel.IsVisible = bar >= 1;
        // the reference pitch is information only: it gives its room to the buttons below 1600 px
        ReferencePitch.IsVisible = bar == 2 && wide;
        // buttons that show only their icon get the narrow padding
        foreach (var (button, label) in new (Control, Control)[]
                 { (IdentifyButton, IdentifyLabel), (LearnButton, LearnLabel), (ViewButton, ViewLabel), (StageButton, StageLabel),
                   (PlayButton, PlayLabel), (DrumsButton, DrumsLabel) })
            button.Classes.Set("icon", !label.IsVisible);
        CaptionSpace.Width = _captionReserve;
    }

    private IEnumerable<Control> Widgets => new Control[] { KeyWidget, ProgressionWidget, NavBar, ShapeWidget, KeyboardWidget, NeckWidget, TheoryWidget };
    private IEnumerable<RadioButton> NavButtons => new[] { NavKey, NavShape, NavKeyboard, NavNeck, NavTheory };

    private Control WidgetFor(DeckPage p) => p switch
    {
        DeckPage.Key => KeyWidget,
        DeckPage.Shape => ShapeWidget,
        DeckPage.Keyboard => KeyboardWidget,
        DeckPage.Neck => NeckWidget,
        _ => TheoryWidget,
    };

    private RadioButton NavFor(DeckPage p) => p switch
    {
        DeckPage.Key => NavKey,
        DeckPage.Shape => NavShape,
        DeckPage.Keyboard => NavKeyboard,
        DeckPage.Neck => NavNeck,
        _ => NavTheory,
    };

    /// <summary>Shows the current page of the deck and syncs the navigation buttons.</summary>
    private void UpdateDeck()
    {
        _syncingNav = true;
        foreach (var p in Enum.GetValues<DeckPage>())
        {
            var nav = NavFor(p);
            nav.IsVisible = _deck.Contains(p);
            nav.IsChecked = p == Page && _deck.Contains(p);
            if (_deck.Contains(p)) WidgetFor(p).IsVisible = p == Page;
        }
        _syncingNav = false;
    }

    private static void Show(Control c, int row, int column, int rowSpan = 1, int columnSpan = 1)
    {
        Place(c, row, column, rowSpan, columnSpan);
        c.IsVisible = true;
    }

    private static void Place(Control c, int row, int column, int rowSpan = 1, int columnSpan = 1)
    {
        Grid.SetRow(c, row);
        Grid.SetColumn(c, column);
        Grid.SetRowSpan(c, rowSpan);
        Grid.SetColumnSpan(c, columnSpan);
    }

    // ───────────────────────── inside the widgets ─────────────────────────

    /// <summary>Short and wide (side layout): the diagram goes left of its caption instead of below it.</summary>
    private void ArrangeShape(Size size)
    {
        bool wide = size.Width > size.Height * 1.25 && size.Height < 460;
        ShapeOne.ColumnDefinitions = new ColumnDefinitions(wide ? "*,Auto" : "*");
        if (wide)
        {
            Place(ShapeDiagram, 0, 0, 4);
            Place(ShapeTitle, 0, 1);
            Place(LabelSwitch, 1, 1);
            Place(ShapeTab, 2, 1);
            ShapeTab.HorizontalAlignment = HorizontalAlignment.Left;
            ShapeTab.VerticalAlignment = VerticalAlignment.Top;
        }
        else
        {
            Place(ShapeTitle, 0, 0);
            Place(LabelSwitch, 1, 0);
            Place(ShapeDiagram, 2, 0);
            Place(ShapeTab, 3, 0);
            ShapeTab.HorizontalAlignment = HorizontalAlignment.Center;
            ShapeTab.VerticalAlignment = VerticalAlignment.Center;
        }
    }

    private bool _keyboardNarrow;

    /// <summary>
    /// The staff sits beside the note list when there is room; in a narrow widget the two take turns
    /// (Score | Hands), each with the whole space, rather than both being squeezed.
    /// </summary>
    private void ArrangeKeyboard(Size size)
    {
        // the keys never take more than about a third of the widget, so the staff and the note list keep room
        MainKeyboard.MaxHeight = Math.Clamp(Math.Floor(size.Height * 0.3), 74, 170);
        _keyboardNarrow = size.Width < 640;
        KeyboardLabel.IsVisible = !_keyboardNarrow;
        KeyboardSwitch.IsVisible = _keyboardNarrow;
        PianoVoicingBox.MinWidth = _keyboardNarrow ? 0 : 200;
        PianoVoicingBox.HorizontalAlignment = _keyboardNarrow ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;
        PianoDetail.ColumnDefinitions = new ColumnDefinitions(_keyboardNarrow ? "*" : "Auto,*");
        Place(StaffView, 0, 0);
        Place(PianoRowsPanel, 0, _keyboardNarrow ? 0 : 1);
        StaffView.HorizontalAlignment = _keyboardNarrow ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        StaffView.MaxScale = _keyboardNarrow ? 1.5 : 1;   // alone in its tab, the staff may grow
        UpdateKeyboardDetail();
    }

    private void UpdateKeyboardDetail()
    {
        StaffView.IsVisible = !_keyboardNarrow || KbTabScore.IsChecked == true;
        PianoRowsPanel.IsVisible = !_keyboardNarrow || KbTabHands.IsChecked == true;
    }

    private void OnKeyboardTabChanged(object? sender, RoutedEventArgs e) => UpdateKeyboardDetail();

    /// <summary>
    /// Progression header: all actions in one row when wide; rarer actions in the "more" menu when medium;
    /// the toolbar on its own line under the title when narrow.
    /// </summary>
    private void ArrangeProgressionHeader(double width)
    {
        double chip = KeyChip.IsVisible ? 140 : 0;
        // the title row: label + ? + pager; the label gives way first
        ProgressionTitleRow.Children[0].MaxWidth = Math.Max(60, width - 28 - 150);
        int state = width >= 700 + chip ? 0 : width < 470 + chip ? 2 : 1;      // 0 wide, 1 medium, 2 narrow
        // translations change the widths: step down while the toolbar does not fit beside the title
        for (; ; state++)
        {
            bool wide = state == 0, narrow = state >= 2;
            ProgressionHeader.ColumnDefinitions = new ColumnDefinitions(narrow ? "*" : "*,Auto");
            Place(Toolbar, narrow ? 1 : 0, narrow ? 0 : 1);
            Toolbar.HorizontalAlignment = narrow ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            ToolbarExtra.IsVisible = wide;
            ReplaceButton.IsVisible = !narrow;
            MoreButton.IsVisible = !wide;
            AddLabel.IsVisible = state < 3 && !(narrow && width < 400);
            KeyChipText.MaxWidth = state < 4 ? 120 : 64;
            Toolbar.Measure(Size.Infinity);
            double room = narrow ? width - 34 : width - 34 - 200;
            if (Toolbar.DesiredSize.Width <= room || state >= 4) break;
        }
    }

    /// <summary>
    /// The chord tab holds two lists. When both fit, each gets what it needs; when not, the height is shared in
    /// proportion to their lengths (each keeps at least one row) and both page.
    /// </summary>
    private void SplitChordPage()
    {
        const double toneRow = 35;
        double avail = ChordPage.Bounds.Height - ToneHeader.Bounds.Height - Math.Max(28, LabHeader.Bounds.Height) - 3 * 6 - 6;
        if (avail <= 0 || _vm is null) return;
        // short screens: the lab rows drop their explanation line (it stays in the tooltip)
        bool tight = avail < toneRow + 54;
        ChordPage.Classes.Set("tight", tight);
        double addRow = tight ? 42 : 57;      // row + spacing
        // hand out whole rows, taking turns, so neither list leaves a gap at the bottom
        int toneCount = Math.Max(1, _vm.ToneRows.Count), addCount = Math.Max(1, _vm.Completions.Count);
        int t = 1, a = 1;
        bool grew = true;
        while (grew)
        {
            grew = false;
            if (t < toneCount && (t + 1) * toneRow + a * addRow <= avail) { t++; grew = true; }
            if (a < addCount && t * toneRow + (a + 1) * addRow <= avail) { a++; grew = true; }
        }
        ToneList.MaxHeight = t * toneRow + 1;
    }

    /// <summary>Wide and short (phone landscape): the circle on the left, its controls beside it.</summary>
    private void ArrangeCirclePage(Size size)
    {
        bool side = size.Width > size.Height * 1.5;
        if (side == CirclePage.ColumnDefinitions.Count > 1) return;
        var seg = CirclePage.Children[0];
        var info = CirclePage.Children[2];
        if (side)
        {
            CirclePage.ColumnDefinitions = new ColumnDefinitions("Auto,*");
            CirclePage.RowDefinitions = new RowDefinitions("Auto,*");
            CirclePage.ColumnSpacing = 12;
            Grid.SetColumn(Circle, 0); Grid.SetRow(Circle, 0); Grid.SetRowSpan(Circle, 2);
            Grid.SetColumn(seg, 1); Grid.SetRow(seg, 0);
            Grid.SetColumn(info, 1); Grid.SetRow(info, 1);
            Circle.VerticalAlignment = VerticalAlignment.Stretch;
        }
        else
        {
            CirclePage.ColumnDefinitions = new ColumnDefinitions("*");
            CirclePage.RowDefinitions = new RowDefinitions("Auto,*,Auto");
            Grid.SetColumn(Circle, 0); Grid.SetRow(Circle, 1); Grid.SetRowSpan(Circle, 1);
            Grid.SetColumn(seg, 0); Grid.SetRow(seg, 0);
            Grid.SetColumn(info, 0); Grid.SetRow(info, 2);
            Circle.VerticalAlignment = VerticalAlignment.Center;
        }
    }

    // ───────────────────────── events ─────────────────────────

    private void OnNavChanged(object? sender, RoutedEventArgs e)
    {
        if (_syncingNav || sender is not RadioButton { IsChecked: true, Tag: string tag }) return;
        if (Enum.TryParse<DeckPage>(tag, out var page)) ShowPage(page);
    }

    private void OnKeyChipClick(object? sender, RoutedEventArgs e) => ShowPage(DeckPage.Key);

    private void OnShapePicked(object? sender, RoutedEventArgs e) => ShapeTabOne.IsChecked = true;

    private void OnBarDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (_vm?.ReplaceChordCommand.CanExecute(null) == true) _vm.ReplaceChordCommand.Execute(null);
    }

    private void OnPianoVoicingClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: PianoVoicingItem item } && DataContext is MainViewModel vm)
            vm.SelectedPianoVoicing = item;
    }

    private void HideFlyouts()
    {
        foreach (var b in this.GetVisualDescendants().OfType<Button>())
            if (b.Flyout is { IsOpen: true } f) f.Hide();
    }
}
