# Builds TRP3 Editor.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 [-Test]
#   -Test  also builds tests\SelfTest.exe (console self-test of the core logic)
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path "$fw\csc.exe")) { $fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$csc = Join-Path $fw 'csc.exe'
$wpf = Join-Path $fw 'WPF'
$out = Join-Path $root 'build'
New-Item -ItemType Directory -Force $out | Out-Null

# ---- application icon (PNG inside an .ico container)
$ico = Join-Path $out 'app.ico'
if (-not (Test-Path $ico)) {
    Add-Type -AssemblyName System.Drawing
    $size = 256
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $r = 48; $w = $size - 8
    $path.AddArc(4, 4, $r, $r, 180, 90); $path.AddArc($w - $r + 4, 4, $r, $r, 270, 90)
    $path.AddArc($w - $r + 4, $w - $r + 4, $r, $r, 0, 90); $path.AddArc(4, $w - $r + 4, $r, $r, 90, 90); $path.CloseFigure()
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush((New-Object System.Drawing.Point 0, 0), (New-Object System.Drawing.Point 0, $size), [System.Drawing.Color]::FromArgb(120, 30, 30), [System.Drawing.Color]::FromArgb(60, 12, 12))
    $g.FillPath($bg, $path)
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(232, 184, 74)), 10
    $g.DrawPath($pen, $path)
    $font = New-Object System.Drawing.Font 'Georgia', 118, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
    $sf = New-Object System.Drawing.StringFormat; $sf.Alignment = 'Center'; $sf.LineAlignment = 'Center'
    $g.DrawString('RP', $font, (New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(243, 220, 154))), (New-Object System.Drawing.RectangleF 0, 6, $size, $size), $sf)
    $g.Dispose()
    $ms = New-Object IO.MemoryStream; $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $png = $ms.ToArray()
    $bw = New-Object IO.BinaryWriter ([IO.File]::Create($ico))
    $bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]1)
    $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$png.Length); $bw.Write([uint32]22)
    $bw.Write($png); $bw.Close()
}

$refs = @(
    "$wpf\PresentationFramework.dll", "$wpf\PresentationCore.dll", "$wpf\WindowsBase.dll",
    "$fw\System.Xaml.dll", "$fw\System.dll", "$fw\System.Core.dll", "$fw\System.Web.Extensions.dll",
    "$fw\System.Windows.Forms.dll", "$fw\System.Drawing.dll"
) | ForEach-Object { "/reference:$_" }
$src = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { $_.FullName }
# optional fonts (SIL Open Font License): every .ttf in the fonts folder is embedded in the exe
$fontDir = Join-Path $root 'fonts'
$fontRes = @(); if (Test-Path $fontDir) { $fontRes = Get-ChildItem $fontDir -Filter *.ttf | ForEach-Object { "/resource:$($_.FullName),font.$($_.Name)" } }
$exe = Join-Path $out 'TRP3 Editor.exe'
& $csc /nologo /target:winexe /optimize+ /platform:anycpu /codepage:65001 "/win32icon:$ico" "/out:$exe" @refs @fontRes @src
if ($LASTEXITCODE -ne 0) { throw 'Compilazione fallita' }
Write-Host "OK: $exe"

if ($Test) {
    $core = @('Lua.cs', 'Core.cs', 'Checks.cs', 'Exchange.cs') | ForEach-Object { Join-Path $root "src\$_" }
    $t = Join-Path $out 'SelfTest.exe'
    & $csc /nologo /target:exe /optimize+ /codepage:65001 "/out:$t" "/reference:$fw\System.Web.Extensions.dll" "/reference:$fw\System.Core.dll" @core (Join-Path $root 'tests\SelfTest.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Compilazione del self-test fallita' }
    Write-Host "OK: $t"
}
