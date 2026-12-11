# End-to-end GUI test on the test copies: "Characters and profiles", give the first listed character
# another profile, save, verify the file. Run with Windows PowerShell 5.1. Never touches the real WoW folders.
# Usage: ui-characters-test.ps1 -Source <a totalRP3.lua to copy into testdata>
param([Parameter(Mandatory = $true)][string]$Source)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$app = Split-Path $PSScriptRoot -Parent
$sv = Join-Path $app 'testdata\World of Warcraft\_retail_\WTF\Account\TESTACCOUNT\SavedVariables'
$file = Join-Path $sv 'totalRP3.lua'
New-Item -ItemType Directory -Force $sv | Out-Null
Copy-Item -LiteralPath $Source $file -Force
Get-ChildItem $sv -Filter '*.bak' | Remove-Item
$before = [IO.File]::ReadAllText($file)

$A = [System.Windows.Automation.AutomationElement]; $TS = [System.Windows.Automation.TreeScope]; $CT = [System.Windows.Automation.ControlType]
$All = [System.Windows.Automation.Condition]::TrueCondition
function Find($root, $name, $type, [int]$timeout = 10) {
    $c = New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, $name)), (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, $type)))
    $end = (Get-Date).AddSeconds($timeout)
    while ((Get-Date) -lt $end) { $e = $root.FindFirst($TS::Descendants, $c); if ($e) { return $e }; Start-Sleep -Milliseconds 250 }
    throw "Not found: $name"
}
function FindWindow($name) {
    $end = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $end) { $w = $A::RootElement.FindFirst($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, $name))); if ($w) { return $w }; Start-Sleep -Milliseconds 250 }
    throw "Window not found: $name"
}
function MsgBox($procId) {
    $end = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $end) {
        foreach ($w in $A::RootElement.FindAll($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, 'message')))) { if ($w.Current.ProcessId -eq $procId) { return $w } }
        Start-Sleep -Milliseconds 250
    }
    throw 'Message box not found'
}
function Texts($e) { (($e.FindAll($TS::Descendants, $All) | ForEach-Object { $_.Current.Name } | Where-Object { $_ }) -join ' | ') -replace "`r?`n", ' ' }
function Invoke($e) { $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
function InvokeModal($e) {
    $inv = $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
    $ps = [powershell]::Create(); [void]$ps.AddScript({ param($i) $i.Invoke() }).AddArgument($inv); [void]$ps.BeginInvoke()
}

$p = Start-Process -FilePath (Join-Path $app 'build\win-x64\TRP3 Editor.exe') -ArgumentList @('--settings', ('"' + (Join-Path $app 'testdata\settings.json') + '"')) -PassThru
try {
    $end = (Get-Date).AddSeconds(20)
    while ($p.MainWindowHandle -eq 0 -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 300; $p.Refresh() }
    $win = $A::FromHandle($p.MainWindowHandle)
    Start-Sleep -Seconds 2

    InvokeModal (Find $win ('Characters and profiles' + [char]0x2026) $CT::Button)
    $dw = FindWindow 'Characters and profiles'
    Start-Sleep -Milliseconds 500
    $combo = $dw.FindFirst($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, $CT::ComboBox)))
    $key = $combo.Current.Name -replace '^Profile of ', ''
    $old = $combo.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()[0].Current.Name
    $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep -Milliseconds 400
    $items = $combo.FindAll($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, $CT::ListItem)))
    $pick = $null; foreach ($it in $items) { if ($it.Current.Name -ne $old -and $it.Current.Name -notmatch '^\(') { $pick = $it; break } }
    $new = $pick.Current.Name
    $pick.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse(); Start-Sleep -Milliseconds 300
    Write-Host "Character: $key   $old -> $new"
    Invoke (Find $dw 'OK' $CT::Button)
    Start-Sleep -Seconds 1

    Invoke (Find $win 'Save' $CT::Button)
    $sum = FindWindow 'Review changes'
    Start-Sleep -Milliseconds 500
    Write-Host ('Summary: ' + ((Texts $sum) -replace '^.*?(Characters \|.{0,200}).*$', '$1'))
    Invoke (Find $sum 'Save' $CT::Button)
    $ok = MsgBox $p.Id
    Write-Host ('Result: ' + (Texts $ok))
    $ok.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    Start-Sleep -Milliseconds 500
    $win.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    if (-not $p.WaitForExit(10000)) { throw 'The window does not close' }
} finally { if (-not $p.HasExited) { $p.Kill() } }

$a = $before -split "`r`n"; $b = ([IO.File]::ReadAllText($file)) -split "`r`n"
$d = @(); for ($i = 0; $i -lt [Math]::Min($a.Count, $b.Count); $i++) { if ($a[$i] -cne $b[$i]) { $d += "  - $($a[$i])`n  + $($b[$i])   (line $($i + 1), under $($a[$i - 1]))" } }
Write-Host ('Lines changed: ' + $d.Count + '; lines before/after: ' + $a.Count + '/' + $b.Count)
$d | ForEach-Object { Write-Host $_ }
$baks = @(Get-ChildItem $sv -Filter '*.editor-*.bak')
Write-Host ('Backups: ' + $baks.Count + '; identical to the original: ' + ([IO.File]::ReadAllText($baks[0].FullName) -ceq $before))
