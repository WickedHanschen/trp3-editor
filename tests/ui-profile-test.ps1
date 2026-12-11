# End-to-end GUI test on the test copies: duplicate the current profile, delete the original, save, verify the file.
# Run with Windows PowerShell 5.1. Never touches the real WoW folders.
# Usage: ui-profile-test.ps1 -Source <a totalRP3.lua to copy into testdata>
param([Parameter(Mandatory = $true)][string]$Source)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type -Namespace W -Name U -MemberDefinition @'
[DllImport("user32.dll")] public static extern IntPtr GetDlgItem(IntPtr hDlg, int id);
[DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
'@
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
        foreach ($w in $A::RootElement.FindAll($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::ClassNameProperty, '#32770')))) { if ($w.Current.ProcessId -eq $procId) { return $w } }
        Start-Sleep -Milliseconds 250
    }
    throw 'Message box not found'
}
function Texts($e) { (($e.FindAll($TS::Descendants, $All) | ForEach-Object { $_.Current.Name } | Where-Object { $_ }) -join ' | ') -replace "`r?`n", ' ' }
function Invoke($e) { $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }

$p = Start-Process -FilePath (Join-Path $app 'build\win-x64\TRP3 Editor.exe') -ArgumentList @('--settings', ('"' + (Join-Path $app 'testdata\settings.json') + '"')) -PassThru
try {
    $end = (Get-Date).AddSeconds(20)
    while ($p.MainWindowHandle -eq 0 -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 300; $p.Refresh() }
    $win = $A::FromHandle($p.MainWindowHandle)
    Start-Sleep -Seconds 2
    $combo = $win.FindAll($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, $CT::ComboBox)))[1]
    $sel = $combo.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()[0].Current.Name
    $orig = ($sel -split ('  ' + [char]0x2014))[0].Trim()
    Write-Host "Current profile: $orig"

    Invoke (Find $win ('Duplicate profile' + [char]0x2026) $CT::Button)
    $dlg = FindWindow 'Duplicate profile'
    $copyName = (Find $dlg 'Name of the new profile' $CT::Edit).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
    Write-Host "Proposed copy name: $copyName"
    Invoke (Find $dlg 'Create' $CT::Button)
    Start-Sleep -Seconds 1

    (Find $win 'Checks' $CT::TabItem).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Seconds 1
    Invoke (Find $win $orig $CT::Hyperlink)
    Start-Sleep -Seconds 1

    # the confirmation is modal: click in a background runspace, then press Yes in the message box
    $inv = (Find $win ('Delete profile' + [char]0x2026) $CT::Button).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
    $ps = [powershell]::Create(); [void]$ps.AddScript({ param($i) $i.Invoke() }).AddArgument($inv); [void]$ps.BeginInvoke()
    $mb = MsgBox $p.Id
    Write-Host ('Confirmation: ' + (Texts $mb))
    [void][W.U]::SendMessage([W.U]::GetDlgItem([IntPtr]$mb.Current.NativeWindowHandle, 6), 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero)   # BM_CLICK on IDYES
    Start-Sleep -Seconds 1
    Write-Host ('Marked for deletion: ' + [bool](Find $win 'This profile will be deleted when you save.' $CT::Text))

    Invoke (Find $win 'Save' $CT::Button)
    $sum = FindWindow 'Review changes'
    Start-Sleep -Milliseconds 500
    Write-Host ('Summary: ' + ((Texts $sum) -replace '^(.{0,400}).*$', '$1'))
    Invoke (Find $sum 'Save' $CT::Button)
    $ok = MsgBox $p.Id
    Write-Host ('Result: ' + (Texts $ok))
    $ok.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    Start-Sleep -Milliseconds 500
    $win.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    if (-not $p.WaitForExit(10000)) { throw 'The window does not close' }
} finally { if (-not $p.HasExited) { $p.Kill() } }

$after = [IO.File]::ReadAllText($file)
function NameCount($t, $n) { ([regex]::Matches($t, [regex]::Escape('["profileName"] = "' + $n + '",'))).Count }
Write-Host ("Original '$orig' in file: before " + (NameCount $before $orig) + ", after " + (NameCount $after $orig))
Write-Host ("Copy '$copyName' in file after: " + (NameCount $after $copyName))
$baks = @(Get-ChildItem $sv -Filter '*.editor-*.bak')
Write-Host ('Backups: ' + $baks.Count + '; identical to the original: ' + ([IO.File]::ReadAllText($baks[0].FullName) -ceq $before))
