# #45 可行性探针：确认 UWP 控件树能否用 UI Automation 定位并触发导航项。
#
# 背景：§13 已彻底删除 StartupTiming 探针，ab-startup-phases.ps1 依赖的
#   startup-timing.log 不再存在。清洁配对只能用「外部可观测」锚点。
#   「首次交互响应 / 后续页面导航」需要一次真实输入 + 可观测的画面变化，
#   所以用 UIA 找 NavigationView 的 Settings 项并 Invoke，而不是猜屏幕坐标。
#
# 用法：
#   powershell -ExecutionPolicy Bypass -File tools\probe-uia-nav.ps1 -PackageName <...> -ProcessName <...>
param(
    [string]$PackageName = 'Microsoft.UI.Reactor.UwpTemplate',
    [string]$ProcessName = 'UwpTemplateReactor',
    [int]$WaitMs = 2500,
    [switch]$TryInvoke
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$pkg = Get-AppxPackage -Name $PackageName -ErrorAction Stop
$aumid = "$($pkg.PackageFamilyName)!App"
Write-Host "AUMID=$aumid"

Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500
Start-Process "shell:AppsFolder\$aumid"

$p = $null
for ($i = 0; $i -lt 120; $i++) {
    $p = Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($p) { break }
    Start-Sleep -Milliseconds 50
}
if (-not $p) { throw "进程 $ProcessName 未出现" }
Write-Host "PID=$($p.Id)"
Start-Sleep -Milliseconds $WaitMs

$root = [System.Windows.Automation.AutomationElement]::RootElement
$top  = $root.FindAll([System.Windows.Automation.TreeScope]::Children,
                      [System.Windows.Automation.Condition]::TrueCondition)
Write-Host "顶层窗口 $($top.Count) 个:"
$candidates = @()
foreach ($w in $top) {
    try {
        $c = $w.Current
        $line = "  [$($c.ClassName)] name='$($c.Name)' pid=$($c.ProcessId) type=$($c.ControlType.ProgrammaticName)"
        Write-Host $line
        if ($c.ClassName -match 'ApplicationFrameWindow|CoreWindow' -or $c.Name -match 'UWP|模板|Template') {
            $candidates += $w
        }
    } catch { }
}
Write-Host "候选窗口 $($candidates.Count) 个"

foreach ($w in $candidates) {
    Write-Host ''
    try { Write-Host "=== 窗口 name='$($w.Current.Name)' pid=$($w.Current.ProcessId) ===" }
    catch { continue }
    $desc = $w.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                       [System.Windows.Automation.Condition]::TrueCondition)
    Write-Host "后代 $($desc.Count) 个，前 80 个:"
    $n = 0
    foreach ($e in $desc) {
        if ($n -ge 80) { break }
        try {
            $c = $e.Current
            $r = $c.BoundingRectangle
            Write-Host ("  {0,-2} {1,-28} name='{2}' autoId='{3}' inv={4} sel={5} rect=({6},{7},{8},{9})" -f `
                $n, $c.ControlType.ProgrammaticName.Replace('ControlType.', ''), $c.Name,
                $c.AutomationId, $c.IsEnabled, $c.IsKeyboardFocusable,
                [int]$r.X, [int]$r.Y, [int]$r.Width, [int]$r.Height)
        } catch { }
        $n++
    }

    $settings = @()
    foreach ($e in $desc) {
        try {
            $c = $e.Current
            if ($c.Name -match '设置|Settings' -or $c.AutomationId -match 'Settings') {
                $settings += [pscustomobject]@{
                    El = $e; Name = $c.Name; Id = $c.AutomationId
                    Type = $c.ControlType.ProgrammaticName
                    Rect = $c.BoundingRectangle
                }
            }
        } catch { }
    }
    Write-Host "Settings 候选 $($settings.Count) 个:"
    foreach ($s in $settings) {
        $patterns = @()
        try { $patterns = @($s.El.GetSupportedPatterns() | ForEach-Object { $_.ProgrammaticName }) }
        catch { $patterns = @('<不可枚举>') }
        Write-Host ("  name='{0}' id='{1}' type={2} rect=({3},{4},{5},{6}) patterns={7}" -f `
            $s.Name, $s.Id, $s.Type, [int]$s.Rect.X, [int]$s.Rect.Y, [int]$s.Rect.Width, [int]$s.Rect.Height,
            ($patterns -join ','))
    }

    if ($TryInvoke -and $settings.Count -gt 0) {
        $s = $settings | Select-Object -First 1
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $ok = $false
        try {
            $ip = $s.El.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
            $ip.Invoke(); $ok = $true
        } catch {
            Write-Host "  Invoke 失败: $($_.Exception.Message)" -ForegroundColor Yellow
            try {
                # 退路：按矩形中心发一次鼠标点击
                Add-Type -AssemblyName System.Windows.Forms
                $x = [int]($s.Rect.X + $s.Rect.Width / 2)
                $y = [int]($s.Rect.Y + $s.Rect.Height / 2)
                [System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point($x, $y)
                Write-Host "  改用坐标点击 ($x,$y)"
                $ok = $false
            } catch { }
        }
        $sw.Stop()
        Write-Host "  Invoke 耗时 $($sw.ElapsedMilliseconds)ms ok=$ok"
        Start-Sleep -Milliseconds 800
    }
}

Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
