# A/B：整套 App 资源层 XBF（LoadComponent）vs 纯 .NET 兼容路径（C# 引导）。
#
# 切换方式只动布局根里的 ReactorAppResources.xbf + 重新 makepri，不重新注册包，
# 因此两种模式共用同一个松散注册、同一份 exe，冷启动口径一致。
# 每轮都读 LocalState/startup-timing.log 的分段计时，避免只看含 OS 建进程的
# activate->visible 被机器负载淹没。
param([int]$Rounds = 3)

$ErrorActionPreference = 'Continue'
$repo = Split-Path -Parent $PSScriptRoot
$runScript = Join-Path $repo 'samples\run-UWPTemplate.Reactor.ps1'
$measureScript = Join-Path $repo 'tools\measure-app-startup.ps1'
$log = Join-Path $env:LOCALAPPDATA 'Packages\Microsoft.UI.Reactor.UwpTemplate_y0tg80em3rma2\LocalState\startup-timing.log'
$ci = [Globalization.CultureInfo]::InvariantCulture

function GetT([string]$txt, [string]$pattern) {
    $m = [regex]::Match($txt, '(?m)^t([0-9.]+)\s+dt[0-9.]+\s+' + [regex]::Escape($pattern))
    if ($m.Success) { [double]::Parse($m.Groups[1].Value, $ci) } else { [double]::NaN }
}

# 对齐官方 csproj 后 PublishProfile 的 PublishDir 不含 $(Platform) 层级；旧布局回退，
# 避免对齐前已部署的包做 A/B 时找不到布局根。
$layoutRoot = Join-Path $repo 'samples\UWPTemplate.Reactor\bin\Release\net10.0-windows10.0.26100.0\win-x64\publish'
if (-not (Test-Path $layoutRoot)) {
    $layoutRoot = Join-Path $repo 'samples\UWPTemplate.Reactor\bin\x64\Release\net10.0-windows10.0.26100.0\win-x64\publish'
}
$layoutXbf = Join-Path $layoutRoot 'ReactorAppResources.xbf'
$sourceXbf = Join-Path $repo 'src\Reactor\theme\ReactorAppResources.xbf'

function One([string]$mode) {
    Get-Process -Name UwpTemplateReactor -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 350
    # 直接从入库产物覆盖布局：PreserveNewest 的增量拷贝在"同一次 build 里刚重编
    # XBF"的情况下会留下旧文件，测速就会拿错误版本的编译产物做对照。
    if (-not (Test-Path -LiteralPath $sourceXbf)) { throw "找不到入库 XBF：$sourceXbf" }
    if ($mode -eq 'xbf') { Copy-Item -LiteralPath $sourceXbf -Destination $layoutXbf -Force }
    else { Remove-Item -LiteralPath $layoutXbf -Force -ErrorAction SilentlyContinue }
    # 必须用命名参数：位置 splatting 会把 '-Aot' 绑到 ValidateSet 的 -Platform 上，
    # run 脚本根本不执行，PRI 不重扫，交错 A/B 就退化成全程同一模式。
    if ($mode -eq 'compat') {
        $null = & $runScript -Aot -PriOnly -SkipAppResourcesXbf 6>&1
    } else {
        $null = & $runScript -Aot -PriOnly 6>&1
    }
    # measure 脚本用 Write-Host 输出，普通管道收不到；6>&1 把 Information stream 并进来。
    $out = (& $measureScript -Runs 1 -PackageName Microsoft.UI.Reactor.UwpTemplate -ProcessName UwpTemplateReactor 6>&1 | Out-String)
    $vm = [regex]::Match($out, 'activate->visible=(\d+)ms')
    $vis = if ($vm.Success) { [int]$vm.Groups[1].Value } else { -1 }
    Start-Sleep -Milliseconds 300
    $txt = Get-Content -LiteralPath $log -Raw
    $be = GetT $txt 'BOOTSTRAP_enter'
    $bx = GetT $txt 'BOOTSTRAP_exit'
    $on = GetT $txt 'ONLAUNCHED_enter'
    $win = GetT $txt 'WINDOW_ACTIVATED'
    $xbfM = [regex]::Match($txt, 'BOOTSTRAP_xbf_ok\(ms=([0-9.]+)')
    $recM = [regex]::Match($txt, 'reconcile=([0-9.]+)')
    $ageM = [regex]::Match($txt, 'PROCESS_AGE_MS=([0-9.]+)')
    $tag = if ($xbfM.Success) { 'xbf' } else { 'compat' }
    $xbfMs = if ($xbfM.Success) { [double]::Parse($xbfM.Groups[1].Value, $ci) } else { 0 }
    $rec = if ($recM.Success) { [double]::Parse($recM.Groups[1].Value, $ci) } else { 0 }
    $age = if ($ageM.Success) { [double]::Parse($ageM.Groups[1].Value, $ci) } else { 0 }
    [pscustomobject]@{
        Mode = $mode; Tag = $tag; Vis = $vis
        Bootstrap = [math]::Round($bx - $be, 1)
        XbfMs = $xbfMs
        OnLaunched = [math]::Round($on, 1)
        WinActivated = [math]::Round($win, 1)
        Reconcile = $rec
        ProcessAge = $age
    }
}

function Median($values) {
    $v = @($values | ForEach-Object { [double]$_ } | Sort-Object)
    if ($v.Count -eq 0) { return -1 }
    $mid = [int][math]::Floor($v.Count / 2)
    if ($v.Count % 2 -eq 1) { return $v[$mid] }
    return [math]::Round(($v[$mid - 1] + $v[$mid]) / 2, 1)
}

# 冷热热身（不计入）：重新注册后的第一次启动有 PRI/包索引冷启动成本。
One 'xbf' | Out-Null
One 'compat' | Out-Null

$seq = @()
for ($i = 0; $i -lt $Rounds; $i++) { $seq += @('xbf', 'compat', 'compat', 'xbf') }
'--- interleaved A/B ---'
$rows = @()
foreach ($m in $seq) {
    $r = One $m
    $rows += $r
    '{0,-7} tag={1,-7} vis={2,5} bs={3,6:N1} xbf={4,6:N1} on={5,7:N1} win={6,7:N1} rec={7,5:N1} age={8,6:N1}' -f `
        $r.Mode, $r.Tag, $r.Vis, $r.Bootstrap, $r.XbfMs, $r.OnLaunched, $r.WinActivated, $r.Reconcile, $r.ProcessAge
}

''
'=== 中位数（按实际生效的 tag 分组）==='
foreach ($g in @('xbf', 'compat')) {
    $set = @($rows | Where-Object { $_.Tag -eq $g })
    if ($set.Count -eq 0) { continue }
    '{0,-7} n={1,-3} vis={2,6:N1} bootstrap={3,6:N1} on={4,7:N1} win={5,7:N1} rec={6,5:N1} age={7,6:N1}' -f `
        $g, $set.Count, (Median $set.Vis), (Median $set.Bootstrap), (Median $set.OnLaunched), `
        (Median $set.WinActivated), (Median $set.Reconcile), (Median $set.ProcessAge)
}
