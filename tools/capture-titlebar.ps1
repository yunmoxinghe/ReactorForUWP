# 标题栏视觉核对：启动指定 UWP 包 → 置顶 ApplicationFrameWindow → 截图整窗 +
# 顶部 90px 放大特写。用于对齐官方模板的 TitleBarArea（图标/间距/文字）与
# 三大金刚键配色，避免再出现「采到 VS Code 窗口」的假截图。
param(
    [string]$PackageName = 'Microsoft.UI.Reactor.UwpTemplate',
    [string]$ProcessName = 'UwpTemplateReactor',
    [string]$OutPrefix  = 'prod',
    [int]$WaitMs        = 2600,
    # 复用已在运行的实例（不杀进程、不重启），用于截「已经切到某页」的当前状态。
    [switch]$Attach,
    # 启动后用 UIA 选中「设置」项，再截图并打印返回键状态。
    [switch]$Settings,
    # 对当前窗口点一次返回键，并核对面包屑消失、返回键重新禁用（导航栈回退验证）。
    [switch]$Back
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing

Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class TBWin {
  [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint f);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
  [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void SwitchToThisWindow(IntPtr h, bool altTab);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
}
"@

$pkg = Get-AppxPackage -Name $PackageName -ErrorAction Stop
$aumid = "$($pkg.PackageFamilyName)!App"
"AUMID=$aumid"

# 两臂共用一个 ApplicationFrameWindow（同名「UWP 模板」），先全部关掉再启动目标。
if (-not $Attach) {
    Get-Process -Name 'UwpTemplateReactor','UWPTemplate' -ErrorAction SilentlyContinue |
        Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 700
    Start-Process "shell:AppsFolder\$aumid"
} else {
    "ATTACH: 复用已运行实例"
}

$p = $null
for ($i = 0; $i -lt 160; $i++) {
    $p = Get-Process -Name $ProcessName -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($p) { break }
    Start-Sleep -Milliseconds 50
}
if (-not $p) { throw "进程 $ProcessName 未出现" }
"PID=$($p.Id)"
Start-Sleep -Milliseconds $WaitMs

$root = [System.Windows.Automation.AutomationElement]::RootElement

if ($Settings) {
    $sCond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, '设置')
    $sNode = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $sCond)
    if ($sNode) {
        $pat = $null
        if ($sNode.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$pat)) {
            $pat.Select()
            "SELECTED settings item"
        } else {
            "settings 项无 SelectionItemPattern"
        }
    } else { "settings 项未找到" }
    Start-Sleep -Milliseconds 900

    $bCond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, '返回')
    $bNode = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $bCond)
    if ($bNode) {
        $br = $bNode.Current.BoundingRectangle
        "BACK enabled=$($bNode.Current.IsEnabled) rect=($([int]$br.X),$([int]$br.Y),$([int]$br.Width),$([int]$br.Height))"
    } else { "BACK 未找到" }
}

if ($Back) {
    $bkCond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, '返回')
    $bkNode = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $bkCond)
    if ($bkNode) {
        "BACK before: enabled=$($bkNode.Current.IsEnabled)"
        $inv = $null
        if ($bkNode.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$inv)) {
            $inv.Invoke(); "INVOKED back"
        } else { "返回键无 InvokePattern" }
    } else { "BACK 未找到" }
    Start-Sleep -Milliseconds 1200

    $bcCond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'BreadcrumbNav')
    $bcNode = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $bcCond)
    "BREADCRUMB after back: $(if ($bcNode) { 'PRESENT' } else { 'GONE' })"
    $bk2 = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $bkCond)
    if ($bk2) { "BACK after: enabled=$($bk2.Current.IsEnabled)" }
}

$wins = $root.FindAll([System.Windows.Automation.TreeScope]::Children,
                      [System.Windows.Automation.Condition]::TrueCondition)
$target = $null
foreach ($w in $wins) {
    try {
        $c = $w.Current
        if ($c.ClassName -eq 'ApplicationFrameWindow' -and $c.Name -like '*UWP*') { $target = $w; break }
    } catch { }
}
if ($null -eq $target) { throw '未找到 ApplicationFrameWindow' }

$h = [IntPtr]$target.Current.NativeWindowHandle
$rootH = [TBWin]::GetAncestor($h, 2)     # GA_ROOT：CoreWindow 的 SetForegroundWindow 无效
if ($rootH -eq [IntPtr]::Zero) { $rootH = $h }
[void][TBWin]::ShowWindow($rootH, 9)     # SW_RESTORE
[void][TBWin]::SetWindowPos($rootH, [IntPtr](-1), 0, 0, 0, 0, 0x0043)  # TOPMOST|NOSIZE|NOMOVE|SHOWWINDOW
[void][TBWin]::BringWindowToTop($rootH)
[void][TBWin]::SwitchToThisWindow($rootH, $true)
[void][TBWin]::SetForegroundWindow($rootH)
[void][TBWin]::SetCursorPos(2, 2)        # 避免 hover 态改变按钮颜色
$fgOK = $false
for ($try = 0; $try -lt 8; $try++) {
    Start-Sleep -Milliseconds 180
    $fg = [TBWin]::GetForegroundWindow()
    $fgOK = ($fg -eq $rootH -or $fg -eq $h)
    if ($fgOK) { break }
    [void][TBWin]::SwitchToThisWindow($rootH, $true)
    [void][TBWin]::SetForegroundWindow($rootH)
}
$fg = [TBWin]::GetForegroundWindow()
"fgOK=$fgOK  rootH=$rootH  fg=$fg"

$r = $target.Current.BoundingRectangle
$x = [int]$r.X; $y = [int]$r.Y; $w = [int]$r.Width; $hh = [int]$r.Height
"UA rect = ($x,$y,$w,$hh)"

$bmp = New-Object System.Drawing.Bitmap($w, $hh)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($x, $y, 0, 0, (New-Object System.Drawing.Size($w, $hh)))
$full = Join-Path $repo "artifacts\titlebar-$OutPrefix-full.png"
$bmp.Save($full, [System.Drawing.Imaging.ImageFormat]::Png)

$cropH = [Math]::Min(90, $hh)
$zoom = 3
$z = New-Object System.Drawing.Bitmap(($w * $zoom), ($cropH * $zoom))
$gz = [System.Drawing.Graphics]::FromImage($z)
$gz.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
$gz.DrawImage($bmp,
    (New-Object System.Drawing.Rectangle(0, 0, ($w * $zoom), ($cropH * $zoom))),
    (New-Object System.Drawing.Rectangle(0, 0, $w, $cropH)),
    [System.Drawing.GraphicsUnit]::Pixel)
$top = Join-Path $repo "artifacts\titlebar-$OutPrefix-top.png"
$z.Save($top, [System.Drawing.Imaging.ImageFormat]::Png)

# 左上角图标 + 文字特写：确认 Package.Current.Logo 实际解析到哪个资源。
$iw = [Math]::Min(140, $w); $ih = [Math]::Min(60, $hh); $iz = 6
$ib = New-Object System.Drawing.Bitmap(($iw * $iz), ($ih * $iz))
$gi = [System.Drawing.Graphics]::FromImage($ib)
$gi.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
$gi.DrawImage($bmp,
    (New-Object System.Drawing.Rectangle(0, 0, ($iw * $iz), ($ih * $iz))),
    (New-Object System.Drawing.Rectangle(0, 0, $iw, $ih)),
    [System.Drawing.GraphicsUnit]::Pixel)
$icon = Join-Path $repo "artifacts\titlebar-$OutPrefix-icon.png"
$ib.Save($icon, [System.Drawing.Imaging.ImageFormat]::Png)

# 输出标题栏区域 UIA 元素，便于核对图标/文字/按钮的几何。
$desc = $target.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                        [System.Windows.Automation.Condition]::TrueCondition)
foreach ($e in $desc) {
    try {
        $c = $e.Current
        if ($c.AutomationId -in @('TitleBar','Minimize','Maximize','Close') -or
            $c.Name -match 'UWP 模板|最小化|最大化|关闭') {
            $b = $c.BoundingRectangle
            "  {0,-10} name='{1}' rect=({2},{3},{4},{5})" -f `
                $c.AutomationId, $c.Name, [int]$b.X, [int]$b.Y, [int]$b.Width, [int]$b.Height
        }
    } catch { }
}

"WROTE $full"
"WROTE $top"
"WROTE $icon"
$g.Dispose(); $gz.Dispose(); $gi.Dispose(); $bmp.Dispose(); $z.Dispose(); $ib.Dispose()
