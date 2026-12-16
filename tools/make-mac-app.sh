#!/usr/bin/env bash
# Wraps a macOS publish folder into Tootnote.app and zips it (keeps the executable bit).
#   tools/make-mac-app.sh <publish-folder> <version> <out.zip>
set -euo pipefail
src="$1"; version="$2"; out="$(cd "$(dirname "$3")" && pwd)/$(basename "$3")"
here="$(cd "$(dirname "$0")" && pwd)"
work="$(mktemp -d)"
app="$work/Tootnote.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp -R "$src"/. "$app/Contents/MacOS/"
rm -f "$app/Contents/MacOS/"*.pdb
sed "s/VERSION/$version/g" "$here/macos/Info.plist" > "$app/Contents/Info.plist"
cp "$here/macos/Tootnote.icns" "$app/Contents/Resources/"
chmod +x "$app/Contents/MacOS/Tootnote"
(cd "$work" && zip -qry "$out.tmp" Tootnote.app)
mv "$out.tmp" "$out"
rm -rf "$work"
echo "made $out"
