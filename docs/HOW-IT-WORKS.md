# How Tootnote works

The long version: why it was rebuilt, how the engine decides things, how the layout and the sound are tested.
Back to the [README](../README.md).

## About the project

The successor to **Improv Masters**, built as a real app for Windows, Android, Linux and macOS.

**The name** is Toot (the mascot: a note with arms, seen from the side) + note. The theory engine inside is still
called *Tonnetz*, after Euler's 1739 "tone network", the lattice in which every note sits next to its fifths and
thirds. It's the map of how harmony actually connects, and the app is built on the same idea:
**everything is computed from intervals, nothing is typed in by hand.**

Free and open source: **GPL-3.0** ([LICENSE](../LICENSE)) · © 2026 Rafael Maquiné Lopes ·
[Contributing](../CONTRIBUTING.md) · [Security](../SECURITY.md) · [Privacy](../PRIVACY.md)

## Why the rewrite

The old app wasn't wrong about theory. tonal.js spelled its chords correctly. It failed on **content**:

| Old app | Tootnote |
|---|---|
| 14 chords in a seed file | 70 chord formulas × any root, plus a parser that composes anything else (`C7♭9♯11♭13`) |
| Guitar shapes typed in by hand, only for those 14 | Shapes **searched on the fretboard** for any chord on any tuning |
| 7 diatonic modes | 51 scale types: all modes of major, melodic minor, harmonic minor, harmonic major, double harmonic; symmetric, pentatonic, blues, bebop |
| Standard tuning only | 15 presets + any custom tuning (incl. re-entrant ukulele) |
| No tests on content | 548 tests, including exhaustive ones (below) |

## Status: 0.7.0 — drums under the chords, songs with words and sections, a play-along lyric sheet, ChordPro in and out

```
src/Tonnetz.Theory/        the engine (no UI, no dependencies)
src/Tonnetz.App/           the Avalonia 12 UI: views, view models, custom-drawn controls (shared with Android later)
  Audio/                   SoundEngine (MeltySynth + sample-accurate scheduler), Arranger, SoundService, MIDI file writer
  Assets/Sounds/           GeneralUser GS 2.0.3 SoundFont (S. Christian Collins, free licence: see its LICENSE file)
  Controls/                ChordDiagram, PianoKeyboard, GrandStaff, NeckMap, CircleOfFifths, PlayLane + PlayTimeline,
                           PagedItems + Pager, EvenGrid, StrokeIcon, Logo
  ViewModels/              MainViewModel (workstation), ChordPickerViewModel, IdentifyViewModel
  Views/                   MainView, PlayAlongView, ChordPickerView, IdentifyView, SoundSettingsView, MainWindow
src/Tonnetz.Desktop/       Windows, Linux and macOS host (Tootnote.exe / Tootnote)
src/Tonnetz.Android/       Android host (Tootnote.apk) — not in Tonnetz.slnx, so the solution builds without the Android workload
src/Tonnetz.Cli/           command-line tool
tests/Tonnetz.Theory.Tests 329 engine tests (incl. chord lab, approach chords, mode change)
tests/Tonnetz.App.Tests    217 tests: the layout audit (every dialog, level, lens, tour step and language), behaviour, sound
```

### Build it: double-click

| Script | Makes | Notes |
|---|---|---|
| `build-exe.bat` | `publish\Tootnote.exe` (~84 MB, 32 MB of it the SoundFont) | one self-contained file, runs on any 64-bit Windows 10/11 |
| `build-apk.bat` | `publish\Tootnote.apk` (~52 MB, same) | arm64 phones/tablets, Android 6+ |
| `build-all.bat` | both | prints ok/failed for each |
| `build-linux-mac.sh` | `publish/Tootnote-<v>-linux-x64.tar.gz`, `…-macos-arm64.zip`, `…-macos-x64.zip` | on Linux, macOS or WSL; the macOS apps are ad-hoc signed only (see below) |
| `publish-release.bat` | the GitHub release `v<version>` from `publish\release-<version>\` | checks every file against `SHA256SUMS.txt` first; installs the GitHub CLI and asks you to sign in the first time |

Releases are built locally and published with `publish-release.bat`. `.github/workflows/release.yml` is the cloud
alternative, started by hand (Actions › release › Run workflow, on a version tag): tests, all platforms, a signed APK
plus a Google Play bundle without the donation link, SHA-256 checksums, as a draft release.

What the scripts take care of:

- **.NET 10 SDK** missing → offers to install it with winget (`tools\ensure-dotnet.cmd`).
- **Android workload** missing → `dotnet workload install android` (asks for admin rights only if it needs them).
- **Java + Android SDK**: uses what the PC already has (`JAVA_HOME`, `%USERPROFILE%\.jdks`, Microsoft/Adoptium/Corretto
  JDKs, Android Studio's SDK in `%LOCALAPPDATA%\Android\Sdk`). Java must be 17–21. If anything is missing, the .NET
  `InstallAndroidDependencies` target downloads Java 17 and the SDK parts into `%LOCALAPPDATA%\Tonnetz\toolchain`.
- **Signing**: the first APK build creates `signing\tonnetz.keystore` + `signing\password.txt` (git-ignored).
  Every later build is signed with the same key, which is what lets a new APK install *over* the old one. **Back up
  the `signing` folder**: lose it and the phone will only accept a new build after uninstalling the app (and its saved
  session).
- **Version code** = minutes since 2026-01-01, so each build is newer than the last.
- If a phone is plugged in with USB debugging on, `build-apk.bat` offers to install the APK with adb.

### Run from source

```powershell
dotnet run --project src/Tonnetz.Desktop
```

The session (progression, instrument, tuning, key) is saved to `%APPDATA%\Tootnote\session.json` (an older `%APPDATA%\Tonnetz` folder is moved there on first start).

### The screen: a fixed frame of widgets, never a scrolling page

The main screen is exactly the size of the window and **never scrolls**. Each widget (Key, Progression, Shape,
Piano + score, Fretboard, Theory) has a fixed place. Anything that doesn't fit is **paged** (‹ 1 / 3 ›) or **one tap
away** (tabs, a navigation rail or bottom bar, "Why this key", the ⋯ menu). There are five layouts, chosen from the
window's width *and* height: workstation, portrait tablet, stacked, side (phone on its side) and phone. On Windows the
top bar is also the title bar. The research behind it (Few, NN/g, Scarr/Cockburn/Gutwin on spatial memory,
Shneiderman, Material's size classes) and the exact rules are in **[docs/UX.md](UX.md)**.

| Desktop 1440 × 960 | Phone 390 × 844 | Phone on its side 915 × 412 |
|---|---|---|
| ![](screenshots/desktop-guitar.png) | ![](screenshots/phone-theory.png) | ![](screenshots/phone-landscape.png) |

### What it does
- **My progressions** (folder icon on the progression): save the open progression under a name, open, delete
  (asks once), start a new one. **As text**: copy it as a chord chart (`| Dm7 G7 | Cmaj7:8 |`, key and tempo on top),
  paste one from anywhere (also a plain `C Am F G`), or share it (Android share sheet). The header shows the name,
  with • when it changed since saving.
- **MIDI keyboard** (Sound › Keyboard): USB keyboards on Windows, Android and Linux connect by themselves; what you
  play sounds through the app (piano sound, sustain pedal; switch off for keyboards with speakers) and is named live
  (`C3 G3 E4 B4 D5 → Cmaj9`). In *Identify*, playing a chord replaces the keys (moved by octaves into its range).
- **Tuning editor and capo** (the sliders button by the tuning): change any string by semitones (it plays, with its
  Hz), add a low or high string (3–8), name it; your tunings join the list for guitar or bass. Capo 0–12: shapes, the
  neck and playback are shown from the capo, so capo 2 shows a D chord as the C shape.
- **Progression**: cards with each chord's mini-diagram, Roman numeral and function colour. Replace, insert, duplicate,
  move, delete, change length (4 → 2 → 1 → 8 beats) and transpose the whole progression.
- **Key**: detected live from the progression (with %, reasons, alternatives and modulations), or set by hand.
  It shows the key signature, the parent scale, and the note(s) that make the mode what it is (Lydian → ♯4).
- **Guitar / bass**: every shape for the chord on any tuning (`1 / 24`), labelled by degree, note or finger,
  and a paged grid of all of them ("All 24"); the key's notes on the neck, with the characteristic note marked.
- **Piano**: 15+ voicings (close, inversions, drop 2/3, shells, rootless A/B, spread) on a keyboard and a grand staff.
- **Theory panel** (Chord · Scales · Next · Circle):
  - **Chord lab** — every named chord *one note away*: **Add** a note, **Drop** one, or **Move** one by a semitone
    (C → Cm, Csus4, Caug, C♯°…). Moves between major and minor triads are labelled with their neo-Riemannian name —
    **P** (parallel, C ↔ Cm), **L** (leading-tone, C ↔ Em), **R** (relative, C ↔ Am) — the moves the Tonnetz is built
    from. Tap a row to hear *your* voicing, then the same voicing with only that note changed; ✓ puts it in the bar.
  - Scales to play over the chord, with tensions and avoid notes.
  - **Next › After**: what could follow (click to insert). **Next › Into X**: what leads into the *next* bar — its own
    dominant, ii–V, diminished from below, tritone sub, backdoor ♭VII7, minor plagal iv, minor V7♭9, chromatic slide,
    V7sus4 — each says which notes move where. Tap to hear *this bar → approach → next bar*; + inserts it.
  - **Circle of fifths**: majors outside, relative minors in the middle, diminished inside; the key's seven chords form
    one wedge coloured by function, the progression is drawn as a numbered path, and the overlays show each chord's
    secondary dominant (*V of*) or the chords borrowed from the parallel key. Tap a cell to hear it, then replace or add.
- **Chord picker**: roots on the circle of fifths, 70 chord types in 5 families, slash bass, or type any symbol.
- **Identify notes**: tap keys or type notes → every reading with confidence, inversion, and "add one note".
- **Sound** (see below): the progression with tempo, loop, click and drums; every chord, shape, note and scale can be heard.
- **Change the mode** (Key panel › Mode): *same home note* rebuilds every chord on its degree with the new mode's
  notes (F Lydian → F Ionian: G/F → Gm/F, Em7 → Em7♭5); *same notes* keeps the chords and moves home (C Ionian →
  A Aeolian). The home note is asked first, because F Lydian and C Ionian are the same seven notes. Secondary
  dominants follow their target; extensions that would clash (a ♭9 over a chord tone) are flagged or left out.
  ▶ Before / ▶ After to compare.
- **Learning** — one concept map (17 concepts with prerequisites) drives everything:
  - **? badges** (the *Learn* lens): open a card — *what it is*, *the math behind it* (ratios, cents, Hz),
    *where it lives in Tootnote*, *Try it* (jumps there), and links to what comes before / after.
  - **Levels**: Beginner / Player / Theory nerd are presets for the same switches (note names vs degrees,
    Roman numerals, which theory tabs, P/L/R tags, the lens); every switch can still be changed in *View*.
    *View* also hides/shows the Key and Theory panels (the frame re-lays itself out, still without scrolling).
  - **Knowledge test** (optional): 12 adaptive questions built from the theory engine — theory, ear (intervals,
    triads, sevenths, modes, played by the synth) and instrument — starting at Player level and moving up/down.
    Results per concept, a suggested level, and *Learn next* (first unmastered concept whose prerequisites you
    have). Practise any concept from its card. Kept on this device only.
  - **Toot**, the mascot (Rafa's character), always drawn in profile — the note / upside-down-comma silhouette — in five moods; first-run welcome (language, level,
    test / tour / start) and a 6-stop coach-mark tour, replayable from *View › Learn*.
- **Languages**: English, Português (PT and BR), Español, Français, Deutsch, Italiano, Українська, Русский, 日本語,
  中文 — switch any time in *View*. Everything the app writes is translated; names produced by the theory engine
  (chord-quality names, scale names, key-detection reasons) are still English, and note names are letters
  (C D E …; no Do Ré Mi / German H yet).
- **Play along**: pressing Play opens a full-screen lane — the chord being played is big, the next one is already drawn
  in full beside it (below it on a phone), and the one after peeks in. In the last beat of each bar the next card glides
  into place, so the change is visible before it happens. Beat dots / "→ G7 in 2", a timeline of the whole progression
  and tempo ± stay on screen; **Edit** goes back to the widgets while it keeps playing.

### Sound

| | |
|---|---|
| Synth | [MeltySynth](https://github.com/sinshu/meltysynth) (MIT, pure C#): the same code renders on Windows and Android |
| Sounds | GeneralUser GS 2.0.3 bundled (261 GM/GS presets); **Load .sf2…** uses your own SoundFont (copied to the app's folder) |
| Windows | WASAPI shared mode at the device's mix rate (no resampling), MMCSS "Pro Audio", IAudioClient3 low-latency when available, else 20 ms |
| Android | `AudioTrack` float stereo at the device's native rate, low-latency mode (Android 8+), urgent-audio thread; output closes when the app is in the background |
| Timing | the engine splits each buffer at event times, so an event at beat *b* fires at sample round(*b* · 60 / BPM · rate); the synth starts the voice at its next 64-sample block, so a note sounds at most 1.3 ms late at 48 kHz (measured) |
| Linux / macOS | SDL2 (PipeWire / PulseAudio / ALSA, CoreAudio), float stereo at 48 kHz, 2048 frames (43 ms) queued |
| Level | GeneralUser GS through MeltySynth peaks at −17.9 dBFS for a piano triad at full volume, ~20 dB under normal music (too quiet on phones). The output adds **+18 dB** and a **peak limiter** (ceiling −1 dBFS, instant attack, 120 ms release, stereo-linked): a triad at the default 80 % now peaks between −6 and −1 dBFS, and 20 notes struck at once never pass −1 dBFS |
| Tuning | 12-TET; another reference pitch would be applied with 14-bit pitch bend (0.0244 cent steps) |

What plays: **Play** in the top bar plays the progression from bar 1 (each bar's chosen shape/voicing, its length in
beats) and lights up the bar being played; the strip pages along. The speaker button holds tempo (30–240 BPM), the
**rhythm** — *Hold* (one chord per bar, the default), *Beats*, *Strum* (D · D U · U D U, up-strokes on the top strings),
*Pick up*, *Pick up-down* (each note rings until it is picked again), *Bass + chord* — strum spacing (ms), volume, loop, metronome click, "play chords when I select them", the instrument
sounds, the SoundFont and **Export the progression as MIDI** (format 1, 480 ticks per quarter, same notes as playback).
Tapping a bar, a shape, a piano voicing, a key on the keyboard, a dot on the fretboard or a key in Identify plays it;
▶ on a scale plays it up and down over the chord. The shape or voicing chosen for a bar is remembered with that bar.

The tests measure the output: the pitch of rendered notes is within ±0.5 % of 12-TET (autocorrelation), notes sound
within one 64-sample synth block of their sample, bars are reported at exactly 0 / 96 000 / 144 000 samples at 120 BPM and 48 kHz, loops restart
seamlessly, Stop leaves silence, and the MIDI file has the right header, tempo (666 667 µs at 90 BPM) and notes.
Every rhythm keeps its notes inside the bar and never re-strikes a key that is still sounding.

**Songs: words and sections.** Each bar can carry the words sung over it, the name of a section that starts there
(Verse, Chorus …) and a "new line" mark; that is the whole song model, so everything that works on bars (key finding,
playback, the library, transposing) keeps working. Words are stored exactly as written, spaces included, so a word split by
a chord change ("be[Am7]gins") joins up again; words typed into a bar in the editor get a closing space when you leave the field
(unless they end in "-"), so neighbouring bars don't run together; a line break inside a bar's words is a line that starts in that bar (a
pick-up sung before the next chord). **Words and sections** (the ♪ button next to the library) edits them bar by bar and
reads songs from the clipboard: **ChordPro** (`[Am]words`, `{c: Chorus}`, `{start_of_verse}`, `{title}`, `{tempo}`) or the
**chords-over-lyrics** sheets of chord sites (a line of chords, the words under it; each chord takes the words from its
column on; `[Verse 1]` / `Chorus:` headings become sections). Pasting a song in the library does the same. It copies the
song out as ChordPro; bar lengths other than 4 beats go in an `{x_tootnote_beats: …}` line that other apps ignore, so a
round trip keeps them. On the bar tiles the section name replaces the function letter (the colour band stays) and the
words show under the shape. **Play** opens a song on its **sheet**: chords over the words, the line being sung a third
of the way down, its bar lit with a bar underneath that fills as the bar goes by; lines already sung fade. A chord never starts before the one before it has ended (plus a gap): if the words under it are short, the next chord and its word move right, as on a printed chord sheet. On screens at
least 760 × 560 the shapes of the chord now and the next one stand beside it. The drums fill into each new section and
crash on its first bar. Tests check both text formats in and out, pick-ups and split words, the save / library round
trip, the "changed since saving" mark, the sheet's rows and wrapping, and the layout in every language.

**Drums.** The drum button (top bar, and on the play-along stage) puts a drum pattern under the progression, on the
General MIDI percussion channel (10) with the SoundFont's GS kits as programs: Standard 0, Room 8, Power 16,
Electronic 24, 808/909 25, Jazz 32, Brushes 40. Twelve styles (Rock, Pop, Funk, Disco, Half-time, Hip-hop, Shuffle, Swing,
Bossa, Reggae, Ballad, Waltz) are step patterns, four steps a beat, repeated or cut to each bar's length. Intensity
changes the pattern, not only the level: *Soft* drops ghost notes, plays hats on eighths and the side stick instead of the
snare; *Busy* plays sixteenth hats and opens the hat on the "and" of 4. **Swing** puts the off-beat eighth at 50 % (straight)
… 75 % of the beat (each style starts at its own feel: 66 % for Shuffle and Swing, about 2/3, the triplet). A **fill** (sixteenths from the
snare down the toms, getting louder; two beats when busy, eighths when soft) ends the progression, so it leads back
into bar 1 when looping, and optionally every 4 bars; a crash marks bar 1 and the bar after each fill. **Count-in**: one
bar of sticks plays once before bar 1; loops never repeat it (the engine starts the sequence when the count-in ends).
The drum level is the channel volume (CC 7); the default 65 % puts the drums 0–2 dB RMS under the chords (measured,
built-in SoundFont). The play-along time line shows every hit in a lane under the bars. The tests check the exact beat
of every groove note, the swing positions, where fills and crashes go, that the count-in lasts exactly 4 beats in
samples, that every kit sounds and differs from Standard, and that the MIDI export carries the drums on channel 10.

**Keeping the screen in time with the sound.** The engine publishes where the running sequence is (samples rendered
since it started); the screen subtracts the output's buffering (WASAPI's reported latency, or the AudioTrack buffer)
to get the beat being *heard*. Because the audio clock only moves once per buffer (5–20 ms), the play-along view runs
its own clock at the tempo and is nudged 12 % of the way to the audio each frame (a jump of > 0.3 beat snaps), so the
cards move smoothly at the display's frame rate without drifting.

### No overlaps, no scrolling: the layout audit

`tests/Tonnetz.App.Tests/LayoutAudit.cs` renders the real window off-screen with Skia, using the real fonts, and walks
every element. It fails when there is a **scroll viewer** in our markup, when two sibling elements overlap, when an
element sticks out of its parent (including a list item that doesn't fit on its page), or when text is cut off without
an ellipsis (it measures the text in its font). It runs at 10 sizes: 1920×1080, 1440×960, 1366×768, 1280×800 and
1024×700, 800×1280 (portrait tablet), 915×412 (phone on its side), and 412×915, 390×844 and 360×780 (phones). For
each size it opens **every page of every navigation, every tab and the all-shapes grid**, for guitar, bass and piano
mode. It also covers the chord picker (including the 31 dominant types and the error state), identify (including a
7-note chord), and a worst-case session: 20 bars, symbols like `C7♭9♯11♭13`, slash chords, a modulation, and a
manually chosen B♭ Locrian 𝄫7. The latest run checked 273 screens, all clean. A further test checks that every widget gets at least the
height it asks for from the frame. Screenshots: set `TONNETZ_SCREENSHOTS=<folder>` before `dotnet test`.

What the audit caught (all fixed): `UniformGrid` rounding cells up and overflowing by 1–2 px (replaced by
`EvenGrid`, which places cell edges on whole pixels); diagrams rounding their size up past their box; a chip 1 px too
short for the music font's 𝄫; and a crash when switching Bass → Piano (the tuning box reported "no selection" while
its list was swapped). Looking at the renders caught the rest: fret labels touching dots, and two scale-advice errors
in the engine (a ♯2 counted as a minor 3rd; a major-blues scale offered over a minor chord).

## Phase 1: the theory engine

### Run it

Requires the .NET 10 SDK.

```powershell
dotnet test                                         # all tests (~30 s)
dotnet run --project src/Tonnetz.Cli -- identify G C E
dotnet run --project src/Tonnetz.Cli -- analyze F G Am F
dotnet run --project src/Tonnetz.Cli -- chord Cm9 "Drop D"
dotnet run --project src/Tonnetz.Cli -- scale F Lydian
dotnet run --project src/Tonnetz.Cli -- complete C E Bb
dotnet run --project src/Tonnetz.Cli -- next C Ionian Dm7
```

## How the engine decides things

**Spelling.** A note is a letter plus an accidental, and an interval has a diatonic size *and* a semitone size.
That's why C + m3 = E♭ (not D♯) and A4 ≠ d5 even though both are 6 semitones.
Double sharps/flats are simplified for reading (F♯7♯9 shows A, not G𝄪), except the 𝄫7 of a dim7.

**Chord identification (notes → name).** For each possible root, the notes are rotated into a 12-bit set and tested
as a subset of every chord formula. The only notes allowed to be missing are the ones jazz practice omits
(natural 5th; 9th under an 11th/13th; 11th under a 13th). The score favours root in the bass, fewer omissions and
common names. Slash chords and rootless voicings are scored lower, but they are still listed.
`G C E` → **C/G, 2nd inversion**. `C E G A` → **C6**, with **Am7/C** listed as the other valid reading.

**Completions.** The same subset test run the other way: which chords contain your notes plus 1–2 more.
`C E B♭` → add D → C9, add D♭ → C7♭9, add A → C13 …

**Key and mode from a progression.**
1. *Where are the keys?* Dynamic programming over 48 parent collections (4 parent scales × 12 roots). Each chord
   costs 1 per note outside the collection; an applied dominant resolving into the key costs less; switching
   collection costs 2.5. This finds the modulations.
2. *Which note is home?* Inside a region, each degree is a candidate tonic. The evidence is the first and last chord
   (in a repeating vamp the first chord counts more), time spent on that root, and cadences into it (V7→I, IV→I,
   ♭VII→I, II→I Lydian, ♭II→I Phrygian, each checked for chord quality). The answer comes **ranked, with percentages
   and the reasons**. When two readings are close, the region is flagged **ambiguous** instead of pretending there's
   one answer.
3. *Per chord:* Roman numeral, function (T/PD/D), role (diatonic / secondary dominant / tritone sub / passing
   diminished / borrowed / modal interchange) and the best chord-scales.

`F G Am F` → **F Lydian 98%: no sharps or flats, mode 4 of C Ionian**. `Dm7 Em7` vamp → D Dorian.
`Cmaj7 A7 Dm7 G7` → A7 = V7/ii, play A Phrygian dominant.

**Guitar/bass shapes.** For every 4-fret window, each string can be muted, open, or fretted on a chord tone.
A candidate must contain the required tones and have the right bass note. It must also be fingerable: ≤ 4 fingers
(the barre is detected and used when it saves fingers), at most one muted string inside the shape, and the stretch
must fit. Candidates are ranked by stretch, finger count, inner mutes, position and fullness, and the results are
spread across the neck. If a chord can't be played complete, the requirement is relaxed step by step:
Full → Essential (root, 3rd, 7th + the two most characteristic tensions) → Shell → Rootless.

**Measured (840 chords = 70 types × 12 roots, per tuning):**

| Tuning | Full voicing | Rest |
|---|---|---|
| Guitar standard | 98.6% | 1.4% essential (7-note chords like m13, 7alt) |
| 7-string | 100% | — |
| Bass 4-string / ukulele | ~64–66% | shells (4 strings can't hold 5+ notes) |

Median 0.3–1 ms per chord on a 6-string, and 0.6 ms to analyze a 16-chord progression.

## Tests worth knowing about

- Every chord type × 12 roots × **all 15 tunings** gets ≥ 1 shape, and every shape is checked: only chord tones,
  correct bass, ≤ 4 fingers, within the stretch limit. This is the test the old app would have failed.
- Every chord type × 12 roots round-trips through the parser and is re-identified from its notes.
- Modal progressions (Lydian, Dorian, Mixolydian, Phrygian, Aeolian, Ionian) are detected **in all 12 keys**.
- Every mode of the major scale in every key fits its parent's key signature exactly.
- Standard shapes are found (x32010, 320003, 133211 …), and the familiar one is ranked first.

## Licence

Tootnote is free software under the **GNU General Public License v3** (GPL-3.0-only): you may use, study, share and
change it; if you distribute a changed version, it has to stay under the GPL with its source. The author may also offer
it under other terms (a paid edition, or a licence for a company), which is why outside contributions come with a
[Contributor Licence Agreement](../CLA.md). Third-party parts keep their own licences ([notices](../THIRD-PARTY-NOTICES.md)).

## Privacy, security, licences

No network, no permissions, no accounts or analytics: see [PRIVACY.md](../PRIVACY.md) and [SECURITY.md](../SECURITY.md)
(how to report a vulnerability privately). Third-party code, fonts and sounds: [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md);
the app lists them under *View › About*.

## Roadmap

- ~~Phase 2 — Desktop UI~~ done.
- ~~Phase 3a — sound~~ done (see "Sound").
- ~~Play-along, rhythms, chord lab, approach chords, circle of fifths~~ done.
- ~~MIDI keyboard, saved progressions + chord charts, tuning editor + capo, Linux + macOS~~ done (0.6).
- **Next:** testing on real devices (latency, touch), undo/redo + shortcuts, engine names (chord qualities, scales)
  in all languages, a local crash log, MIDI on macOS (CoreMIDI), a whole-progression score.

Improv Masters features carried over: chord search + function filters, diatonic quick-add, progression editing
(add / insert / replace / remove / duplicate / move / duration / transpose), key/mode/spelling, theory lens (spelling,
key profile, resolution map, suggestions, secondary dominants, borrowed chords, circle of fifths), guitar diagram +
alternates, piano voicing, score view, playback (block / arpeggio / rolled, tempo), guitar chord finder, save.
Dropped: "mood" search tags (they were hand-written labels, the exact thing this rewrite removes).
