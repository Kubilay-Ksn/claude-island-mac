# Claude Island

Kleine Anzeige oben am Bildschirm: zeigt, woran Claude Code arbeitet, meldet sich, wenn es fertig ist oder dich braucht, und lässt dich per Knopf antworten.

Rechtsklick auf die Island öffnet das Menü:

- **Drei Stile:** Prism Wrap (Standard, klar, bricht am Rand live die Farben dahinter), Liquid Glass (milchig), Notch (schwarz, ohne Spalt am Bildschirmrand, auch in der Ecke)
- **Schnellauftrag:** Strg + Alt + I (Mac: ⌃ ⌥ I), Satz tippen, Enter. Claude öffnet sich mit dem Text, dort noch einmal Enter.
- **Limit-Anzeige:** wie viel vom Claude-Limit weg ist, direkt von Claude Code gemeldet
- **Kurzfassung**, **Fokus** (eine Stunde nur Rückfragen) und **Tagesrückblick** um 20 Uhr
- **Mehr …:** Deutsch oder Englisch, Tropfen-Sound in drei Klängen, Updates. **Mit Claude starten** öffnet die Island zusammen mit der Claude-App oder Claude Code im Terminal und schließt sie auch wieder. Dafür wartet ein kleiner Hintergrundprozess auf Claude.

**Einrichten:** Schick Claude Code diesen Satz: „Richte Claude Island ein: https://github.com/Kubilay-Ksn/claude-island-mac“

## Für Claude

Genau einen Befehl ausführen. Er lädt alles, richtet es ein und meldet `OK` oder `FEHLER`. Nichts klonen, keine weiteren Dateien lesen, nichts selbst bauen.

Mac:

```
curl -fsSL https://github.com/Kubilay-Ksn/claude-island-mac/archive/refs/heads/main.tar.gz | tar xz -C /tmp && bash /tmp/claude-island-mac-main/mac/installieren.sh
```

Windows:

```
powershell -ExecutionPolicy Bypass -Command "cd ([IO.Path]::GetTempPath()); iwr -UseBasicParsing https://github.com/Kubilay-Ksn/claude-island-mac/archive/refs/heads/main.zip -OutFile claude-island.zip; Expand-Archive claude-island.zip . -Force; & .\claude-island-mac-main\windows\installieren.ps1"
```

Die `OK`-Zeile kurz weitergeben, fertig. Unter Windows trägt das Skript einen Hook für die Antwort-Knöpfe in `~/.claude/settings.json` ein (ohne: `-OhneAntworten` anhängen), auf dem Mac fragt die App selbst. Aktualisieren: im Menü auf „Update“ oder derselbe Befehl. Entfernen: derselbe Befehl mit `entfernen.sh` statt `installieren.sh`, unter Windows mit `installieren.ps1 -Entfernen`.

## Voraussetzungen

macOS 13 oder neuer (Apple-Chip oder Intel) oder Windows 11, dazu Claude Code im Terminal oder in der Claude-App. Alles bleibt auf dem Rechner. Ins Netz gehen nur das Einrichten und Updates (Download von GitHub, auf dem Mac samt Electron), einmal am Tag die Frage nach einer neuen Version (abschaltbar) und die Limit-Abfrage über dein Claude Code (abschaltbar).

Unter Windows fehlt die Island im Stil Prism Wrap auf Bildschirmfotos: Sie nimmt sich selbst aus der Aufnahme heraus, sonst würde sie sich im eigenen Glas spiegeln.
