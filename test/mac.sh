#!/bin/bash
# Läuft auf einem echten Mac (GitHub): einrichten, Sitzung vorspielen, per Knopf antworten, Bilder machen, entfernen.
set -uo pipefail; cd "$(dirname "$0")/.."; AUS="$PWD/ergebnis"; mkdir -p "$AUS"; FEHLER=0
ok() { if eval "$2"; then echo "OK    $1"; else echo "FEHLT $1"; FEHLER=1; fi | tee -a "$AUS/ergebnis.txt"; eval "$2" || FEHLER=1; }
bild() { screencapture -x "$AUS/$1.png" 2>/dev/null; sips -Z 1600 -s format jpeg "$AUS/$1.png" --out "$AUS/$1.jpg" >/dev/null 2>&1; rm -f "$AUS/$1.png"; }
sw_vers | tee "$AUS/ergebnis.txt"; uname -m | tee -a "$AUS/ergebnis.txt"
mkdir -p ~/.claude-island ~/.local/bin; echo '{"sprache":"de"}' > ~/.claude-island/einstellungen.json
# Statt Claude antwortet hier ein kleines Skript auf die Frage nach dem Limit, in derselben Form
printf '#!/bin/bash\nread -r x; echo "{\\"type\\":\\"control_response\\",\\"response\\":{\\"subtype\\":\\"success\\",\\"response\\":{\\"rate_limits_available\\":true,\\"rate_limits\\":{\\"five_hour\\":{\\"utilization\\":42,\\"resets_at\\":\\"%s\\"}}}}}"\n' "$(date -u -v+2H +%FT%TZ)" > ~/.local/bin/claude; chmod +x ~/.local/bin/claude
bash mac/installieren.sh 2>&1 | tee -a "$AUS/ergebnis.txt"
APP="/Applications/Claude Island.app"; [ -d "$APP" ] || APP="$HOME/Applications/Claude Island.app"; EXE="$APP/Contents/MacOS/Claude Island"
sleep 9; ok "läuft nach dem Einrichten" 'pgrep -f "$EXE" >/dev/null'; ok "Signatur gültig" 'codesign --verify --deep "$APP"'; ok "echtes Glas aktiv" 'grep -q "GLAS true" ~/.claude-island/log.txt'
ok "Prism Wrap ist Standard" 'grep -q PRISMA ~/.claude-island/log.txt'
ok "nach 6 s kein Absturzmerker" '! ls ~/.claude-island/glas-versuch-* 2>/dev/null'
bild 1-erster-start
swiftc -O test/helfer.swift -o /tmp/helfer
echo "Transparenz vorher: $(/tmp/helfer transparenz)" | tee -a "$AUS/ergebnis.txt"
defaults write com.apple.universalaccess reduceTransparency -bool false 2>&1 | tee -a "$AUS/ergebnis.txt"; sudo defaults write "$HOME/Library/Preferences/com.apple.universalaccess" reduceTransparency -bool false; sudo chown "$USER" ~/Library/Preferences/com.apple.universalaccess.plist; killall cfprefsd universalaccessd Dock; sleep 3
echo "Transparenz jetzt: $(/tmp/helfer transparenz)" | tee -a "$AUS/ergebnis.txt"
{ /tmp/helfer hintergrund & HG=$!; }
# Für den Test mit Fernsteuerung neu starten
ZWEIG="heads/${GITHUB_HEAD_REF:-${GITHUB_REF_NAME:-main}}"
pkill -f "$EXE"; sleep 2; open "$APP" --args --remote-debugging-port=9333 "--probe=$ZWEIG"; for i in 1 2 3 4 5; do sleep .3; bild "2-start$i"; done; sleep 10; bild 2-frage
klick() { node test/cdp.mjs eval "(()=>{const e=[...document.querySelectorAll('.klick')].filter(x=>!x.closest('.raus')).find(x=>x.textContent==='$1');if(!e)return 'nicht da';e.click();return 'geklickt'})()"; }
# Mit der echten Maus auf den Knopf: prüft, dass das durchlässige Fenster Klicks annimmt
P="$(node test/cdp.mjs eval "(()=>{const r=[...document.querySelectorAll('.klick')].filter(x=>!x.closest('.raus')).find(x=>x.textContent==='Einschalten')?.getBoundingClientRect();return r?Math.round(screenX+r.x+r.width/2)+' '+Math.round(screenY+r.y+r.height/2):''})()" | tr -d '"')"
echo "Knopf bei $P" | tee -a "$AUS/ergebnis.txt"; /tmp/helfer klick $P; sleep 1; ok "echter Mausklick kommt an" 'grep -q antwort.sock ~/.claude/settings.json'
klick Einschalten; sleep 1; ok "Hook eingetragen" 'grep -q antwort.sock ~/.claude/settings.json'
for i in $(seq 30); do klick "Ja, gern" >/dev/null; klick "Später" >/dev/null; sleep 1; [ -f ~/Library/LaunchAgents/studio.kskn.claude-island.plist ] && break; done; sleep 1; ok "Wächter für Claude läuft" 'plutil -lint ~/Library/LaunchAgents/studio.kskn.claude-island.plist >/dev/null && pgrep -f waechter.sh >/dev/null'
mkdir -p ~/.claude/sessions ~/.claude/projects/p; sleep 300 & SP=$!; V=~/.claude/projects/p/abc.jsonl
sitz() { echo "{\"pid\":$SP,\"sessionId\":\"abc\",\"status\":\"$1\",\"waitingFor\":\"permission prompt\",\"statusUpdatedAt\":$(( ($(date +%s) - 2) * 1000 )),\"entrypoint\":\"cli\"}" > ~/.claude/sessions/$SP.json; }
echo '{"type":"user","timestamp":"'$(date -u -v-3M +%FT%TZ)'","message":{"content":"Buchungsseite fürs Café bauen"}}' > $V
echo '{"type":"assistant","message":{"content":[{"type":"tool_use","id":"t1","name":"TodoWrite","input":{"todos":[{"content":"Entwurf ansehen","status":"completed"},{"content":"Formular bauen","status":"in_progress"},{"content":"Testen","status":"pending"}]}},{"type":"tool_use","id":"t2","name":"Bash","input":{"command":"npm install && npm test"}}]}}' >> $V
sitz busy; sleep 7; for i in 1 2 3 4 5; do klick "Später" | grep -q geklickt && sleep 2 && break; sleep 1; done; bild 3-arbeitet;      # der Hinweis auf eine neue Version kann noch davor liegen
 ok "zeigt laufende Aufgabe" 'node test/cdp.mjs eval "document.body.innerText" | grep -q "Formular bauen"'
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
ok "Töne abgespielt" 'grep -q "TON braucht true" ~/.claude-island/log.txt && grep -q "TON fertig true" ~/.claude-island/log.txt'
ok "fragt nicht nach dem Mikrofon" '! pgrep -x UserNotificationCenter >/dev/null'
ok "Kurzfassung hat zwei Sätze" 'grep -q "Die Buchungsseite steht und alle Tests laufen." ~/.claude-island/ungelesen.json'
ok "Limit gelesen" 'grep -q "LIMIT 5 Std: 42 %" ~/.claude-island/log.txt'
ok "Tagesrückblick zählt" 'grep -q "Buchungsseite" ~/.claude-island/heute.json'
tu() { node test/cdp.mjs eval "window.bruecke.tu('menue','$1')" >/dev/null; sleep 1.3; }; rechts() { node test/cdp.mjs eval "window.bruecke.tu('rechts')" >/dev/null; sleep 1.3; }
rechts; tu liquid; bild 6-menue-liquid; tu prisma; bild 6-menue-prisma; tu mehr; tu english; bild 6-mehr; tu deutsch; tu zu; sleep 1; bild 6-prisma
rechts; tu notch; bild 7-menue-notch; tu zu; sleep 1; bild 7-notch
node -e "const f=process.env.HOME+'/.claude-island/einstellungen.json';console.log(require('fs').readFileSync(f,'utf8'))" | tee -a "$AUS/ergebnis.txt"
/tmp/helfer auftrag "Räum auf & sag Bescheid"; bild 8-eingabe; /tmp/helfer auftrag "" enter; sleep 1
ok "Schnellauftrag wird zum Link" 'grep -q "AUFTRAG claude://code/new?q=" ~/.claude-island/log.txt'
rechts; tu prisma; tu zu; ok "Update wird gemeldet" 'node test/cdp.mjs eval "document.body.innerText" | grep -q "Neue Version" || grep -q "gemeldet\":\"1" ~/.claude-island/einstellungen.json'
rechts; tu mehr; node test/cdp.mjs eval "window.bruecke.tu('menue','beenden')" >/dev/null; for i in 1 2 3 4; do sleep .25; bild "9-ende$i"; done; sleep 2.5
ok "Tropfen beim Start und Platsch beim Beenden" 'grep -Eq "TROPFEN Start [0-9]{2,} Bilder in [0-9.]+ s$" ~/.claude-island/log.txt && grep -Eq "TROPFEN Ende [0-9]{2,} Bilder in [0-9.]+ s$" ~/.claude-island/log.txt && ! pgrep -f "$EXE" >/dev/null'
# Update auf Klick, hier aus dem Zweig des Tests
VOR="$(stat -f %i "$APP")"; open "$APP" --args --remote-debugging-port=9333 "--probe=$ZWEIG"; sleep 16; rechts; tu update
for i in $(seq 50); do [ "$(stat -f %i "$APP" 2>/dev/null || echo "$VOR")" != "$VOR" ] && break; sleep 1; done; sleep 6; ok "Update tauscht die Island und startet sie" '[ "$(stat -f %i "$APP")" != "$VOR" ] && pgrep -f "$EXE" >/dev/null && [ "$(grep -n START ~/.claude-island/log.txt | tail -1 | cut -d: -f1)" -gt "$(grep -n "UPDATE holt" ~/.claude-island/log.txt | tail -1 | cut -d: -f1)" ]'; cat ~/.claude-island/update.txt | tee -a "$AUS/ergebnis.txt"
# Mit Claude auf und zu: Sitzung weg, dann eine nachgemachte Claude-App
bis() { for i in $(seq "$2"); do eval "$1" && return 0; sleep 1; done; return 1; }; da='pgrep -f "$EXE" >/dev/null'
sleep 4; kill $SP; bis "! $da" 30; Z=$?; cp /bin/sleep /tmp/Claude; /tmp/Claude 90 & CL=$!; bis "$da" 10; A=$?; sleep 3; bild 10-mit-claude; pkill -f "$EXE"; sleep 7; pgrep -f "$EXE" >/dev/null; H=$?
ok "geht mit Claude auf und zu ($Z $A)" '[ $Z$A = 00 ]'; ok "von Hand beendet bleibt zu" '[ $H = 1 ]'; kill $CL
kill $HG; cp ~/.claude-island/log.txt "$AUS/log.txt"; ok "keine Fehler im Protokoll" '! grep -q FEHLER ~/.claude-island/log.txt'
bash mac/entfernen.sh | tee -a "$AUS/ergebnis.txt"; ok "sauber entfernt" '[ ! -d "$APP" ] && ! pgrep -f waechter.sh >/dev/null && ! grep -q antwort.sock ~/.claude/settings.json'
exit $FEHLER
