using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Tonnetz.App.ViewModels;

namespace Tonnetz.App.Views;

public partial class SongEditorView : UserControl
{
    public SongEditorView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => ApplyLayout(e.NewSize);
    }

    private SongEditorViewModel? Vm => DataContext as SongEditorViewModel;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (!double.IsInfinity(availableSize.Width)) ApplyLayout(availableSize);
        return base.MeasureOverride(availableSize);
    }

    private void ApplyLayout(Size size)
    {
        bool compact = size.Width < 600;
        Classes.Set("narrow", compact);
        SectionHead.Width = compact ? 76 : 120;
        SongHeader.Padding = compact ? new Thickness(16, 10) : new Thickness(20, 12);
        SongBody.Margin = compact ? new Thickness(16, 10) : new Thickness(20, 12);
    }

    // leaving a bar's words: give them their space, so the sheet doesn't glue them to the next bar's words
    private void OnWordsDone(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: SongRow row }) row.Bar.Lyric = Services.SongText.EndBarWords(row.Bar.Lyric);
    }

    private async void OnCopy(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm || TopLevel.GetTopLevel(this)?.Clipboard is not { } clip) return;
        await clip.SetTextAsync(vm.CopyText());
    }

    private async void OnPaste(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm || TopLevel.GetTopLevel(this)?.Clipboard is not { } clip) return;
        vm.PasteText(await clip.TryGetTextAsync());
    }
}
