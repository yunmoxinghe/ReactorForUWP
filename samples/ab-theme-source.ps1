# A/B: XBF 快路径 vs 编译期生成路径。同一份构建，只切换布局根目录里有没有
# ReactorThemeOverrides.xbf；每次运行都重新生成 resources.pri（否则 PRI 里还留着
# 上一轮的条目）。N 次取中位数。
param(
    [int]$Runs = 3,
    [switch]$WithXbf
)

$ErrorActionPreference = 'Continue'
$repoRoot = Split-Path -Parent $PSScriptRoot
$script = Join-Path $repoRoot 'samples\run-ReactorGallery.ps1'
$layout = Join-Path $repoRoot 'samples\ReactorGallery\bin\x64\Release\net10.0-windows10.0.26100.0\win-x64\publish'
# XBF 现在由库侧 targets 自动注入布局根；这里以**仓库里的源文件**为准，
# 跑之前把它放进布局根（WithXbf）或摘掉（默认）。
#
# 早期版本这里有一对 .bak 文件做"搬回"式恢复。那套逻辑现在已经不需要了：
# 脚本不再移动任何文件，只做"拷贝进去 / 删掉"。留着它反而有害——构建输出里
# 残留的 .bak 是**旧产物**，下一轮开跑时会被 Move-Item 搬回布局根，
# 悄悄覆盖刚从源文件拷进去的新版 XBF。
$srcXbf = Join-Path $repoRoot 'src\Reactor\theme\ReactorThemeOverrides.xbf'
$layoutXbf = Join-Path $layout 'ReactorThemeOverrides.xbf'
$log = Join-Path $env:LOCALAPPDATA 'Packages\b3e5d2a4-9c71-4f68-8a03-5d7e91c4b260_y0tg80em3rma2\LocalState\startup.log'

# 每次都从"有 XBF"的基准布局出发，再按需摘掉。
if (-not (Test-Path $srcXbf)) { throw "找不到源 XBF $srcXbf" }

$rows = @()
for ($i = 1; $i -le $Runs; $i++) {
    Get-Process ReactorGallery -ErrorAction SilentlyContinue | ForEach-Object { $_.Kill() }
    Start-Sleep -Milliseconds 600

    if ($WithXbf) {
        Copy-Item $srcXbf $layoutXbf -Force
        $extra = @()
    } else {
        if (Test-Path $layoutXbf) { Remove-Item $layoutXbf -Force }
        $extra = @('-SkipThemeXbf')
    }

    $out = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $script -Aot @extra 2>&1 | Out-String
    if (-not (Test-Path $log)) { Write-Host "run ${i}: NO LOG"; continue }
    $lines = @(Get-Content $log)
    $tr = $lines | Where-Object { $_ -match 'THEME_RESOURCES' } | Select-Object -First 1
    $e2e = ($out -split "`r?`n") | Where-Object { $_ -match 'END_TO_END' } | Select-Object -First 1
    $seg = ''
    if ($tr -match 'mergeMs=(\d+)') { $seg = $Matches[1] }
    $load = ''
    if ($tr -match 'seg=load:(\d+)') { $load = $Matches[1] }
    $alias = ''
    if ($tr -match 'alias:(\d+)') { $alias = $Matches[1] }
    $mode = 'generated'
    if ($tr -match 'loaded=xbf') { $mode = 'xbf' }
    $e2ems = ''
    if ($e2e -match 'activate->window=(\d+)ms') { $e2ems = $Matches[1] }
    $inapp = ''
    if ($e2e -match 'MAIN->THEME_RESOLVE=(\d+)ms') { $inapp = $Matches[1] }
    $rows += [pscustomobject]@{
        Run = $i; Mode = $mode; Load = $load; Alias = $alias; Merge = $seg
        MainToResolve = $inapp; ActivateToWindow = $e2ems
    }
    Write-Host ("run {0}: mode={1} load={2} alias={3} merge={4} MAIN->RESOLVE={5} e2e={6}" -f `
        $i, $mode, $load, $alias, $seg, $inapp, $e2ems)
}

function Median($values) {
    # 必须先转成数值再排序：正则捕获出来的是**字符串**，字符串序下
    # '1051' < '1600' < '868'，取出来的"中位数"是错的。
    # 中位下标用 [math]::Floor 而不是 [int](n/2)：PowerShell 的 [int]1.5
    # 按银行家舍入给 2（向上），n=3 时就取到了最大值而不是中间值。
    $v = @($values | ForEach-Object { [double]$_ } | Sort-Object)
    if ($v.Count -eq 0) { return -1 }
    $mid = [int][math]::Floor($v.Count / 2)
    if ($v.Count % 2 -eq 1) { return $v[$mid] }
    return [math]::Round(($v[$mid - 1] + $v[$mid]) / 2, 1)
}

Write-Host ''
Write-Host '=== 中位数 ==='
foreach ($m in @('xbf', 'generated')) {
    $g = @($rows | Where-Object { $_.Mode -eq $m })
    if ($g.Count -eq 0) { continue }
    Write-Host ("{0,-10} n={1}  load={2}  alias={3}  merge={4}  MAIN->RESOLVE={5}  e2e={6}" -f `
        $m, $g.Count, (Median $g.Load), (Median $g.Alias), (Median $g.Merge),
        (Median $g.MainToResolve), (Median $g.ActivateToWindow))
}
