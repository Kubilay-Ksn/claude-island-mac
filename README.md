# Claude Island

Kleine Anzeige oben am Bildschirm: zeigt, woran Claude Code arbeitet, meldet sich, wenn es fertig ist oder dich braucht, und lässt dich per Knopf antworten.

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

Die `OK`-Zeile kurz weitergeben, fertig. Unter Windows trägt das Skript einen Hook für die Antwort-Knöpfe in `~/.claude/settings.json` ein (ohne: `-OhneAntworten` anhängen), auf dem Mac fragt die App selbst. Aktualisieren: derselbe Befehl. Entfernen: derselbe Befehl mit `entfernen.sh` statt `installieren.sh`, unter Windows mit `installieren.ps1 -Entfernen`.

## Voraussetzungen

macOS 13 oder neuer (Apple-Chip oder Intel) oder Windows 11, dazu Claude Code im Terminal oder in der Claude-App. Alles bleibt auf dem Rechner. Ins Netz geht nur das Einrichten: Download von GitHub, auf dem Mac samt Electron.
