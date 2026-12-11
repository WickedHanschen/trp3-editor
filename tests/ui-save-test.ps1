# End-to-end test of the GUI on the test copies: edit CU, save through the summary dialog, verify the file.
# Run with Windows PowerShell 5.1. Never touches the real WoW folders.
# Usage: ui-save-test.ps1 -Source <a totalRP3.lua to copy into testdata>
param([Parameter(Mandatory = $true)][string]$Source)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$app = Split-Path $PSScriptRoot -Parent
$td = Join-Path $app 'testdata\World of Warcraft'
$sv = Join-Path $td '_retail_\WTF\Account\TESTACCOUNT\SavedVariables'
$file = Join-Path $sv 'totalRP3.lua'
New-Item -ItemType Directory -Force $sv | Out-Null
Copy-Item -LiteralPath $Source $file -Force
Get-ChildItem $sv -Filter '*.bak' | Remove-Item
$before = [IO.File]::ReadAllBytes($file)

$A = [System.Windows.Automation.AutomationElement]
$TS = [System.Windows.Automation.TreeScope]
function Find($root, $name, $type, [int]$timeout = 10) {
    $conds = @(New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, $name))
    if ($type) { $conds += New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, $type) }
    $c = if ($conds.Count -gt 1) { New-Object System.Windows.Automation.AndCondition($conds) } else { $conds[0] }
    $end = (Get-Date).AddSeconds($timeout)
    while ((Get-Date) -lt $end) { $e = $root.FindFirst($TS::Descendants, $c); if ($e) { return $e }; Start-Sleep -Milliseconds 250 }
    throw "Non trovato: $name"
}
function FindWindow($name, [int]$timeout = 10) {
    $end = (Get-Date).AddSeconds($timeout)
    while ((Get-Date) -lt $end) {
        $c = New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, $name)
        $w = $A::RootElement.FindFirst($TS::Descendants, $c)
        if ($w) { return $w }
        Start-Sleep -Milliseconds 250
    }
    throw "Finestra non trovata: $name"
}
function Invoke($e) { $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
$CT = [System.Windows.Automation.ControlType]

$p = Start-Process -FilePath (Join-Path $app 'build\win-x64\TRP3 Editor.exe') -ArgumentList @('--settings', ('"' + (Join-Path $app 'testdata\settings.json') + '"')) -PassThru
try {
    $end = (Get-Date).AddSeconds(20)
    while ($p.MainWindowHandle -eq 0 -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 300; $p.Refresh() }
    $win = $A::FromHandle($p.MainWindowHandle)
    $tab = Find $win 'Character' $CT::TabItem
    $tab.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $cu = Find $win ('Currently ' + [char]0xB7 + ' CU') $CT::Edit
    $stamp = 'UI test ' + (Get-Date).ToString('HHmmss') + ' "quoted" ' + [char]0xE0 + [char]0xE8
    $cu.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($stamp)
    Start-Sleep -Milliseconds 500
    $save = Find $win 'Save' $CT::Button
    if (-not $save.Current.IsEnabled) { throw 'Save is not enabled' }
    Invoke $save
    $sum = FindWindow 'Review changes'
    Invoke (Find $sum 'Save' $CT::Button)
    $end = (Get-Date).AddSeconds(15); $ok = $null
    while (-not $ok -and (Get-Date) -lt $end) {
        # the editor's own message window: titled "TRP3 Editor", not the main window
        $c = New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, 'TRP3 Editor')), (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, $CT::Window)))
        foreach ($w in $A::RootElement.FindAll($TS::Descendants, $c)) { if ($w.Current.ProcessId -eq $p.Id -and $w.Current.NativeWindowHandle -ne [int]$p.MainWindowHandle) { $ok = $w } }
        Start-Sleep -Milliseconds 300
    }
    if (-not $ok) { throw 'Messaggio di conferma non trovato' }
    $txt = $ok.FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name } | Where-Object { $_ }
    Write-Host ('Messaggio: ' + (($txt -join ' | ') -replace "`r?`n", ' '))
    $ok.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    Start-Sleep -Milliseconds 500
    $win.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    if (-not $p.WaitForExit(10000)) { throw 'La finestra non si chiude' }
} finally { if (-not $p.HasExited) { $p.Kill() } }

$after = [IO.File]::ReadAllText($file, (New-Object System.Text.UTF8Encoding($false)))
$esc = '"' + ($stamp -replace '\\', '\\' -replace '"', '\"') + '"'
$baks = @(Get-ChildItem $sv -Filter '*.editor-*.bak')
Write-Host ('CU scritto nel file: ' + $after.Contains('["CU"] = ' + $esc + ','))
Write-Host ('Backup: ' + $baks.Count + ' ' + (($baks | ForEach-Object Name) -join ', '))
Write-Host ('Backup identico all''originale: ' + ([Linq.Enumerable]::SequenceEqual([byte[]][IO.File]::ReadAllBytes($baks[0].FullName), [byte[]]$before)))
$na = $after -split "`r`n"; $nb = ([Text.Encoding]::UTF8.GetString($before)) -split "`r`n"
$d = 0; for ($i = 0; $i -lt [Math]::Min($na.Count, $nb.Count); $i++) { if ($na[$i] -cne $nb[$i]) { $d++; Write-Host ("  riga {0}: {1}" -f ($i + 1), $na[$i].Substring(0, [Math]::Min(90, $na[$i].Length))) } }
Write-Host ("Righe diverse: $d (attese 2: CU e v); righe prima/dopo: $($nb.Count)/$($na.Count)")
