# Security

## Reporting a problem

Please **don't open a public issue** for a security problem. Use GitHub's private reporting instead:
*Security › Report a vulnerability* on this repository. You'll get an answer within a week.

## What Tootnote does and doesn't do

| | |
|---|---|
| Network | None. The Android app requests **no permissions** (not even Internet); the Windows app makes no connections. Links in *About* open your browser. |
| Accounts, analytics, ads, crash reporting | None. |
| Data it writes | One file with your session (progression, instrument, settings, test results): `%APPDATA%\Tootnote\session.json` on Windows, the app's private storage on Android. Loading a SoundFont copies it into the app's folder. |
| Files it reads | Its own session file and a `.sf2` you choose. A damaged session file is ignored (the example progression opens instead). |

## Builds

Official builds are attached to GitHub Releases with their SHA-256 checksums. The Android APK is always signed with
the same key; an APK signed with a different key will not install over it — don't install one from elsewhere.
The signing key is never stored in this repository.
