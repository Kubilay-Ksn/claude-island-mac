# Bunter, bewegter Hintergrund für den Test des Prisma-Glases
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$f = New-Object Windows.Forms.Form -Property @{ FormBorderStyle = 'None'; WindowState = 'Maximized'; ShowInTaskbar = $false }
$b = New-Object Drawing.Bitmap 1920, 1080; $g = [Drawing.Graphics]::FromImage($b)
$v = New-Object Drawing.Drawing2D.LinearGradientBrush (New-Object Drawing.Rectangle 0, 0, 1920, 500), ([Drawing.Color]::Black), ([Drawing.Color]::Black), 20
$m = New-Object Drawing.Drawing2D.ColorBlend 5; $m.Colors = 'MidnightBlue', 'DeepPink', 'Orange', 'White', 'SeaGreen' | ForEach-Object { [Drawing.Color]::FromName($_) }; $m.Positions = 0, .3, .5, .62, 1; $v.InterpolationColors = $m
$g.FillRectangle($v, 0, 0, 1920, 1080); $s = New-Object Drawing.Font 'Segoe UI', 13
for ($i = 0; $i -lt 30; $i++) { $g.DrawString('Ein Text im Fenster dahinter, Zeile ' + $i + ' und noch etwas mehr davon', $s, [Drawing.Brushes]::Black, 380, 6 + 34 * $i) }
$f.BackgroundImage = $b; [Windows.Forms.Application]::Run($f)
