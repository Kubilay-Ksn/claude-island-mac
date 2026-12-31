# Läuft auf einem echten Windows (GitHub): einrichten, Sitzung vorspielen, antworten, entfernen.
$aus = Join-Path $PWD 'ergebnis'; New-Item -ItemType Directory -Force $aus | Out-Null; $script:fehler = 0
function Ok($n, [bool]$b) { if ($b) { $z = "OK    $n" } else { $z = "FEHLT $n"; $script:fehler = 1 }; $z; Add-Content "$aus/ergebnis.txt" $z -Encoding UTF8 }
$c = Join-Path $env:USERPROFILE '.claude'; $s = "$c\settings.json"; New-Item -ItemType Directory -Force $c | Out-Null
[IO.File]::WriteAllText($s, '{"model":"opus","permissions":{"allow":["Bash(ls:*)"]},"hooks":{"Stop":[{"hooks":[{"type":"command","command":"größe"}]}]}}')
powershell -ExecutionPolicy Bypass -File windows\installieren.ps1 *>&1 | Tee-Object "$aus/einrichten.txt"
$exe = "$env:LOCALAPPDATA\Claude Island\Claude Island.exe"; Start-Sleep 4
Ok 'exe gebaut' (Test-Path $exe); Ok 'Version überall gleich' ((Get-Content windows\Extras.cs -Raw) -like "*Nummer = `"$((Get-Content version.txt -Raw).Trim())`"*"); Ok 'läuft' ([bool](Get-Process 'Claude Island' -ErrorAction SilentlyContinue))
powershell -ExecutionPolicy Bypass -File windows\installieren.ps1 *>&1 | Out-Null      # zweites Mal darf nichts verdoppeln
$o = [IO.File]::ReadAllText($s) | ConvertFrom-Json; Copy-Item $s "$aus/settings.json"
Ok 'Hook genau einmal, Rest erhalten' ($o.hooks.PermissionRequest.Count -eq 1 -and $o.hooks.PermissionRequest[0].hooks[0].command -eq $exe -and $o.hooks.PermissionRequest[0].hooks[0].args[0] -eq '--hook' -and $o.model -eq 'opus' -and $o.permissions.allow[0] -eq 'Bash(ls:*)' -and $o.hooks.Stop[0].hooks[0].command -eq 'größe')
# Server-Windows hat Animationen aus, für den Test einschalten
(Add-Type -PassThru -Name Spi -Namespace T -MemberDefinition '[DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint a, uint b, IntPtr c, uint d);')::SystemParametersInfo(0x1043, 0, [IntPtr]1, 3) | Out-Null
# Eigene Instanz mit vorgespielter Sitzung
$w = "$env:TEMP\insel"; $d = "$w\debug"; New-Item -ItemType Directory -Force "$w\sessions", "$w\projects\p", $d | Out-Null
$p = Start-Process $exe "--wurzel `"$w`" --debug `"$d`" --pipe probe" -PassThru; $sp = $PID
function Sitz($st) { [IO.File]::WriteAllText("$w\sessions\1.json", "{`"pid`":$sp,`"sessionId`":`"abc`",`"hostSessionId`":`"local_abc0`",`"status`":`"$st`",`"waitingFor`":`"permission prompt`",`"statusUpdatedAt`":$([DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() - 2000),`"entrypoint`":`"cli`"}") }
[IO.File]::WriteAllText("$w\projects\p\abc.jsonl", "{`"type`":`"user`",`"message`":{`"content`":`"Seite bauen`"}}`n{`"type`":`"assistant`",`"message`":{`"content`":[{`"type`":`"tool_use`",`"id`":`"t2`",`"name`":`"Bash`",`"input`":{`"command`":`"npm test`"}}]}}`n")
Sitz busy; Start-Sleep 4
[IO.File]::WriteAllText("$w\q.json", '{"session_id":"abc","tool_name":"Bash","tool_input":{"command":"npm test"}}')
$h = Start-Process cmd "/c type `"$w\q.json`" | `"$exe`" --hook --pipe probe > `"$w\a.txt`"" -PassThru -WindowStyle Hidden
Start-Sleep 1; Sitz waiting; Start-Sleep 3; [IO.File]::WriteAllText("$d\antwort", 'nein'); Start-Sleep 3
Ok 'Prism Wrap ist Standard' ((Get-Content "$d\log.txt" -Raw) -like '*GLASWAHL Prisma*'); Ok 'Antwort kommt bei Claude an' ((Get-Content "$w\a.txt" -Raw) -like '*"behavior":"deny"*')
# Prisma-Glas vor buntem Grund: Menü auf, Kante liest den Bildschirm ohne die Island selbst
Stop-Process $p.Id -Force; Start-Sleep 1; [IO.File]::WriteAllText("$d\einstellungen.json", '{"ton":false,"prisma":true,"lage":0.5}')
$neu = [DateTime]::UtcNow; [IO.File]::WriteAllText("$w\.claude.json", "{`"cachedUsageUtilization`":{`"fetchedAtMs`":$([DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()),`"utilization`":{`"five_hour`":{`"utilization`":42,`"resets_at`":`"$($neu.AddHours(2).ToString('o'))`"},`"seven_day`":{`"utilization`":17.5,`"resets_at`":`"$($neu.AddDays(3).ToString('o'))`"}}}}")
$bunt = Start-Process powershell "-ExecutionPolicy Bypass -File test\bunt.ps1" -PassThru -WindowStyle Hidden; Start-Sleep 6
Sitz busy; $p = Start-Process $exe "--wurzel `"$w`" --debug `"$d`" --pipe probe --tropfen" -PassThru; Start-Sleep 12
[IO.File]::WriteAllText("$d\menue", ''); Start-Sleep 5; [IO.File]::WriteAllText("$d\mehr", ''); Start-Sleep 4; [IO.File]::WriteAllText("$d\hover", ''); Start-Sleep 16; $l = Get-Content "$d\log.txt" -Raw
Ok 'Prisma-Glas läuft' ($l -like '*PRISMA an True*' -and $l -notlike '*PRISMA aus*'); Ok 'Menü öffnet sich' ($l -like '*MODUS Menue*')
# Zusätze: Limit, Schnellauftrag, Kurzfassung, Tagesrückblick, Fokus
Ok 'Limit gelesen' ($l -like '*LIMIT 42*')
[IO.File]::WriteAllText("$d\schnell", ''); Start-Sleep 4; [IO.File]::WriteAllText("$d\enter", ''); for ($i = 0; $i -lt 10; $i++) { Start-Sleep 1; $l = Get-Content "$d\log.txt" -Raw; if ($l -like '*AUFTRAG *') { break } }; "Schnellauftrag nach $($i + 1) s"; if ($i -eq 10) { Get-ChildItem $d | ForEach-Object Name; Get-Content "$d\log.txt" -Tail 25 }
Ok 'Schnellauftrag wird zum Link' ($l -like '*AUFTRAG claude://code/new?q=R%C3%A4um%20den%20Download-Ordner%20auf%20%26%20sag*')
[IO.File]::AppendAllText("$w\projects\p\abc.jsonl", "{`"type`":`"assistant`",`"message`":{`"content`":[{`"type`":`"text`",`"text`":`"## Ergebnis`\n`\nDie Seite steht und 3.5 MB Bilder sind drin. Alle Tests laufen durch. Dritter Satz.`"}]}}`n")
Sitz idle; Start-Sleep 14; $h = Get-Content "$d\ungelesen.json" -Raw -Encoding UTF8; Ok 'Kurzfassung hat zwei Sätze' ($h -like '*"kurz":"Die Seite steht und 3.5 MB Bilder sind drin. Alle Tests laufen durch."*')
[IO.File]::WriteAllText("$d\heute", ''); Start-Sleep 4; Ok 'Tagesrückblick zählt' ((Get-Content "$d\heute.json" -Raw -Encoding UTF8) -like '*"titel":"Seite bauen"*')
# Ziehen: Island und Glas müssen in jedem Moment gleich weit gerückt sein
[IO.File]::WriteAllText("$d\ziehen", ''); Start-Sleep 4; $l = Get-Content "$d\log.txt" -Raw; Ok 'Glas und Schrift bleiben beim Ziehen zusammen' ($l -match 'ZIEHEN gr\S+ Abstand 0 Punkte, L\S+ je Zug ([\d.]+) ms' -and [double]::Parse($Matches[1], [Globalization.CultureInfo]::InvariantCulture) -lt 2)
# Notch: Mitte, linke Ecke, rechte Ecke, jeweils mit Menü oder Liste
foreach ($st in '2 0.5', '2 0', '2 1') { [IO.File]::WriteAllText("$d\stil", $st); Start-Sleep 3 }
Remove-Item "$d\hover" -ErrorAction SilentlyContinue; Start-Sleep 2; foreach ($st in '2 0.5', '2 0', '2 1') { [IO.File]::WriteAllText("$d\stil", $st); Start-Sleep 3 }
[IO.File]::WriteAllText("$d\menue", ''); Start-Sleep 3; [IO.File]::WriteAllText("$d\stil", '2 0.5'); Start-Sleep 2; $l = Get-Content "$d\log.txt" -Raw; Ok 'Notch läuft' ($l -like '*GLASWAHL Notch*' -and -not $p.HasExited)
[IO.File]::WriteAllText("$d\beenden", ''); Start-Sleep 5; $l = Get-Content "$d\log.txt" -Raw
Ok 'Tropfen beim Start und Platsch beim Beenden' ($l -match 'TROPFEN Start \d\d+ Bilder in [\d.,]+ s \r' -and $l -match 'TROPFEN Ende \d\d+ Bilder in [\d.,]+ s \r' -and $p.HasExited)
# Mit Claude auf und zu: Der Wächter öffnet die Island, sie schließt sich selbst, der Wächter bleibt
function Alle([bool]$wache) { @(Get-CimInstance Win32_Process -Filter "Name='Claude Island.exe'" | Where-Object { $_.CommandLine -like "*$w*" -and ($_.CommandLine -like '*--waechter*') -eq $wache }).Count }
function Bis([scriptblock]$b, [int]$n) { for ($i = 0; $i -lt $n; $i++) { if (& $b) { return $true }; Start-Sleep 1 }; return $false }
Remove-Item "$w\sessions\*", "$d\hover" -ErrorAction SilentlyContinue; Start-Process $exe "--wurzel `"$w`" --debug `"$d`" --pipe probe --mitclaude --waechter"; Start-Sleep 4
$ruhig = (Alle $false) -eq 0; Sitz idle; $auf = Bis { (Alle $false) -eq 1 } 10; Start-Sleep 5; Remove-Item "$w\sessions\*"; $zu = Bis { (Alle $false) -eq 0 } 25; $wach = (Alle $true) -eq 1
[IO.File]::WriteAllText("$w\claude-app", ''); $auf2 = Bis { (Alle $false) -eq 1 } 10; Start-Sleep 5; [IO.File]::WriteAllText("$d\beenden", ''); $zu2 = Bis { (Alle $false) -eq 0 } 15; Start-Sleep 6; $bleibt = (Alle $false) -eq 0
Ok "geht mit Claude auf und zu ($ruhig $auf $zu $wach $auf2 $zu2)" ($ruhig -and $auf -and $zu -and $wach -and $auf2 -and $zu2); Ok 'von Hand beendet bleibt zu' $bleibt
$e = Get-Content "$d\einstellungen.json" -Raw; if ($e -like '*"mitclaude"*') { $e = $e -replace '"mitclaude":true', '"mitclaude":false' } else { $e = $e.TrimEnd().TrimEnd('}') + ',"mitclaude":false}' }; [IO.File]::WriteAllText("$d\einstellungen.json", $e); Ok 'Schalter aus beendet den Wächter' (Bis { (Alle $true) -eq 0 } 8)
Stop-Process $bunt.Id -Force -ErrorAction SilentlyContinue
Copy-Item "$d\*" $aus -Force -ErrorAction SilentlyContinue; Stop-Process $p.Id -Force -ErrorAction SilentlyContinue
# Update auf Klick, hier aus dem Zweig des Tests statt aus main
if ($env:GITHUB_REF -like 'refs/heads/*') {
  $vor = (Get-Item $exe).LastWriteTimeUtc; Remove-Item "$d\hover", "$d\log.txt" -ErrorAction SilentlyContinue
  $p = Start-Process $exe "--wurzel `"$w`" --debug `"$d`" --pipe probe --zweig $($env:GITHUB_REF.Substring(5))" -PassThru; Start-Sleep 3; [IO.File]::WriteAllText("$d\update", '')
  for ($i = 0; $i -lt 40 -and (Get-Item $exe -ErrorAction SilentlyContinue).LastWriteTimeUtc -eq $vor; $i++) { Start-Sleep 1 }; Start-Sleep 3
  Ok 'Update tauscht die Island und startet sie' ((Get-Item $exe).LastWriteTimeUtc -gt $vor -and [bool](Get-Process 'Claude Island' -ErrorAction SilentlyContinue)); Copy-Item "$d\log.txt" "$aus/log-update.txt"
}
powershell -ExecutionPolicy Bypass -File windows\installieren.ps1 -Entfernen *>&1 | Tee-Object "$aus/entfernen.txt"
$o = [IO.File]::ReadAllText($s) | ConvertFrom-Json; Ok 'sauber entfernt' (-not (Test-Path $exe) -and -not $o.hooks.PSObject.Properties['PermissionRequest'] -and $o.hooks.Stop.Count -eq 1)
exit $script:fehler
