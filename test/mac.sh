#!/bin/bash
# Läuft auf einem echten Mac (GitHub): einrichten, Sitzung vorspielen, per Knopf antworten, Bilder machen, entfernen.
set -uo pipefail; cd "$(dirname "$0")/.."; AUS="$PWD/ergebnis"; mkdir -p "$AUS"; FEHLER=0
ok() { if eval "$2"; then echo "OK    $1"; else echo "FEHLT $1"; FEHLER=1; fi | tee -a "$AUS/ergebnis.txt"; eval "$2" || FEHLER=1; }
bild() { screencapture -x "$AUS/$1.png" 2>/dev/null; sips -Z 1600 -s format jpeg "$AUS/$1.png" --out "$AUS/$1.jpg" >/dev/null 2>&1; rm -f "$AUS/$1.png"; }
sw_vers | tee "$AUS/ergebnis.txt"; uname -m | tee -a "$AUS/ergebnis.txt"
bash mac/installieren.sh 2>&1 | tee -a "$AUS/ergebnis.txt"
APP="/Applications/Claude Island.app"; [ -d "$APP" ] || APP="$HOME/Applications/Claude Island.app"; EXE="$APP/Contents/MacOS/Claude Island"
sleep 8; ok "läuft nach dem Einrichten" 'pgrep -f "$EXE" >/dev/null'; ok "Signatur gültig" 'codesign --verify --deep "$APP"'; ok "echtes Glas aktiv" 'grep -q "GLAS true" ~/.claude-island/log.txt'
ok "nach 6 s kein Absturzmerker" '! ls ~/.claude-island/glas-versuch-* 2>/dev/null'
bild 1-erster-start
swiftc -O test/helfer.swift -o /tmp/helfer
echo "Transparenz vorher: $(/tmp/helfer transparenz)" | tee -a "$AUS/ergebnis.txt"
defaults write com.apple.universalaccess reduceTransparency -bool false 2>&1 | tee -a "$AUS/ergebnis.txt"; sudo defaults write "$HOME/Library/Preferences/com.apple.universalaccess" reduceTransparency -bool false; sudo chown "$USER" ~/Library/Preferences/com.apple.universalaccess.plist; killall cfprefsd universalaccessd Dock; sleep 3
echo "Transparenz jetzt: $(/tmp/helfer transparenz)" | tee -a "$AUS/ergebnis.txt"
{ /tmp/helfer hintergrund & HG=$!; }
# Für den Test mit Fernsteuerung neu starten
pkill -f "$EXE"; sleep 2; open "$APP" --args --remote-debugging-port=9333; sleep 11; bild 2-frage
klick() { node test/cdp.mjs eval "(()=>{const e=[...document.querySelectorAll('.klick')].filter(x=>!x.closest('.raus')).find(x=>x.textContent==='$1');if(!e)return 'nicht da';e.click();return 'geklickt'})()"; }
# Mit der echten Maus auf den Knopf: prüft, dass das durchlässige Fenster Klicks annimmt
P="$(node test/cdp.mjs eval "(()=>{const r=[...document.querySelectorAll('.klick')].filter(x=>!x.closest('.raus')).find(x=>x.textContent==='Einschalten')?.getBoundingClientRect();return r?Math.round(screenX+r.x+r.width/2)+' '+Math.round(screenY+r.y+r.height/2):''})()" | tr -d '"')"
echo "Knopf bei $P" | tee -a "$AUS/ergebnis.txt"; /tmp/helfer klick $P; sleep 1; ok "echter Mausklick kommt an" 'grep -q antwort.sock ~/.claude/settings.json'
klick Einschalten; sleep 1; ok "Hook eingetragen" 'grep -q antwort.sock ~/.claude/settings.json'
sleep 7; klick "Ja, gern"; sleep 1; ok "Autostart eingetragen" 'plutil -lint ~/Library/LaunchAgents/studio.kskn.claude-island.plist >/dev/null'
mkdir -p ~/.claude/sessions ~/.claude/projects/p; sleep 300 & SP=$!; V=~/.claude/projects/p/abc.jsonl
sitz() { echo "{\"pid\":$SP,\"sessionId\":\"abc\",\"status\":\"$1\",\"waitingFor\":\"permission prompt\",\"statusUpdatedAt\":$(( ($(date +%s) - 2) * 1000 )),\"entrypoint\":\"cli\"}" > ~/.claude/sessions/$SP.json; }
echo '{"type":"user","timestamp":"'$(date -u -v-3M +%FT%TZ)'","message":{"content":"Buchungsseite fürs Café bauen"}}' > $V
echo '{"type":"assistant","message":{"content":[{"type":"tool_use","id":"t1","name":"TodoWrite","input":{"todos":[{"content":"Entwurf ansehen","status":"completed"},{"content":"Formular bauen","status":"in_progress"},{"content":"Testen","status":"pending"}]}},{"type":"tool_use","id":"t2","name":"Bash","input":{"command":"npm install && npm test"}}]}}' >> $V
sitz busy; sleep 7; bild 3-arbeitet; ok "zeigt laufende Aufgabe" 'node test/cdp.mjs eval "document.body.innerText" | grep -q "Formular bauen"'
BEFEHL="$(node -p "require('./mac/app/antwort').BEFEHL")"
echo '{"session_id":"abc","tool_name":"Bash","tool_input":{"command":"npm install && npm test"}}' | sh -c "$BEFEHL" > /tmp/antwort & 
sleep .5; sitz waiting; sleep 3; bild 4-freigabe
echo "Farbspanne Island $(/tmp/helfer farben "$AUS/4-freigabe.jpg" 168 330 690), Apple-Vergleich $(/tmp/helfer farben "$AUS/4-freigabe.jpg" 588 130 670)" | tee -a "$AUS/ergebnis.txt"
klick Ja; sleep 1; ok "Ja kommt bei Claude an" 'grep -q "\"behavior\":\"allow\"" /tmp/antwort'
echo '{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"t2","content":"ok"}]}}
{"type":"assistant","message":{"content":[{"type":"text","text":"Die Buchungsseite steht und alle Tests laufen."}]}}' >> $V
sitz busy; sleep 1; sitz idle; sleep 2; bild 5-fertig; ok "meldet fertig" 'node test/cdp.mjs eval "document.body.innerText" | grep -q "Fertig nach"'
(/usr/bin/lsappinfo info "$(/usr/bin/lsappinfo front)" | head -8; ps -o rss=,comm= -A | grep -i 'claude island' ) >> "$AUS/ergebnis.txt"
ok "erkennt das vordere Programm" 'node -e "const {ausLsappinfo}=require(\"./mac/app/umgebung\");process.exit(ausLsappinfo(require(\"child_process\").execSync(\"/usr/bin/lsappinfo info \\\"\$(/usr/bin/lsappinfo front)\\\"\").toString())?.pfad?0:1)"'
ok "Töne abgespielt" 'afplay ~/.claude-island/ton-braucht.wav && [ -f ~/.claude-island/ton-fertig.wav ]'
ok "fragt nicht nach dem Mikrofon" '! log show --last 3m --style compact --predicate "subsystem == \"com.apple.TCC\"" 2>/dev/null | grep -i "claude-island" | grep -q kTCCServiceMicrophone'
kill $SP $HG; cp ~/.claude-island/log.txt "$AUS/log.txt"; ok "keine Fehler im Protokoll" '! grep -q FEHLER ~/.claude-island/log.txt'
bash mac/entfernen.sh | tee -a "$AUS/ergebnis.txt"; ok "sauber entfernt" '[ ! -d "$APP" ] && ! grep -q antwort.sock ~/.claude/settings.json'
exit $FEHLER
