namespace Tonnetz.App;

/// What the About tab shows. Empty strings hide their line/button, so nothing points nowhere before it exists.
public static class AppInfo
{
    public const string Name = "Tootnote";
    public const string Version = "0.6.0";
    public const string Author = "Rafael Maquiné Lopes";
    public const string SourceUrl = "https://github.com/LeMaq/Tootnote";
    public const string NoticesUrl = SourceUrl + "/blob/main/THIRD-PARTY-NOTICES.md";
    /// The licence the code is published under (SPDX id).
    public const string License = "GPL-3.0-only";
    public const string CopyrightYears = "2026";
    /// Donation page (GitHub Sponsors, Ko-fi …). Empty until one exists: the Support button stays hidden.
    public const string SupportUrl = "";

    public const string Credits =
        "Avalonia · CommunityToolkit.Mvvm · MeltySynth · NAudio (MIT)\n" +
        "Inter · Space Grotesk · JetBrains Mono · Noto Music (OFL 1.1)\n" +
        "GeneralUser GS SoundFont by S. Christian Collins";

    public static bool HasLicense => License.Length > 0;
#if STORE_BUILD
    // store builds (Google Play) don't link to donations: Play only allows payments through its own billing
    public static bool HasSupport => false;
#else
    public static bool HasSupport => SupportUrl.Length > 0;
#endif
}
