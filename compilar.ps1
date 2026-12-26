# Compila Modo juego con el compilador que trae Windows. Resultado: ModoJuego.exe en esta carpeta.
$ErrorActionPreference = 'Stop'; Set-Location -LiteralPath $PSScriptRoot
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
if (-not (Test-Path icono.ico)) {
    Add-Type -AssemblyName System.Drawing
    $b = [Drawing.Bitmap]::new(256, 256); $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'
    $p = [Drawing.Drawing2D.GraphicsPath]::new(); $p.AddArc(8, 8, 90, 90, 180, 90); $p.AddArc(158, 8, 90, 90, 270, 90); $p.AddArc(158, 158, 90, 90, 0, 90); $p.AddArc(8, 158, 90, 90, 90, 90); $p.CloseFigure()
    $g.FillPath([Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(74, 222, 128)), $p)
    $g.FillPolygon([Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(14, 26, 19)), [Drawing.Point[]]@([Drawing.Point]::new(146, 36), [Drawing.Point]::new(70, 142), [Drawing.Point]::new(122, 142), [Drawing.Point]::new(108, 220), [Drawing.Point]::new(188, 108), [Drawing.Point]::new(134, 108)))
    $g.Dispose()
    $img = foreach ($t in 16, 32, 48, 256) { $m = [IO.MemoryStream]::new(); $r = [Drawing.Bitmap]::new($t, $t); $q = [Drawing.Graphics]::FromImage($r); $q.InterpolationMode = 'HighQualityBicubic'; $q.DrawImage($b, 0, 0, $t, $t); $q.Dispose(); $r.Save($m, [Drawing.Imaging.ImageFormat]::Png); , @($t, $m.ToArray()) }
    $o = [IO.MemoryStream]::new(); $w = [IO.BinaryWriter]::new($o); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$img.Count); $pos = 6 + 16 * $img.Count
    foreach ($i in $img) { $w.Write([byte]($i[0] % 256)); $w.Write([byte]($i[0] % 256)); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$i[1].Length); $w.Write([uint32]$pos); $pos += $i[1].Length }
    foreach ($i in $img) { $w.Write([byte[]]$i[1]) }; [IO.File]::WriteAllBytes("$PSScriptRoot\icono.ico", $o.ToArray())
}
& "$fw\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32icon:icono.ico /resource:Ventana.xaml,Ventana.xaml /resource:icono.ico,icono.ico /out:ModoJuego.exe `
    /lib:"$fw\WPF" /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:"$fw\System.Xaml.dll" /r:System.Windows.Forms.dll /r:System.Drawing.dll Motor.cs Programa.cs
if ($LASTEXITCODE -ne 0) { throw 'No ha compilado.' }
"Compilado: $((Get-Item ModoJuego.exe).Length / 1KB) KB"
