# Läuft auf einem echten Windows (GitHub): einrichten, Sitzung vorspielen, antworten, entfernen.
$aus = Join-Path $PWD 'ergebnis'; New-Item -ItemType Directory -Force $aus | Out-Null; $script:fehler = 0
function Ok($n, [bool]$b) { if ($b) { $z = "OK    $n" } else { $z = "FEHLT $n"; $script:fehler = 1 }; $z; Add-Content "$aus/ergebnis.txt" $z -Encoding UTF8 }
$c = Join-Path $env:USERPROFILE '.claude'; $s = "$c\settings.json"; New-Item -ItemType Directory -Force $c | Out-Null
[IO.File]::WriteAllText($s, '{"model":"opus","permissions":{"allow":["Bash(ls:*)"]},"hooks":{"Stop":[{"hooks":[{"type":"command","command":"größe"}]}]}}')
powershell -ExecutionPolicy Bypass -File windows\installieren.ps1 *>&1 | Tee-Object "$aus/einrichten.txt"
$exe = "$env:LOCALAPPDATA\Claude Island\Claude Island.exe"; Start-Sleep 4
Ok 'exe gebaut' (Test-Path $exe); Ok 'läuft' ([bool](Get-Process 'Claude Island' -ErrorAction SilentlyContinue))
powershell -ExecutionPolicy Bypass -File windows\installieren.ps1 *>&1 | Out-Null      # zweites Mal darf nichts verdoppeln
$o = [IO.File]::ReadAllText($s) | ConvertFrom-Json; Copy-Item $s "$aus/settings.json"
Ok 'Hook genau einmal, Rest erhalten' ($o.hooks.PermissionRequest.Count -eq 1 -and $o.hooks.PermissionRequest[0].hooks[0].command -eq $exe -and $o.hooks.PermissionRequest[0].hooks[0].args[0] -eq '--hook' -and $o.model -eq 'opus' -and $o.permissions.allow[0] -eq 'Bash(ls:*)' -and $o.hooks.Stop[0].hooks[0].command -eq 'größe')
# Eigene Instanz mit vorgespielter Sitzung
$w = "$env:TEMP\insel"; $d = "$w\debug"; New-Item -ItemType Directory -Force "$w\sessions", "$w\projects\p", $d | Out-Null
$p = Start-Process $exe "--wurzel `"$w`" --debug `"$d`" --pipe probe" -PassThru; $sp = $PID
function Sitz($st) { [IO.File]::WriteAllText("$w\sessions\1.json", "{`"pid`":$sp,`"sessionId`":`"abc`",`"status`":`"$st`",`"waitingFor`":`"permission prompt`",`"statusUpdatedAt`":$([DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() - 2000),`"entrypoint`":`"cli`"}") }
[IO.File]::WriteAllText("$w\projects\p\abc.jsonl", "{`"type`":`"user`",`"message`":{`"content`":`"Seite bauen`"}}`n{`"type`":`"assistant`",`"message`":{`"content`":[{`"type`":`"tool_use`",`"id`":`"t2`",`"name`":`"Bash`",`"input`":{`"command`":`"npm test`"}}]}}`n")
Sitz busy; Start-Sleep 4
[IO.File]::WriteAllText("$w\q.json", '{"session_id":"abc","tool_name":"Bash","tool_input":{"command":"npm test"}}')
$h = Start-Process cmd "/c type `"$w\q.json`" | `"$exe`" --hook --pipe probe > `"$w\a.txt`"" -PassThru -WindowStyle Hidden
Start-Sleep 1; Sitz waiting; Start-Sleep 3; [IO.File]::WriteAllText("$d\antwort", 'nein'); Start-Sleep 3
Ok 'Antwort kommt bei Claude an' ((Get-Content "$w\a.txt" -Raw) -like '*"behavior":"deny"*')
# Prisma-Glas vor buntem Grund: Menü auf, Kante liest den Bildschirm ohne die Island selbst
Stop-Process $p.Id -Force; Start-Sleep 1; [IO.File]::WriteAllText("$d\einstellungen.json", '{"ton":false,"prisma":true,"lage":0.5}')
$bunt = Start-Process powershell "-ExecutionPolicy Bypass -File test\bunt.ps1" -PassThru -WindowStyle Hidden; Start-Sleep 6
Sitz busy; $p = Start-Process $exe "--wurzel `"$w`" --debug `"$d`" --pipe probe" -PassThru; Start-Sleep 8
[IO.File]::WriteAllText("$d\menue", ''); Start-Sleep 5; [IO.File]::WriteAllText("$d\hover", ''); Start-Sleep 16; $l = Get-Content "$d\log.txt" -Raw
Ok 'Prisma-Glas läuft' ($l -like '*PRISMA an True*' -and $l -notlike '*PRISMA aus*'); Ok 'Menü öffnet sich' ($l -like '*MODUS Menue*')
Stop-Process $bunt.Id -Force -ErrorAction SilentlyContinue
Copy-Item "$d\*" $aus -Force -ErrorAction SilentlyContinue; Stop-Process $p.Id -Force -ErrorAction SilentlyContinue
powershell -ExecutionPolicy Bypass -File windows\installieren.ps1 -Entfernen *>&1 | Tee-Object "$aus/entfernen.txt"
$o = [IO.File]::ReadAllText($s) | ConvertFrom-Json; Ok 'sauber entfernt' (-not (Test-Path $exe) -and -not $o.hooks.PSObject.Properties['PermissionRequest'] -and $o.hooks.Stop.Count -eq 1)
exit $script:fehler
