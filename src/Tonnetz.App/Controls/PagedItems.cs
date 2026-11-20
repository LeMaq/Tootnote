using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace Tonnetz.App.Controls;

/// <summary>
/// A list that never scrolls. It shows as many whole items as fit in the space it is given and splits the rest
/// into pages; a <see cref="Pager"/> (‹ 1 / 3 ›) turns them. Pages keep their items in fixed places, so an item
/// is always found where it was last time (spatial memory), unlike a scroll position.
///
/// Layouts:
///  • <see cref="Orientation"/> Vertical, Columns ≤ 1: a stack of items of any height.
///  • Vertical with Columns &gt; 1: a grid of equal cells (columns shrink to respect <see cref="MinColumnWidth"/>).
///  • Horizontal: a row of equal-width items (<see cref="ItemWidth"/>), as many as fit across.
/// </summary>
public class PagedItems : ItemsControl
{
    public static readonly StyledProperty<int> PageProperty = AvaloniaProperty.Register<PagedItems, int>(nameof(Page));
    public static readonly StyledProperty<int> PageCountProperty = AvaloniaProperty.Register<PagedItems, int>(nameof(PageCount), 1);
    public static readonly StyledProperty<Orientation> OrientationProperty =
        AvaloniaProperty.Register<PagedItems, Orientation>(nameof(Orientation), Orientation.Vertical);
    public static readonly StyledProperty<int> ColumnsProperty = AvaloniaProperty.Register<PagedItems, int>(nameof(Columns), 1);
    public static readonly StyledProperty<double> MinColumnWidthProperty = AvaloniaProperty.Register<PagedItems, double>(nameof(MinColumnWidth));
    public static readonly StyledProperty<double> ItemWidthProperty = AvaloniaProperty.Register<PagedItems, double>(nameof(ItemWidth), double.NaN);
    public static readonly StyledProperty<double> SpacingProperty = AvaloniaProperty.Register<PagedItems, double>(nameof(Spacing), 8);
    public static readonly StyledProperty<int> FollowIndexProperty = AvaloniaProperty.Register<PagedItems, int>(nameof(FollowIndex), -1);

    /// <summary>Current page, 0-based.</summary>
    public int Page { get => GetValue(PageProperty); set => SetValue(PageProperty, value); }
    /// <summary>Number of pages for the current size (set by the layout).</summary>
    public int PageCount { get => GetValue(PageCountProperty); set => SetValue(PageCountProperty, value); }
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public int Columns { get => GetValue(ColumnsProperty); set => SetValue(ColumnsProperty, value); }
    public double MinColumnWidth { get => GetValue(MinColumnWidthProperty); set => SetValue(MinColumnWidthProperty, value); }
    public double ItemWidth { get => GetValue(ItemWidthProperty); set => SetValue(ItemWidthProperty, value); }
    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }
    /// <summary>When this index changes, the page that contains it is shown (e.g. the selected bar).</summary>
    public int FollowIndex { get => GetValue(FollowIndexProperty); set => SetValue(FollowIndexProperty, value); }

    internal bool FollowPending { get; set; } = true;

    protected override Type StyleKeyOverride => typeof(ItemsControl);

    static PagedItems()
    {
        ItemsPanelProperty.OverrideDefaultValue<PagedItems>(new FuncTemplate<Panel?>(() => new PagedPanel()));
    }

    public PagedItems()
    {
        ItemsView.CollectionChanged += OnItemsChanged;
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (FollowIndex >= 0) FollowPending = true;
        Relayout();
    }

    public void NextPage() { if (Page < PageCount - 1) Page++; }
    public void PreviousPage() { if (Page > 0) Page--; }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ItemsSourceProperty)
        {
            SetCurrentValue(PageProperty, 0);
            if (FollowIndex >= 0) FollowPending = true;
            Relayout();
        }
        else if (change.Property == FollowIndexProperty)
        {
            FollowPending = true;
            Relayout();
        }
        else if (change.Property == PageProperty || change.Property == OrientationProperty || change.Property == ColumnsProperty
                 || change.Property == MinColumnWidthProperty || change.Property == ItemWidthProperty || change.Property == SpacingProperty)
        {
            Relayout();
        }
    }

    private void Relayout()
    {
        ItemsPanelRoot?.InvalidateMeasure();
        ItemsPanelRoot?.InvalidateArrange();
    }
}

/// <summary>
/// The panel behind <see cref="PagedItems"/>. Items on the current page are arranged inside the panel; items on
/// other pages are arranged one panel-width further along per page and clipped away (like content outside a
/// scroll viewport, but turned a whole page at a time).
/// </summary>
public sealed class PagedPanel : Panel
{
    public const double PageGap = 64;
    private PagedItems? _owner;

    public PagedPanel() { ClipToBounds = true; }

    private PagedItems? Owner => _owner ??= this.FindAncestorOfType<PagedItems>();

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _owner = null;
    }

    private record struct Plan(Rect[] Slots, int[] PageOf, int Pages);

    protected override Size MeasureOverride(Size availableSize)
    {
        var o = Owner;
        double sp = o?.Spacing ?? 8;
        var kids = Children;
        if (kids.Count == 0) return default;

        if (o?.Orientation == Orientation.Horizontal)
        {
            double h = availableSize.Height;
            double fixedW = o.ItemWidth;
            double maxW = 0, maxH = 0;
            foreach (var c in kids)
            {
                c.Measure(new Size(double.IsNaN(fixedW) ? double.PositiveInfinity : fixedW, h));
                maxW = Math.Max(maxW, c.DesiredSize.Width);
                maxH = Math.Max(maxH, c.DesiredSize.Height);
            }
            double w = double.IsInfinity(availableSize.Width) ? kids.Count * (maxW + sp) - sp : availableSize.Width;
            return new Size(w, Math.Min(maxH, h));
        }

        double width = availableSize.Width;
        int cols = Cols(o, width, sp);
        double cellW = double.IsInfinity(width) ? double.PositiveInfinity : Math.Max(0, Math.Floor((width - (cols - 1) * sp) / cols));
        double maxItemW = 0, total = 0, rowMax = 0;
        foreach (var c in kids)
        {
            c.Measure(new Size(cellW, double.PositiveInfinity));
            maxItemW = Math.Max(maxItemW, c.DesiredSize.Width);
            rowMax = Math.Max(rowMax, c.DesiredSize.Height);
            if (cols == 1) total += c.DesiredSize.Height + sp;
        }
        if (cols > 1) total = Math.Ceiling(kids.Count / (double)cols) * (rowMax + sp);
        total = Math.Max(0, total - sp);
        double dw = double.IsInfinity(width) ? maxItemW * cols + (cols - 1) * sp : width;
        double dh = double.IsInfinity(availableSize.Height) ? total : Math.Min(total, availableSize.Height);
        return new Size(dw, dh);
    }

    private static int Cols(PagedItems? o, double width, double sp)
    {
        int cols = Math.Max(1, o?.Columns ?? 1);
        double min = o?.MinColumnWidth ?? 0;
        if (min > 0 && !double.IsInfinity(width))
            while (cols > 1 && (width - (cols - 1) * sp) / cols < min) cols--;
        return cols;
    }

    private Plan MakePlan(Size size)
    {
        var o = Owner;
        double sp = o?.Spacing ?? 8;
        var kids = Children;
        int n = kids.Count;
        var slots = new Rect[n];
        var pageOf = new int[n];
        if (n == 0) return new Plan(slots, pageOf, 1);

        if (o?.Orientation == Orientation.Horizontal)
        {
            double itemW = double.IsNaN(o.ItemWidth) ? kids.Max(c => c.DesiredSize.Width) : o.ItemWidth;
            int per = Math.Max(1, (int)Math.Floor((size.Width + sp) / (itemW + sp)));
            for (int i = 0; i < n; i++)
            {
                pageOf[i] = i / per;
                slots[i] = new Rect((i % per) * (itemW + sp), 0, itemW, size.Height);
            }
            return new Plan(slots, pageOf, (n + per - 1) / per);
        }

        int cols = Cols(o, size.Width, sp);
        if (cols > 1)
        {
            double cellW = Math.Floor((size.Width - (cols - 1) * sp) / cols);
            double rowH = kids.Max(c => c.DesiredSize.Height);
            int rows = Math.Max(1, (int)Math.Floor((size.Height + sp) / (rowH + sp)));
            int per = rows * cols;
            for (int i = 0; i < n; i++)
            {
                int k = i % per;
                pageOf[i] = i / per;
                slots[i] = new Rect((k % cols) * (cellW + sp), (k / cols) * (rowH + sp), cellW, rowH);
            }
            return new Plan(slots, pageOf, (n + per - 1) / per);
        }

        // a stack of items of different heights, filled greedily
        int page = 0;
        double y = 0;
        for (int i = 0; i < n; i++)
        {
            double h = kids[i].DesiredSize.Height;
            if (y > 0 && y + h > size.Height + 0.5) { page++; y = 0; }
            pageOf[i] = page;
            slots[i] = new Rect(0, y, size.Width, h);
            y += h + sp;
        }
        return new Plan(slots, pageOf, page + 1);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var o = Owner;
        var plan = MakePlan(finalSize);
        int page = o?.Page ?? 0;

        if (o is not null)
        {
            if (o.FollowPending && o.FollowIndex >= 0 && o.FollowIndex < plan.PageOf.Length)
                page = plan.PageOf[o.FollowIndex];
            o.FollowPending = false;
            page = Math.Clamp(page, 0, plan.Pages - 1);
            if (o.PageCount != plan.Pages) o.SetCurrentValue(PagedItems.PageCountProperty, plan.Pages);
            if (o.Page != page) o.SetCurrentValue(PagedItems.PageProperty, page);
        }

        for (int i = 0; i < Children.Count; i++)
        {
            var r = plan.Slots[i];
            double shift = (plan.PageOf[i] - page) * (finalSize.Width + PageGap);
            Children[i].Arrange(r.Translate(new Vector(shift, 0)));
        }
        return finalSize;
    }
}
