# End-to-end GUI test on the test copies: "Export all profiles", then "Import profiles" with that text,
# then Save. Run with Windows PowerShell 5.1. Never touches the real WoW folders.
# Usage: ui-exchange-test.ps1 -Source <a totalRP3.lua to copy into testdata> -Out <file for the exported text>
param([Parameter(Mandatory = $true)][string]$Source, [Parameter(Mandatory = $true)][string]$Out)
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
function Value($e) { $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value }
function SetText($e, $v) { $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($v) }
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

    # 1. export all
    InvokeModal (Find $win ('Export all profiles' + [char]0x2026) $CT::Button)
    $ew = FindWindow 'Export all profiles'
    Start-Sleep -Milliseconds 500
    $text = Value (Find $ew 'Export text' $CT::Edit)
    [IO.File]::WriteAllText($Out, $text, (New-Object Text.UTF8Encoding($false)))
    $n = ([regex]::Matches($text, '-----BEGIN ')).Count
    Write-Host ("Export window: " + ((Texts $ew) -replace '^(.{0,300}).*$', '$1'))
    Write-Host "Exported blocks: $n"
    Invoke (Find $ew 'Close' $CT::Button)
    Start-Sleep -Milliseconds 500

    # 2. import that text
    InvokeModal (Find $win ('Import profiles' + [char]0x2026) $CT::Button)
    $iw = FindWindow 'Import profiles'
    SetText (Find $iw 'Import text' $CT::Edit) $text
    Start-Sleep -Seconds 1
    $go = Find $iw ("Import $n profiles") $CT::Button
    Write-Host ("Import button: " + $go.Current.Name)
    Invoke $go
    $mb = MsgBox $p.Id
    Write-Host ('After import: ' + ((Texts $mb) -replace '^(.{0,200}).*$', '$1'))
    $mb.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    Start-Sleep -Milliseconds 800

    # 3. save
    Invoke (Find $win 'Save' $CT::Button)
    $sum = FindWindow 'Review changes'
    Start-Sleep -Milliseconds 500
    Invoke (Find $sum 'Save' $CT::Button)
    $ok = MsgBox $p.Id
    Write-Host ('Result: ' + (Texts $ok))
    $ok.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    Start-Sleep -Milliseconds 500
    $win.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    if (-not $p.WaitForExit(10000)) { throw 'The window does not close' }
} finally { if (-not $p.HasExited) { $p.Kill() } }

$after = [IO.File]::ReadAllText($file)
$cnt = { param($t) ([regex]::Matches($t, '\["profileName"\] = ')).Count }
Write-Host ('profileName lines before/after: ' + (& $cnt $before) + ' / ' + (& $cnt $after))
$baks = @(Get-ChildItem $sv -Filter '*.editor-*.bak')
Write-Host ('Backups: ' + $baks.Count + '; identical to the original: ' + ([IO.File]::ReadAllText($baks[0].FullName) -ceq $before))
