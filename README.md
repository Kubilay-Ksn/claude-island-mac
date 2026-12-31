# Claude Island

Kleine Anzeige oben am Bildschirm: zeigt, woran Claude Code arbeitet, meldet sich, wenn es fertig ist oder dich braucht, und lässt dich per Knopf antworten.

**Einrichten:** Schick Claude Code diesen Satz: „Klone https://github.com/Kubilay-Ksn/claude-island-mac und richte es nach der README ein.“

## Für Claude

Repository klonen (privat: mit der GitHub-Anmeldung des Nutzers, `git clone` oder `gh repo clone`), dann genau einen Befehl ausführen. Er erledigt alles und meldet `OK` oder `FEHLER`. Keine weiteren Dateien lesen, nichts selbst bauen.

- Mac: `bash mac/installieren.sh`
- Windows: `powershell -ExecutionPolicy Bypass -File windows\installieren.ps1`

Die `OK`-Zeile kurz weitergeben, fertig. Unter Windows trägt das Skript einen Hook für die Antwort-Knöpfe in `~/.claude/settings.json` ein (ohne: `-OhneAntworten`), auf dem Mac fragt die App selbst. Entfernen: `bash mac/entfernen.sh` oder `installieren.ps1 -Entfernen`. Aktualisieren: `git pull`, dann denselben Befehl.

## Voraussetzungen

macOS 13 oder neuer (Apple-Chip oder Intel) oder Windows 11, dazu Claude Code im Terminal oder in der Claude-App. Außerdem Git und ein GitHub-Konto, das zu diesem privaten Repository eingeladen ist. Alles bleibt auf dem Rechner. Einzige Verbindung ins Netz ist auf dem Mac der Download von Electron beim Einrichten.
