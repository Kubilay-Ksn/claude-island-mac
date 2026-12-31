# Baut "Claude Island.exe" neu. Braucht nichts außer Windows (.NET Framework ist eingebaut).
param([string]$Ziel = (Join-Path (Split-Path $PSScriptRoot) 'Claude Island.exe'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$ico = Join-Path $PSScriptRoot 'icon.ico'
if (-not (Test-Path $ico)) {
  $b = New-Object Drawing.Bitmap 256,256; $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'
  $p = New-Object Drawing.Drawing2D.GraphicsPath; $p.AddArc(8,68,120,120,90,180); $p.AddArc(128,68,120,120,270,180); $p.CloseFigure()
  $g.FillPath([Drawing.Brushes]::Black,$p); $g.DrawPath((New-Object Drawing.Pen ([Drawing.Color]::FromArgb(255,150,150,155)),8),$p)
  $r = New-Object Drawing.Pen ([Drawing.Color]::FromArgb(255,10,132,255)),18; $r.StartCap='Round'; $r.EndCap='Round'; $g.DrawArc($r,40,98,60,60,-90,250)
  $g.FillRectangle([Drawing.Brushes]::White,132,119,76,18); $g.Dispose()
  $m = New-Object IO.MemoryStream; $b.Save($m,[Drawing.Imaging.ImageFormat]::Png); $png = $m.ToArray()
  $w = New-Object IO.BinaryWriter ([IO.File]::Create($ico))
  $w.Write([uint16]0);$w.Write([uint16]1);$w.Write([uint16]1);$w.Write([byte]0);$w.Write([byte]0);$w.Write([byte]0);$w.Write([byte]0);$w.Write([uint16]1);$w.Write([uint16]32);$w.Write([uint32]$png.Length);$w.Write([uint32]22);$w.Write($png);$w.Close()
}
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = 'PresentationFramework','PresentationCore','WindowsBase' | ForEach-Object { "/r:$net\WPF\$_.dll" }
$refs += 'System.Xaml','System.Web.Extensions','System.Windows.Forms','System.Drawing','System.Core','System.Runtime','System.Runtime.WindowsRuntime','System.Runtime.InteropServices.WindowsRuntime','System.Numerics','System.Numerics.Vectors' | ForEach-Object { "/r:$net\$_.dll" }
# Beschreibungen der Windows-eigenen Glas-Funktionen, liegen auf jedem Windows 11
$refs += 'Windows.UI','Windows.Foundation','Windows.System','Windows.Graphics','Windows.ApplicationModel','Windows.Data' | ForEach-Object { "/r:$env:WINDIR\System32\WinMetadata\$_.winmd" }
& "$net\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe /platform:x64 "/win32icon:$ico" "/out:$Ziel" $refs (Join-Path $PSScriptRoot 'Daten.cs') (Join-Path $PSScriptRoot 'Kskn.cs') (Join-Path $PSScriptRoot 'Antwort.cs') (Join-Path $PSScriptRoot 'Projekt.cs') (Join-Path $PSScriptRoot 'Glas.cs') (Join-Path $PSScriptRoot 'Prisma.cs') (Join-Path $PSScriptRoot 'Extras.cs') (Join-Path $PSScriptRoot 'Tropfen.cs') (Join-Path $PSScriptRoot 'Island.cs')
if ($LASTEXITCODE) { throw 'Bauen fehlgeschlagen' }
"Fertig: $Ziel"
