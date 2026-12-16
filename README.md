<p align="center">
  <img src="docs/brand/banner.png" alt="Tootnote — see, hear and understand chords. Toot the mascot beside the app on a desktop and a phone." width="100%">
</p>

<p align="center">
  <a href="https://github.com/LeMaq/Tootnote/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/LeMaq/Tootnote?style=flat-square&color=F4B740&labelColor=161A21"></a>
  <a href="LICENSE"><img alt="Licence: GPL-3.0" src="https://img.shields.io/badge/licence-GPL--3.0-6CB8FF?style=flat-square&labelColor=161A21"></a>
  <img alt="Platforms" src="https://img.shields.io/badge/Windows%20·%20Android%20·%20Linux%20·%20macOS-D5DAE3?style=flat-square&labelColor=161A21">
  <img alt="11 languages" src="https://img.shields.io/badge/languages-11-B69CFF?style=flat-square&labelColor=161A21">
</p>

Hey! 👋 I built **Tootnote** because I wanted it to exist. I was having a hard time coming up with chord
progressions myself, and an even harder time getting them onto the fretboard, so I made the tool I wished I had.
I hope you have as much fun with it as I had making it. Jam on! **Improve, and improv!** 🎸🎹

— Rafa

## Download

| | |
|---|---|
| **Windows** 10 / 11 | [`Tootnote-…-windows-x64.exe`](https://github.com/LeMaq/Tootnote/releases/latest) — one file, nothing to install |
| **Android** 6+ | [`Tootnote-…-android.apk`](https://github.com/LeMaq/Tootnote/releases/latest) |
| **Linux** x64 | [`Tootnote-…-linux-x64.tar.gz`](https://github.com/LeMaq/Tootnote/releases/latest) — unpack and run `./Tootnote` |
| **macOS** 12+ | [`Tootnote-…-macos-arm64.zip`](https://github.com/LeMaq/Tootnote/releases/latest) (Apple silicon) or `-x64.zip` (Intel) — first launch: right-click › Open |

Free, no ads, no account, works offline.

## A look

| Workstation | Phone | Play along |
|---|---|---|
| ![The main screen](docs/screenshots/desktop-guitar.png) | ![Phone layout](docs/screenshots/phone-theory.png) | ![Play-along stage](docs/screenshots/play-along.png) |
| **Learn with Toot** | **My progressions** | **Tuning and capo** |
| ![Welcome screen with Toot](docs/screenshots/welcome.png) | ![Saved progressions](docs/screenshots/library.png) | ![Tuning editor](docs/screenshots/tuning.png) |

## What you can do with it

- **Build progressions** and see every chord as a guitar or bass shape (on any tuning, with a capo) or a piano voicing.
- **Find the key** automatically, change the mode of a whole progression, and see what chord could come next.
- **Hear everything**, and play along on a stage that shows the next chord before it comes.
- **Write songs, not just loops**: words under the chords, verses and choruses, and a play-along sheet that lights the line
  you're singing. Paste a song from a chord site (chords over the words) or ChordPro, and copy it back out as ChordPro.
- **Put a drummer under it**: 12 styles (rock to bossa, swing, waltz), 7 kits, fills, swing and a count-in.
- **Plug in a MIDI keyboard** and Tootnote names what you play (`C3 G3 E4 B4 D5 → Cmaj9`).
- **Learn as you go** with Toot: a guided tour, `?` cards that explain each idea (with the maths, for the curious)
  and an optional test with ear training.
- **Save your progressions** and share them as plain chord charts (`| Dm7 G7 | Cmaj7 |`).
- In **11 languages**: English, Português (PT/BR), Español, Français, Deutsch, Italiano, Українська, Русский, 日本語, 中文.

## Support it

Tootnote is free and will stay free. If it helps you, a star ⭐ on this page, sharing it with a friend, or a
report of what's broken all help a lot. Donations are coming soon.

## For developers

```bash
dotnet test                              # 548 tests, including a layout check of every screen in every language
dotnet run --project src/Tonnetz.Desktop # run it
```

Built with C# / .NET 10 and Avalonia, with Claude writing most of the code under my direction: I set the
requirements and the rules, and the tests hold it to them ([how I work with AI](https://lemaq.github.io/#ai)). Windows: `build-exe.bat`, `build-apk.bat`. Linux / macOS: `build-linux-mac.sh`.
How it all works (the theory engine, sound, layout tests): **[docs/HOW-IT-WORKS.md](docs/HOW-IT-WORKS.md)**.
Want to help? See **[CONTRIBUTING.md](CONTRIBUTING.md)**.

## Licence

Free software under the **GPL-3.0** ([LICENSE](LICENSE)) · © 2026 Rafael Maquiné Lopes ·
[Privacy](PRIVACY.md) · [Security](SECURITY.md) · [Third-party notices](THIRD-PARTY-NOTICES.md)
