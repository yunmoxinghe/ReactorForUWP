# External UIA probe (no in-app instrumentation): dump the full automation tree
# of the Reactor template before/after navigating to Settings, so we can tell
# whether the BreadcrumbBar control exists, where it sits, and whether its
# item has a name. Kept as a measurement script per the Phase 1 closeout rules.
param(
    [string]$PackageName = 'Microsoft.UI.Reactor.UwpTemplate',
    [string]$ProcessName = 'UwpTemplateReactor',
    # 两臂默认窗口尺寸不同（官方 750x617 / Reactor 1200x948），会改变内容区宽度、
    # 进而改变 SettingsCard 的 header/content 排布。给非零值即归一化到同一几何。
    [int]$WindowW = 0,
    [int]$WindowH = 0,
    [int]$WindowX = 100,
    [int]$WindowY = 100
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

if (-not ('BCWin' -as [type])) {
    Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class BCWin {
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
}
"@
}

Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 400
$pkg = Get-AppxPackage -Name $PackageName
Start-Process "shell:AppsFolder\$($pkg.PackageFamilyName)!App"
$p = $null
for ($i = 0; $i -lt 120; $i++) {
    $p = Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($p) { break }
    Start-Sleep -Milliseconds 50
}
if (-not $p) { throw "process $ProcessName did not appear" }
Start-Sleep -Milliseconds 2500

$root = [System.Windows.Automation.AutomationElement]::RootElement
$win = $null
foreach ($w in $root.FindAll([System.Windows.Automation.TreeScope]::Children,
                             [System.Windows.Automation.Condition]::TrueCondition)) {
    try {
        if ($w.Current.ClassName -eq 'ApplicationFrameWindow' -and $w.Current.Name -eq 'UWP 模板') { $win = $w; break }
    } catch { }
}
if ($null -eq $win) { throw 'top-level window not found' }

if ($WindowW -gt 0 -and $WindowH -gt 0) {
    $h = [IntPtr]$win.Current.NativeWindowHandle
    [void][BCWin]::ShowWindow($h, 9)                       # SW_RESTORE
    [void][BCWin]::SetWindowPos($h, [IntPtr]::Zero, $WindowX, $WindowY, $WindowW, $WindowH, 0x0004)  # SWP_NOZORDER
    [void][BCWin]::SetForegroundWindow($h)
    Start-Sleep -Milliseconds 1200                         # 等布局/自适应重排稳定
    Write-Host "---- window normalized to ($WindowX,$WindowY) ${WindowW}x${WindowH} ----"
}

function Dump-Tree($window, $label) {
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                           [System.Windows.Automation.Condition]::TrueCondition)
    Write-Host "---- $label ($($all.Count) elements) ----"
    foreach ($e in $all) {
        try {
            $c = $e.Current
            $r = $c.BoundingRectangle
            Write-Host ("{0,-24} {1,-34} id={2,-20} name='{3}' rect=({4},{5},{6},{7}) off={8}" -f `
                $c.ControlType.ProgrammaticName, $c.ClassName, $c.AutomationId, $c.Name, `
                [int]$r.X, [int]$r.Y, [int]$r.Width, [int]$r.Height, $c.IsOffscreen)
        } catch { }
    }
    return $all
}

$before = Dump-Tree $win 'HOME'
$settings = $null
foreach ($e in $before) {
    try { if ($e.Current.AutomationId -eq 'SettingsItem') { $settings = $e } } catch { }
}
if ($null -eq $settings) { throw 'SettingsItem not found' }
$pat = $settings.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
$pat.Select()
Start-Sleep -Milliseconds 900
$null = Dump-Tree $win 'SETTINGS'
