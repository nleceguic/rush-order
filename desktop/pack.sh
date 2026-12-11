#!/usr/bin/env bash
# Builds the desktop app's installer for the system it runs on: Setup.exe on Windows, an
# AppImage on Linux, and the packages that installed copies update from.
#
#   desktop/pack.sh 1.2.3 [output folder]
#
# If the output folder already holds the previous version, a smaller update from it is made too.
set -euo pipefail

version=${1:?usage: desktop/pack.sh VERSION [OUTPUT]}
root=$(cd "$(dirname "$0")/.." && pwd)
project=$root/desktop/src/RushOrder.Desktop.Avalonia
output=${2:-$root/desktop/releases}
mkdir -p "$output"
output=$(cd "$output" && pwd)
app=$(mktemp -d)
trap 'rm -rf "$app"' EXIT

case "$(uname -s)" in
  Linux)
    runtime=linux-x64
    exe=RushOrder.Desktop.Avalonia
    options=(--icon "$project/Assets/logo-512.png" --categories Office)
    ;;
  MINGW* | MSYS*)
    runtime=win-x64
    exe=RushOrder.Desktop.Avalonia.exe
    options=(--icon "$(cygpath -w "$project/Assets/app.ico")")
    output=$(cygpath -w "$output")
    app=$(cygpath -w "$app")
    ;;
  *)
    echo "Only Windows and Linux are supported." >&2
    exit 1
    ;;
esac

cd "$root"
dotnet tool restore
dotnet publish desktop/src/RushOrder.Desktop.Avalonia -c Release -r "$runtime" --self-contained \
  -p:Version="$version" -o "$app"

# The id names the installation folder, %LOCALAPPDATA%\RushOrderDesktop, which is emptied on
# uninstalling. It must not be RushOrder: that folder holds the terminal's data.
dotnet vpk pack --packId RushOrderDesktop --packVersion "$version" --packDir "$app" --mainExe "$exe" \
  --packTitle "Rush Order" --packAuthors "Noah Lecegui" --runtime "$runtime" --outputDir "$output" "${options[@]}"
