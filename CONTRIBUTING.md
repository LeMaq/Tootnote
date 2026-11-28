# Contributing to Tootnote

Thank you for wanting to help. Bug reports, ideas, translations and code are all welcome.

## Reporting a bug or an idea

Open an issue. For a bug, say what you did, what you expected and what happened, plus the version (*View › About*)
and your device or OS. A screenshot helps a lot. Security problems: see [SECURITY.md](SECURITY.md) instead.

## Code and translations: the Contributor Licence Agreement

Tootnote is released under the **GNU GPL v3** ([LICENSE](LICENSE)). Its author also keeps the right to offer it under
other terms (for example a paid edition, or a licence for a company that builds it into its own product). For that to
stay possible, every contribution has to come with the rights to do so.

So before your first pull request can be merged, you'll be asked to agree to the [CLA](CLA.md) (a one-time comment on
the pull request). In short: **you keep the copyright of your work**, and you give the project a permanent licence to
use it, including under other licences. Your contribution will always also be available under the GPL.

If you'd rather not sign it, an issue describing the change is just as welcome.

## Building and testing

- .NET 10 SDK. `dotnet test` runs the engine tests and the app tests (including the layout audit, which renders every
  screen at 10 sizes and fails on any overlap, overflow or clipped text). Set `TONNETZ_SCREENSHOTS=<folder>` to see them.
- Windows: `build-exe.bat`, `build-apk.bat`. Linux / macOS: `build-linux-mac.sh`.
- Keep the main screen free of scrolling: page things or put them one tap away (see [docs/UX.md](docs/UX.md)).
- Any text shown to the user goes through `L.T("…")` / `{l:T '…'}`, with the translations in
  `src/Tonnetz.App/Assets/i18n/<language>.json`.
