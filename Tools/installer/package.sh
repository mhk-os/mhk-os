#!/usr/bin/env bash
# Packs a desktop build into its installer.
# Usage: package.sh <target> <build folder> <output file> <build number> <sha7>
set -euo pipefail
shopt -s nullglob

if [ $# -ne 5 ]; then echo "Usage: $0 <target> <build folder> <output file> <build number> <sha7>" >&2; exit 2; fi
target="$1"
build="$(cd "$2" && pwd)"
mkdir -p "$(dirname "$3")"
out="$(cd "$(dirname "$3")" && pwd)/$(basename "$3")"
number="$4"
sha7="$5"
here="$(cd "$(dirname "$0")" && pwd)"
name="Moorhuhn Open Source"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

entries() {
  local entry
  for entry in "$build"/*; do
    entry="${entry##*/}"
    case "$entry" in Mods|*_DoNotShip|*_ButDontShipItWithYourGame) continue ;; esac
    echo "$entry"
  done
  for entry in "$build"/Mods/*/; do entry="${entry%/}"; echo "Mods/${entry##*/}"; done
}

require() {
  if [ ! -e "$build/$1" ]; then echo "$build has no $1" >&2; exit 1; fi
}

windows() {
  require MoorhuhnOpenSource.exe
  local entry
  entries | while IFS= read -r entry; do
    if [ -d "$build/$entry" ]; then echo "RMDir /r \"\$INSTDIR\\${entry//\//\\}\""; else echo "Delete \"\$INSTDIR\\$entry\""; fi
  done > "$work/entries.nsh"
  makensis -V2 -INPUTCHARSET UTF8 -DSOURCE="$build" -DOUTFILE="$out" -DICON="$here/icon.ico" -DARCH="${target#windows-}" \
    -DBUILD="$number" -DSHA7="$sha7" -DENTRIES="$work/entries.nsh" "$here/windows/installer.nsi"
}

linux() {
  require MoorhuhnOpenSource.x86_64
  local payload="$work/payload"
  mkdir -p "$payload/game"
  cp -al "$build/." "$payload/game/" 2> /dev/null || cp -R "$build/." "$payload/game/"
  find "$payload/game" -maxdepth 1 \( -name '*_DoNotShip' -o -name '*_ButDontShipItWithYourGame' \) -exec rm -rf {} +
  entries > "$payload/entries.txt"
  cp "$here/linux/install.sh" "$here/linux/uninstall.sh" "$here/icon.png" "$payload/"
  chmod +x "$payload/install.sh" "$payload/uninstall.sh" "$payload/game/MoorhuhnOpenSource.x86_64"
  makeself --quiet --sha256 "$payload" "$out" "$name build $number | $sha7" ./install.sh
}

macos() {
  require MoorhuhnOpenSource.app
  if [ "$(uname)" != Darwin ]; then echo "The .dmg needs macOS (codesign, hdiutil)" >&2; exit 1; fi
  local folder="$work/dmg/$name"
  mkdir -p "$folder"
  ditto "$build/MoorhuhnOpenSource.app" "$folder/MoorhuhnOpenSource.app"
  if [ -d "$build/Mods" ]; then ditto "$build/Mods" "$folder/Mods"; fi
  find "$folder/MoorhuhnOpenSource.app/Contents/MacOS" -type f -exec chmod +x {} +
  codesign --force --deep --sign - "$folder/MoorhuhnOpenSource.app"
  codesign --verify --deep --strict "$folder/MoorhuhnOpenSource.app"
  ln -s /Applications "$work/dmg/Applications"
  hdiutil create -quiet -ov -volname "$name" -srcfolder "$work/dmg" -fs HFS+ -format ULMO "$out"
}

case "$target" in
  windows-x64|windows-arm64) windows ;;
  linux-x64) linux ;;
  macos-arm64|macos-x64) macos ;;
  *) echo "Unknown target $target" >&2; exit 2 ;;
esac
echo "$out: $(du -h "$out" | cut -f1)"
