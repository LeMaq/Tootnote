#!/usr/bin/env bash
# Builds the Linux and macOS versions into ./publish (works on Linux, macOS, or WSL; needs the .NET 10 SDK and zip).
#   ./build-linux-mac.sh
set -euo pipefail
cd "$(dirname "$0")"
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/Tonnetz.Desktop/Tonnetz.Desktop.csproj)
mkdir -p publish
# Linux: one self-contained executable
dotnet publish src/Tonnetz.Desktop -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true \
  -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish/_build/linux-x64
tar -czf "publish/Tootnote-$version-linux-x64.tar.gz" -C publish/_build/linux-x64 Tootnote
# macOS: an app bundle per CPU (Apple silicon, Intel)
for rid in osx-arm64 osx-x64; do
  dotnet publish src/Tonnetz.Desktop -c Release -r $rid --self-contained -o publish/_build/$rid
  tools/make-mac-app.sh publish/_build/$rid "$version" "publish/Tootnote-$version-macos-${rid#osx-}.zip"
done
echo "done: publish/Tootnote-$version-linux-x64.tar.gz and the macOS zips"
