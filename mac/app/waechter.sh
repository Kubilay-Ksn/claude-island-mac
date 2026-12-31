#!/bin/bash
# Öffnet die Island, sobald Claude startet: die Claude-App oder Claude Code im Terminal. Läuft als LaunchAgent, solange „Mit Claude starten“ an ist.
# Das Schließen übernimmt die Island selbst (umgebung.js, Mitlauf).
SITZUNGEN="$1/sessions"; RES="$(cd "$(dirname "$0")/.." && pwd)"; APP="${RES%/Contents/Resources}"; vor=" "
while [ -f "$0" ]; do      # nach einem Update beginnt launchd mit der neuen Fassung
  jetzt=" "; pgrep -x Claude >/dev/null && jetzt=" app "
  for f in "$SITZUNGEN"/[0-9]*.json; do
    p="${f##*/}"; p="${p%.json}"; kill -0 "$p" 2>/dev/null || continue
    case "$vor" in *" $p "*) jetzt="$jetzt$p ";; *) grep -qsE '"entrypoint" *: *"(cli|claude-vscode)"' "$f" && jetzt="$jetzt$p ";; esac      # Bekanntes nicht neu lesen, es wird vielleicht gerade geschrieben
  done
  neu=; for x in $jetzt; do case "$vor" in *" $x "*) ;; *) neu=1;; esac; done; vor="$jetzt"
  [ -z "$neu" ] || pgrep -f "$APP/Contents/MacOS/Claude Island" >/dev/null || open -g "$APP"
  sleep 2
done
