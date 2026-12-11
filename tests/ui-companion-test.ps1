# End-to-end GUI test on the test copies: create a companion profile, change the roleplay style,
# write a profile note, save, verify the file. Run with Windows PowerShell 5.1. Never touches the real WoW folders.
# Usage: ui-companion-test.ps1 -Source <a totalRP3.lua to copy into testdata>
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
function SetText($e, $v) { $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($v) }
function Tab($name) { (Find $win $name $CT::TabItem).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 800 }
function Choose($combo, $item) {
    $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep -Milliseconds 400
    $it = $null
    foreach ($x in $combo.FindAll($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, $CT::ListItem)))) {
        if ($item -eq $null -or $x.Current.Name -eq $item) { $it = $x; break }
    }
    if (-not $it) { throw "Item not found: $item" }
    $name = $it.Current.Name
    $it.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse(); Start-Sleep -Milliseconds 400
    return $name
}

$p = Start-Process -FilePath (Join-Path $app 'build\win-x64\TRP3 Editor.exe') -ArgumentList @('--settings', ('"' + (Join-Path $app 'testdata\settings.json') + '"')) -PassThru
try {
    $end = (Get-Date).AddSeconds(20)
    while ($p.MainWindowHandle -eq 0 -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 300; $p.Refresh() }
    $win = $A::FromHandle($p.MainWindowHandle)
    Start-Sleep -Seconds 2

    # 1. new companion profile
    Invoke (Find $win 'Companions' $CT::Button); Start-Sleep -Milliseconds 800
    Invoke (Find $win ('New' + [char]0x2026) $CT::Button)
    $dlg = FindWindow 'New companion profile'
    SetText (Find $dlg 'Name of the new profile' $CT::Edit) 'Ember'
    Invoke (Find $dlg 'Create' $CT::Button); Start-Sleep -Seconds 1
    SetText (Find $win ([char]0x0054 + 'itle ' + [char]0x00B7 + ' TI') $CT::Edit) 'Loyal cat'
    Write-Host 'Companion created and title typed'
    Tab 'Links'
    $null = Choose (Find $win 'Companion type' $CT::ComboBox) 'Battle pet'
    SetText (Find $win 'Companion ID or name' $CT::Edit) 'Mr. Wiggles'
    Invoke (Find $win 'Link' $CT::Button); Start-Sleep -Milliseconds 800
    Write-Host ('Links tab shows: ' + ((Texts $win) -split ' \| ' | Where-Object { $_ -match 'Wiggles|Type the|whole number|Already|too long|No companion' }) -join ' / ')

    # 2. roleplay style of the current character profile
    Invoke (Find $win 'Characters' $CT::Button); Start-Sleep -Milliseconds 800
    Tab 'Glances & style'
    $picked = Choose (Find $win 'Accept character romance' $CT::ComboBox) 'Yes'
    Write-Host "Romance set to: $picked"

    # 3. a note of this profile
    Tab 'Notes'
    $target = Choose (Find $win 'Note about' $CT::ComboBox) $null
    Invoke (Find $win 'Add note' $CT::Button); Start-Sleep -Seconds 1
    SetText (Find $win ('Note about ' + $target) $CT::Edit) 'Met at the Lion''s Pride. Owes me a drink.'
    Write-Host "Note written about: $target"

    Invoke (Find $win 'Save' $CT::Button)
    $sum = FindWindow 'Review changes'
    Start-Sleep -Milliseconds 500
    Write-Host ('Summary: ' + ((Texts $sum) -replace '^(.{0,600}).*$', '$1'))
    Invoke (Find $sum 'Save' $CT::Button)
    $ok = MsgBox $p.Id
    Write-Host ('Result: ' + (Texts $ok))
    $ok.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    Start-Sleep -Milliseconds 500
    $win.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    if (-not $p.WaitForExit(10000)) { throw 'The window does not close' }
} finally { if (-not $p.HasExited) { $p.Kill() } }

$after = [IO.File]::ReadAllText($file)
$L = $after -split "`r`n"
$ci = [array]::IndexOf($L, 'TRP3_Companions = {'); $ce = [array]::IndexOf($L, 'TRP3_Configuration = {')
$comp = ($L[$ci..$ce] -join "`n")
Write-Host ('Companion in TRP3_Companions: ' + ($comp.Contains('["profileName"] = "Ember",') -and $comp.Contains('["TI"] = "Loyal cat",') -and $comp.Contains('["NA"] = "Ember",')))
Write-Host ('Battle pet linked: ' + $comp.Contains('["Mr. Wiggles"] = "BATTLE_PET",'))
Write-Host ('Romance = 1 (Yes) in a ST table: ' + ($after -match '\["ST"\] = \{\r\n(\[.+\r\n)*?\["4"\] = 1,'))
Write-Host ('Note saved: ' + $after.Contains('Met at the Lion''s Pride. Owes me a drink.'))
$baks = @(Get-ChildItem $sv -Filter '*.editor-*.bak')
Write-Host ('Backups: ' + $baks.Count + '; identical to the original: ' + ([IO.File]::ReadAllText($baks[0].FullName) -ceq $before))
$changed = 0; $a = $before -split "`r`n"; for ($i = 0; $i -lt [Math]::Min($a.Count, $L.Count); $i++) { if ($a[$i] -cne $L[$i]) { $changed++ } }
Write-Host ('Lines before/after: ' + $a.Count + '/' + $L.Count)
