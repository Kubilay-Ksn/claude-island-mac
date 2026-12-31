#!/bin/bash
# Richtet Claude Island auf dem Mac ein: lädt das offizielle Electron, setzt die App zusammen, startet sie.
# Weil die App hier auf dem Rechner entsteht, braucht sie kein Apple-Entwicklerkonto und keine Ausnahme in den Einstellungen.
set -euo pipefail
V=45.8.3
case "$(uname -m)" in
  arm64)  A=arm64; N=arm64;  SUMME=84f1ec67f762bcdefc201c230cbbf289259e9e095ff7327094f6a3c9776a9cb2;;
  x86_64) A=x64;   N=x86_64; SUMME=f95e531c5e2c6ecc4f867b9b8f3e5d636115e4f4cd55b34acc74ff43e6119a5b;;
esac
sag() { echo "$1" >&2; exit 1; }
[ "$(uname -s)" = Darwin ] || sag "FEHLER: Das ist kein Mac. Unter Windows: windows/installieren.ps1"
[ "$(sw_vers -productVersion | cut -d. -f1)" -ge 13 ] || sag "FEHLER: Claude Island braucht macOS 13 oder neuer."
HIER="$(cd "$(dirname "$0")" && pwd)"; NR="$(tr -d "[:space:]" < "$HIER/../version.txt")"
ZIEL=/Applications; [ -w "$ZIEL" ] || { ZIEL="$HOME/Applications"; mkdir -p "$ZIEL"; }
APP="$ZIEL/Claude Island.app"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT

curl -fsSL --retry 3 -o "$T/e.zip" "https://github.com/electron/electron/releases/download/v$V/electron-v$V-darwin-$A.zip" || sag "FEHLER: Download von github.com hat nicht geklappt."
[ "$(shasum -a 256 "$T/e.zip" | cut -d' ' -f1)" = "$SUMME" ] || sag "FEHLER: Prüfsumme stimmt nicht, nichts installiert."
ditto -xk "$T/e.zip" "$T/e"
B="$T/Claude Island.app"; mv "$T/e/Electron.app" "$B"; R="$B/Contents/Resources"; P="$B/Contents/Info.plist"
rm -f "$R/default_app.asar" "$R/electron.icns"
cp -R "$HIER/app" "$R/app"; cp "$HIER/icon.icns" "$R/icon.icns"; cp "$HIER/glas/glas-$N.node" "$R/glas.node"
mv "$B/Contents/MacOS/Electron" "$B/Contents/MacOS/Claude Island"
setze() { /usr/libexec/PlistBuddy -c "Set :$1 $2" "$P" 2>/dev/null || /usr/libexec/PlistBuddy -c "Add :$1 $3 $2" "$P"; }
setze CFBundleExecutable "Claude Island" string; setze CFBundleName "Claude Island" string; setze CFBundleDisplayName "Claude Island" string
setze CFBundleIdentifier studio.kskn.claude-island string; setze CFBundleIconFile icon.icns string
setze CFBundleShortVersionString "$NR" string; setze CFBundleVersion "$NR" string; setze LSUIElement true bool
/usr/libexec/PlistBuddy -c "Delete :ElectronAsarIntegrity" "$P" 2>/dev/null || true
codesign --force --sign - "$R/glas.node" 2>/dev/null
codesign --force --deep --sign - "$B" 2>/dev/null && codesign --verify --deep "$B" || sag "FEHLER: Signieren hat nicht geklappt, nichts installiert."

# -a: Beim Update-Knopf läuft dieses Skript unter der Island, und pkill lässt sonst die eigenen Vorfahren aus.
# Die alte Fassung kommt nur zur Seite, damit bei einem Fehler nicht gar keine Island da ist.
pkill -a -f "$APP/Contents/MacOS/Claude Island" 2>/dev/null && sleep 1 || true
[ ! -d "$APP" ] || mv "$APP" "$T/alt.app" 2>/dev/null || { open "$APP"; sag "FEHLER: macOS lässt $APP nicht ersetzen, die bisherige Fassung läuft weiter."; }
ditto "$B" "$APP" || { rm -rf "$APP"; [ ! -d "$T/alt.app" ] || { mv "$T/alt.app" "$APP"; open "$APP"; }; sag "FEHLER: Kopieren nach $ZIEL hat nicht geklappt."; }
open "$APP"
echo "OK: Claude Island läuft ($APP). Oben am Bildschirm stellt sie zwei kurze Fragen, die beantwortet der Nutzer selbst."
