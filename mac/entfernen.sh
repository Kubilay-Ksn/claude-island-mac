#!/bin/bash
# Entfernt Claude Island samt Hook und Autostart.
launchctl bootout "gui/$(id -u)/studio.kskn.claude-island" 2>/dev/null
for a in "/Applications/Claude Island.app" "$HOME/Applications/Claude Island.app"; do
  [ -d "$a" ] || continue
  pkill -f "$a/Contents/MacOS/Claude Island"; sleep 1
  ELECTRON_RUN_AS_NODE=1 "$a/Contents/MacOS/Claude Island" -e 'const p=require("path"),{Eintrag}=require(process.argv[1]),d=p.join(process.env.CLAUDE_CONFIG_DIR||p.join(process.env.HOME,".claude"),"settings.json");if(Eintrag.an(d))Eintrag.setze(d,false)' "$a/Contents/Resources/app/antwort.js" || echo "Hook in settings.json bitte von Hand entfernen."
  rm -rf "$a"
done
rm -f "$HOME/Library/LaunchAgents/studio.kskn.claude-island.plist"; rm -rf "$HOME/.claude-island" "$HOME/Library/Application Support/Claude Island"
echo "OK: Claude Island ist entfernt."
