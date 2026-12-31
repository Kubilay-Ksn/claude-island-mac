# Richtet Claude Island unter Windows ein: baut die exe mit Bordmitteln, Autostart, Antworten per Knopf (Hook), startet sie.
#   -OhneAntworten   keinen Hook in die Claude-Einstellungen eintragen
#   -Entfernen       alles wieder entfernen
param([switch]$OhneAntworten, [switch]$Entfernen, [switch]$NichtStarten)
$ErrorActionPreference = 'Stop'
$ordner = Join-Path $env:LOCALAPPDATA 'Claude Island'; $exe = Join-Path $ordner 'Claude Island.exe'
$lnk = Join-Path ([Environment]::GetFolderPath('Startup')) 'Claude Island.lnk'
$claude = if ($env:CLAUDE_CONFIG_DIR) { $env:CLAUDE_CONFIG_DIR } else { Join-Path $env:USERPROFILE '.claude' }
$datei = Join-Path $claude 'settings.json'

function Unser($h) { $h.command -like '*Claude Island.exe*' }
# Ändert nur unseren Eintrag. Ist die Datei nicht lesbar, bleibt sie, wie sie ist.
function Setze-Hook([bool]$an) {
  $o = New-Object PSObject
  if (Test-Path $datei) { $t = [IO.File]::ReadAllText($datei); if ($t.Trim()) { $o = $t | ConvertFrom-Json } } elseif (-not $an) { return }
  if (-not $o.PSObject.Properties['hooks']) { if (-not $an) { return }; $o | Add-Member hooks (New-Object PSObject) }
  $alle = @(); if ($o.hooks.PSObject.Properties['PermissionRequest']) { $alle = @($o.hooks.PermissionRequest) }
  if ($an -and @($alle | Where-Object { $_.hooks | Where-Object { Unser $_ } }).Count) {
    if (@($alle.hooks | Where-Object { $_.command -eq $exe }).Count) { return }
  }
  $neu = @(foreach ($g in $alle) { $rest = @($g.hooks | Where-Object { -not (Unser $_) }); if ($rest.Count) { $g.hooks = $rest; $g } })
  if ($an) { $neu += [pscustomobject]@{ hooks = @([pscustomobject]@{ type = 'command'; command = $exe; args = @('--hook'); timeout = 600 }) } }
  if ($neu.Count) { $o.hooks | Add-Member -Force PermissionRequest $neu } else { $o.hooks.PSObject.Properties.Remove('PermissionRequest') }
  if (-not @($o.hooks.PSObject.Properties).Count) { $o.PSObject.Properties.Remove('hooks') }
  New-Item -ItemType Directory -Force $claude | Out-Null
  if (Test-Path $datei) { Copy-Item $datei "$datei.vor-claude-island" -Force }
  [IO.File]::WriteAllText($datei, ($o | ConvertTo-Json -Depth 100), (New-Object Text.UTF8Encoding $false))
}

function Beende { Get-Process 'Claude Island' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force; Start-Sleep -Milliseconds 700 }
if ($Entfernen) {
  Beende
  Setze-Hook $false; if (Test-Path $lnk) { Remove-Item $lnk }
  Start-Sleep 1; if (Test-Path $ordner) { Remove-Item $ordner -Recurse -Force }
  'OK: Claude Island ist entfernt.'; return
}
if ([Environment]::OSVersion.Version.Build -lt 22000) { throw 'Claude Island braucht Windows 11.' }
New-Item -ItemType Directory -Force $ordner | Out-Null
# Erst bauen, dann tauschen: Schlägt etwas fehl, läuft die alte Fassung weiter
& (Join-Path $PSScriptRoot 'bauen.ps1') -Ziel "$exe.neu" | Out-Null
Beende; Move-Item "$exe.neu" $exe -Force
$l = (New-Object -ComObject WScript.Shell).CreateShortcut($lnk); $l.TargetPath = $exe; $l.Arguments = '--anmeldung'; $l.WorkingDirectory = $ordner; $l.Save()
$hook = 'Antworten per Knopf: an.'
if ($OhneAntworten) { $hook = 'Antworten per Knopf: aus.' } else { try { Setze-Hook $true } catch { $hook = "Antworten per Knopf: aus, settings.json war nicht lesbar ($($_.Exception.Message))." } }
if (-not $NichtStarten) { Start-Process $exe }
"OK: Claude Island läuft und geht ab jetzt mit Claude auf und zu (abschaltbar im Menü unter Mehr). $hook"
