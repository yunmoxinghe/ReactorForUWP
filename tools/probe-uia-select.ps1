# 验证 #45 的交互注入能否脱离「窗口前台 + 屏幕坐标」：
# 用 UIA 的 SelectionItemPattern.Select() 触发 NavigationView 的 Settings 导航，
# 并用 UIA 树名称集合的变化确认页面真的切了，而不是只产生了一次 hover 反馈。
param(
    [string]$PackageName = 'Microsoft.UI.Reactor.UwpTemplate',
    [string]$ProcessName = 'UwpTemplateReactor'
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

Get-Process -Name 'UwpTemplateReactor','UWPTemplate' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500
$pkg = Get-AppxPackage -Name $PackageName
Start-Process "shell:AppsFolder\$($pkg.PackageFamilyName)!App"
$p = $null
for ($i=0; $i -lt 120; $i++) {
    $p = Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($p) { break }
    Start-Sleep -Milliseconds 50
}
if (-not $p) { throw "进程未出现" }
Start-Sleep -Milliseconds 2500

function Get-Tree {
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $win = $null
    foreach ($w in $root.FindAll([System.Windows.Automation.TreeScope]::Children,
                                 [System.Windows.Automation.Condition]::TrueCondition)) {
        try { if ($w.Current.ClassName -eq 'ApplicationFrameWindow' -and $w.Current.Name -eq 'UWP 模板') { $win = $w; break } }
        catch { }
    }
    if ($null -eq $win) { return $null }
    $names = @()
    $settings = $null
    foreach ($e in $win.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                                [System.Windows.Automation.Condition]::TrueCondition)) {
        try {
            $c = $e.Current
            if ($c.Name) { $names += $c.Name }
            if ($c.AutomationId -eq 'SettingsItem') { $settings = $e }
        } catch { }
    }
    return [pscustomobject]@{ Win = $win; Names = @($names | Sort-Object -Unique); Settings = $settings }
}

$before = Get-Tree
if ($null -eq $before) { throw '找不到 UWP 顶层窗口' }
Write-Host "BEFORE ($($before.Names.Count)): $($before.Names -join ' | ')"
if ($null -eq $before.Settings) { throw '找不到 SettingsItem' }

$sw = [Diagnostics.Stopwatch]::StartNew()
$pat = $before.Settings.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
$pat.Select()
$callMs = $sw.Elapsed.TotalMilliseconds
Write-Host "Select() 调用耗时 $([math]::Round($callMs,1))ms"

Start-Sleep -Milliseconds 600
$after = Get-Tree
Write-Host "AFTER  ($($after.Names.Count)): $($after.Names -join ' | ')"
$added = @($after.Names | Where-Object { $before.Names -notcontains $_ })
$gone  = @($before.Names | Where-Object { $after.Names -notcontains $_ })
Write-Host "NEW: $($added -join ' | ')"
Write-Host "GONE: $($gone -join ' | ')"

# 再试 InvokePattern / Legacy 默认动作，看哪个才能真正导航
foreach ($kind in @('InvokePattern','LegacyIAccessiblePattern')) {
    try {
        $pt = switch ($kind) {
            'InvokePattern' { [System.Windows.Automation.InvokePattern]::Pattern }
            'LegacyIAccessiblePattern' { [System.Windows.Automation.LegacyIAccessiblePattern]::Pattern }
        }
        $obj = $null
        if ($before.Settings.TryGetCurrentPattern($pt, [ref]$obj)) {
            Write-Host "$kind 可用"
        } else { Write-Host "$kind 不可用" }
    } catch { Write-Host "$kind 检查失败: $($_.Exception.Message)" }
}

Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
