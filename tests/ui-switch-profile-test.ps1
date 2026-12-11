# Switches profile from the top-bar list several times, by mouse like a user (on testdata copies),
# and checks that no "Unexpected error" message appears. Run with Windows PowerShell 5.1.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type -Namespace W -Name M -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern void mouse_event(uint f, uint x, uint y, uint d, System.UIntPtr e);
[DllImport("user32.dll")] public static extern bool SetForegroundWindow(System.IntPtr h);
'@
$app = Split-Path $PSScriptRoot -Parent
$A = [System.Windows.Automation.AutomationElement]; $CT = [System.Windows.Automation.ControlType]; $TS = [System.Windows.Automation.TreeScope]
function Click($e) {
    $r = $e.Current.BoundingRectangle
    [void][W.M]::SetCursorPos([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2)); Start-Sleep -Milliseconds 150
    [W.M]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 60; [W.M]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero)
}
function Message($procId) {
    $c = New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, 'message')
    foreach ($w in $A::RootElement.FindAll($TS::Descendants, $c)) { if ($w.Current.ProcessId -eq $procId) { return $w } }
    return $null
}
$p = Start-Process -FilePath (Join-Path $app 'build\win-x64\TRP3 Editor.exe') -ArgumentList @('--settings', ('"' + (Join-Path $app 'testdata\settings.json') + '"')) -PassThru
$errors = 0
try {
    $end = (Get-Date).AddSeconds(20)
    while ($p.MainWindowHandle -eq 0 -and (Get-Date) -lt $end) { Start-Sleep -Milliseconds 300; $p.Refresh() }
    Start-Sleep -Seconds 2
    [void][W.M]::SetForegroundWindow($p.MainWindowHandle)
    $win = $A::FromHandle($p.MainWindowHandle)
    foreach ($n in 1..4) {
        $combo = $win.FindFirst($TS::Descendants, (New-Object System.Windows.Automation.AndCondition((New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, 'Profile')), (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, $CT::ComboBox)))))
        Click $combo; Start-Sleep -Milliseconds 700
        $items = @($A::RootElement.FindAll($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, $CT::ListItem))) | Where-Object { $_.Current.ProcessId -eq $p.Id })
        $pick = $items[[Math]::Min($n * 2, $items.Count - 1)]
        Write-Host ("Pick: " + $pick.Current.Name)
        Click $pick; Start-Sleep -Milliseconds 1200
        $m = Message $p.Id
        if ($m) { $errors++; Write-Host ('ERROR: ' + (($m.FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name } | Where-Object { $_ }) -join ' | ')); $m.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close(); Start-Sleep -Milliseconds 400 }
        $sel = $combo.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
        Write-Host ("Now selected: " + ($(if ($sel.Count) { $sel[0].Current.Name } else { '(none)' })))
    }
} finally { if (-not $p.HasExited) { $p.Kill() } }
$log = Join-Path $app 'testdata\error.log'
if (Test-Path $log) { $errors++; Write-Host 'error.log written:'; Get-Content $log -TotalCount 3 }
Write-Host ("Unexpected errors: " + $errors)
