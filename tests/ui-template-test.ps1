# Switches the About template from the GUI (on testdata copies) and checks that the template 3 editor appears and the profile becomes dirty.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$app = Split-Path $PSScriptRoot -Parent
$A = [System.Windows.Automation.AutomationElement]; $CT = [System.Windows.Automation.ControlType]; $TS = [System.Windows.Automation.TreeScope]
function Find($root, $name, $type) {
    for ($i = 0; $i -lt 50; $i++) {
        $c = New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, $name)), (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, $type)))
        $e = $root.FindFirst($TS::Descendants, $c); if ($e) { return $e }; Start-Sleep -Milliseconds 200
    }
    throw "Not found: $name"
}
$p = Start-Process -FilePath (Join-Path $app 'build\win-x64\TRP3 Editor.exe') -ArgumentList @('--settings', ('"' + (Join-Path $app 'testdata\settings.json') + '"')) -PassThru
try {
    Start-Sleep -Seconds 3
    $win = $A::RootElement.FindFirst($TS::Children, (New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty, $p.Id)))
    (Find $win 'About' $CT::TabItem).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Seconds 1
    $combo = Find $win ('Template ' + [char]0xB7 + ' TE') $CT::ComboBox
    $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep -Milliseconds 500
    $items = $combo.FindAll($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, $CT::ListItem)))
    $target = $null; foreach ($it in $items) { $pats = $it.GetSupportedPatterns() | ForEach-Object ProgrammaticName; Write-Host ('  item: ' + $it.Current.Name + ' [' + ($pats -join ',') + ']'); if ($it.Current.Name -like '3 =*' -or ($it.FindFirst($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, '3 = Appearance, personality, history'))))) { $target = $it } }
    if (-not $target) { throw 'Template 3 item not found' }
    $target.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Seconds 1.5
    $ph = Find $win ('Appearance ' + [char]0xB7 + ' PH') $CT::Text
    Write-Host ('Template 3 editor shown: ' + [bool]$ph)
    $dirty = Find $win '1 profile with unsaved changes' $CT::Text
    Write-Host ('Profile marked as changed: ' + [bool]$dirty)
    $tx = Find $win 'Appearance text' $CT::Edit
    $tx.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('typed from the UI test')
    Start-Sleep -Milliseconds 800
    Write-Host ('Appearance text typed: ' + ($tx.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value -eq 'typed from the UI test'))
}
finally { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
