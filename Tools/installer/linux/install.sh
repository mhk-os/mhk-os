#!/usr/bin/env bash
# Startup script of the Linux installer. Options after "--" are --dir <folder> and --yes.
set -euo pipefail

name="Moorhuhn Open Source"
exe="MoorhuhnOpenSource.x86_64"
default="$HOME/Games/$name"
dir=""
yes=0
while [ $# -gt 0 ]; do
  case "$1" in
    --dir) dir="${2:?--dir needs a folder}"; shift 2 ;;
    --yes) yes=1; shift ;;
    *) echo "Unknown option $1 (use --dir <folder> and --yes)" >&2; exit 2 ;;
  esac
done

if [ -z "$dir" ]; then
  if [ "$yes" = 0 ] && [ -t 0 ]; then read -r -p "Install folder [$default]: " dir; fi
  dir="${dir:-$default}"
fi
case "$dir" in \~) dir="$HOME" ;; \~/*) dir="$HOME/${dir#\~/}" ;; esac
mkdir -p "$dir"
dir="$(cd "$dir" && pwd)"

if [ -x "$dir/uninstall.sh" ]; then
  "$dir/uninstall.sh" --yes > /dev/null
  mkdir -p "$dir"
elif [ -n "$(ls -A "$dir")" ]; then
  echo "$dir is not empty. Choose an empty or new folder, or an earlier install of $name." >&2
  exit 1
fi

echo "Installing $name into $dir"
cp -R game/. "$dir/"
cp uninstall.sh entries.txt "$dir/"
cp icon.png "$dir/MoorhuhnOpenSource.png"
chmod +x "$dir/$exe" "$dir/uninstall.sh"

apps="${XDG_DATA_HOME:-$HOME/.local/share}/applications"
mkdir -p "$apps"
quoted="$(printf '%s' "$dir/$exe" | sed -e 's/\\/\\\\\\\\/g' -e 's/["`$]/\\\\&/g')"
cat > "$apps/org.mhos.game.desktop" << EOF
[Desktop Entry]
Type=Application
Name=$name
Comment=Open source remake of Moorhuhn Kart
Exec="$quoted" %u
Path=$dir
Icon=$dir/MoorhuhnOpenSource.png
Terminal=false
Categories=Game;
MimeType=x-scheme-handler/mhos;
EOF
# Builds up to 43 had another name. Their uninstaller removes them, and the player's own mods move here.
old="$(sed -n 's/^Path=//p' "$apps/org.mhkose.moorhuhnkart.desktop" 2> /dev/null || true)"
if [ -n "$old" ] && [ "$old" != "$dir" ] && [ -x "$old/uninstall.sh" ]; then
  "$old/uninstall.sh" --yes > /dev/null
  for mod in "$old"/Mods/*; do if [ -e "$mod" ]; then mv -n "$mod" "$dir/Mods/"; fi; done
  rmdir "$old/Mods" "$old" 2> /dev/null || true
fi
if command -v update-desktop-database > /dev/null; then update-desktop-database "$apps" > /dev/null 2>&1 || true; fi
if command -v xdg-mime > /dev/null; then xdg-mime default org.mhos.game.desktop x-scheme-handler/mhos > /dev/null 2>&1 || true; fi

echo "Done. $name is in your application menu. Uninstall with: \"$dir/uninstall.sh\""
