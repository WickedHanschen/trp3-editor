# Switches the theme from the Theme menu and the Light/Dark toggle (on a copy of the test settings), takes a screenshot of each theme
# and checks that the choice is saved and restored at the next start.
# Usage: ui-theme-test.ps1 -Out <folder for the screenshots>
param([Parameter(Mandatory = $true)][string]$Out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type -Namespace '' -Name Fg -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);'
$app = Split-Path $PSScriptRoot -Parent
$A = [System.Windows.Automation.AutomationElement]; $CT = [System.Windows.Automation.ControlType]; $TS = [System.Windows.Automation.TreeScope]
function Find($root, $name, $type) {
    for ($i = 0; $i -lt 50; $i++) {
        $c = New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, $name)), (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, $type)))
        $e = $root.FindFirst($TS::Descendants, $c); if ($e) { return $e }; Start-Sleep -Milliseconds 200
    }
    throw "Not found: $name"
}
function Shot($el, $file, [switch]$Front) {
    if ($Front) { [Fg]::SetForegroundWindow([IntPtr]$el.Current.NativeWindowHandle) | Out-Null; Start-Sleep -Milliseconds 600 }
    $r = $el.Current.BoundingRectangle
    $bmp = New-Object System.Drawing.Bitmap ([int]$r.Width), ([int]$r.Height)
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen([int]$r.X, [int]$r.Y, 0, 0, $bmp.Size); $g.Dispose()
    $bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
}
function Settings-Theme($f) { $j = Get-Content $f -Raw | ConvertFrom-Json; return $j.theme }

New-Item -ItemType Directory -Force $Out | Out-Null
$set = Join-Path $Out 'settings.json'
$src = Get-Content (Join-Path $app 'testdata\settings.json') -Raw | ConvertFrom-Json
$src.PSObject.Properties.Remove('theme')
if (-not [IO.Path]::IsPathRooted($src.wowRoot)) { $src.wowRoot = Join-Path (Join-Path $app 'testdata') $src.wowRoot }
[IO.File]::WriteAllText($set, ($src | ConvertTo-Json -Depth 5))
$exe = Join-Path $app 'build\win-x64\TRP3 Editor.exe'
function Start-App { $p = Start-Process -FilePath $exe -ArgumentList @('--settings', ('"' + $set + '"')) -PassThru; Start-Sleep -Seconds 3; return $p }

$p = Start-App
try {
    $win = $A::RootElement.FindFirst($TS::Children, (New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty, $p.Id)))
    $win.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).SetWindowVisualState('Normal')
    Write-Host ('Default theme saved before any choice: ' + [string](Settings-Theme $set))
    function Pick($name) {
        [Fg]::SetForegroundWindow([IntPtr]$win.Current.NativeWindowHandle) | Out-Null; Start-Sleep -Milliseconds 300   # an Avalonia menu closes at once if its window is not the active one
        (Find $win ('Theme ' + [char]0x25BE) $CT::Button).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Start-Sleep -Milliseconds 700
        if ($name -eq 'Death Knight') { Shot $win (Join-Path $Out 'menu-open.png') }
        (Find $A::RootElement $name $CT::MenuItem).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Start-Sleep -Milliseconds 900
    }
    function Mode($name) {
        (Find $win $name $CT::Button).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Start-Sleep -Milliseconds 900
    }
    function Report($what) {
        $j = Get-Content $set -Raw | ConvertFrom-Json
        $file = Join-Path $Out ('live-' + ($what -replace '[^A-Za-z]+', '-') + '.png'); Shot $win $file
        Write-Host ("$what -> saved theme = " + $j.theme + ' / ' + $j.themeMode + ', screenshot ' + (Split-Path $file -Leaf))
    }
    Pick 'Parchment';    Report 'Parchment (mode kept from Leather: dark)'
    Mode 'Light';        Report 'Light toggle'
    Pick 'Death Knight'; Report 'Death Knight (stays light)'
    Mode 'Dark';         Report 'Dark toggle'
    Pick 'Leather and gold'; Mode 'Light'; Report 'Leather and gold light'
    (Find $win ('Theme ' + [char]0x25BE) $CT::Button).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 700
    (Find $A::RootElement 'Arcane' $CT::MenuItem).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 700
}
finally { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }

$p = Start-App
try {
    $win = $A::RootElement.FindFirst($TS::Children, (New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty, $p.Id)))
    $file = Join-Path $Out 'restart-Arcane.png'; Shot $win $file -Front
    Write-Host ('After restart, saved theme = ' + (Settings-Theme $set) + ' / ' + ((Get-Content $set -Raw | ConvertFrom-Json).themeMode) + ' (screenshot ' + (Split-Path $file -Leaf) + ')')
}
finally { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
