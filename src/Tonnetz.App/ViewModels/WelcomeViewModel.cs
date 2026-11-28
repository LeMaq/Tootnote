using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tonnetz.App.Learn;
using Tonnetz.App.Localization;

namespace Tonnetz.App.ViewModels;

/// <summary>First launch: Toot says hi, you pick a language and a level, then a test, a tour, or straight in.</summary>
public sealed partial class WelcomeViewModel : ObservableObject
{
    public WelcomeViewModel(MainViewModel main) { Main = main; }

    public MainViewModel Main { get; }

    [RelayCommand] private void Pick(string? level)
    {
        if (Enum.TryParse<Level>(level, out var lv)) Main.ApplyLevel(lv);
    }

    [RelayCommand] private void Test() { Main.FinishWelcome(); Main.StartQuiz(null); }
    [RelayCommand] private void Tour() { Main.FinishWelcome(); Main.StartTourCommand.Execute(null); }
    [RelayCommand] private void Start() { Main.FinishWelcome(); Main.CloseOverlayCommand.Execute(null); }
}
