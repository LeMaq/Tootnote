using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tonnetz.App.Localization;
using Tonnetz.App.Services;
using Tonnetz.Theory;

namespace Tonnetz.App.ViewModels;

/// <summary>One saved progression in the list.</summary>
public sealed partial class LibraryItem : ObservableObject
{
    private readonly LibraryViewModel _owner;

    public LibraryItem(LibraryViewModel owner, ProgressionFile file, bool isOpen)
    {
        _owner = owner;
        Name = file.Name;
        IsOpen = isOpen;
        var symbols = file.Bars.Select(b => Chord.TryParse(b.Symbol, out var c) && c is not null ? c.Symbol : b.Symbol).ToList();
        Preview = string.Join("  ", symbols.Take(8)) + (symbols.Count > 8 ? "  …" : "");
        Details = L.F("{0} bars · {1}", file.Bars.Count, file.Saved.ToLocalTime().ToString("d MMM yyyy"));
    }

    public string Name { get; }
    public string Preview { get; }
    public string Details { get; }
    public bool IsOpen { get; }

    /// <summary>Delete asks once: the first tap turns the button into "Delete?".</summary>
    [ObservableProperty] public partial bool ConfirmDelete { get; set; }

    [RelayCommand] private void Open() => _owner.Open(this);

    [RelayCommand]
    private void Delete()
    {
        if (!ConfirmDelete) { _owner.ClearConfirms(); ConfirmDelete = true; return; }
        _owner.Delete(this);
    }
}

/// <summary>
/// "My progressions": save the open one under a name, open or delete saved ones, start a new one, and move a
/// progression in and out as text (copy, paste, share). A fixed-size dialog; the list is paged.
/// </summary>
public sealed partial class LibraryViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public LibraryViewModel(MainViewModel main)
    {
        _main = main;
        Name = main.CurrentName ?? SuggestName();
        Reload();
    }

    public ObservableCollection<LibraryItem> Items { get; } = new();
    public bool IsEmpty => Items.Count == 0;
    public bool CanShare => SharePlatform.ShareText is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Name { get; set; } = "";

    [ObservableProperty] public partial string Status { get; set; } = "";

    /// <summary>Saving under the name of another saved progression replaces it: say so on the button.</summary>
    public string SaveLabel => _main.Library.Get(Name.Trim()) is not null && !string.Equals(Name.Trim(), _main.CurrentName, StringComparison.OrdinalIgnoreCase)
        ? L.T("Replace") : L.T("Save");

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(SaveLabel));

    private string SuggestName()
    {
        var taken = _main.Library.All().Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; ; i++)
        {
            string n = L.F("Progression {0}", i);
            if (!taken.Contains(n)) return n;
        }
    }

    private void Reload()
    {
        Items.Clear();
        foreach (var f in _main.Library.All())
            Items.Add(new LibraryItem(this, f, string.Equals(f.Name, _main.CurrentName, StringComparison.OrdinalIgnoreCase)));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(SaveLabel));
    }

    private bool CanSave() => Name.Trim().Length > 0;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        _main.SaveToLibrary(Name);
        Status = L.F("Saved “{0}”.", Name.Trim());
        Reload();
    }

    [RelayCommand]
    private void New()
    {
        _main.NewProgression();
        _main.CloseOverlayCommand.Execute(null);
    }

    public void Open(LibraryItem item)
    {
        if (_main.OpenFromLibrary(item.Name)) _main.CloseOverlayCommand.Execute(null);
        else Status = L.F("Couldn’t open “{0}”.", item.Name);
    }

    public void Delete(LibraryItem item)
    {
        _main.DeleteFromLibrary(item.Name);
        Status = L.F("Deleted “{0}”.", item.Name);
        Reload();
    }

    public void ClearConfirms() { foreach (var i in Items) i.ConfirmDelete = false; }

    /// <summary>The text to put on the clipboard (the view does the copying).</summary>
    public string CopyText()
    {
        Status = L.T("Copied as text: paste it in a message or a document.");
        return _main.ChartText();
    }

    /// <summary>Text from the clipboard (the view reads it).</summary>
    public void PasteText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) { Status = L.T("The clipboard has no text."); return; }
        if (_main.ImportChart(text, out var note) && note is null) _main.CloseOverlayCommand.Execute(null);
        else Status = note ?? "";
    }

    [RelayCommand]
    private void Share() => SharePlatform.ShareText?.Invoke(_main.CurrentName ?? AppInfo.Name, _main.ChartText());

    [RelayCommand] private void Close() => _main.CloseOverlayCommand.Execute(null);
}
