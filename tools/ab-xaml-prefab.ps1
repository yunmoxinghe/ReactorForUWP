# A/B 测速：XAML 骨架首帧（[ReactorXaml] → XamlReader/XBF）vs 全量 reconcile。
#
# 两臂跑的是**同一个二进制**，只靠 LocalFolder 下的 xaml-prefab.on 开关切换：
#   - 有 marker → 骨架臂（XamlHost 直接接住 XAML 生成的壳 / Home 页）
#   - 无 marker → 全量臂（原来的 reconciler 逐元素物化，也是默认路径）
# 这样排除了"两个构建产物不同"的干扰，剩下的差异就是首帧物化方式。
#
# 交错分组（arm 顺序每轮交替）以抵消系统漂移；每轮 5 次、共若干轮，取每臂全部样本。
#
# 用法：
#   powershell -ExecutionPolicy Bypass -File tools/ab-xaml-prefab.ps1
#   powershell -ExecutionPolicy Bypass -File tools/ab-xaml-prefab.ps1 -Rounds 3 -Runs 6 -IncludeOfficial

param(
    [int]$Runs = 5,
    [int]$Rounds = 3,
    [string]$PackageName = 'Microsoft.UI.Reactor.UwpTemplate',
    [string]$ProcessName = 'UwpTemplateReactor',
    [switch]$IncludeOfficial,
    [string]$OfficialPackage = '28AE62C8.FurryXiyi.UWPTemplate',
    [string]$OfficialProcess = 'UWPTemplate'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$measure = Join-Path $repo 'tools\measure-app-startup.ps1'
if (-not (Test-Path $measure)) { throw "找不到 $measure" }

$pkg = Get-AppxPackage -Name $PackageName
if (-not $pkg) { throw "未部署 $PackageName，先跑 samples/run-UWPTemplate.Reactor.ps1" }
$localState = Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState"
$onMarker = Join-Path $localState 'xaml-prefab.on'
New-Item -ItemType Directory -Force -Path $localState | Out-Null

function Set-Arm([string]$arm) {
    if ($arm -eq 'prefab') { New-Item -ItemType File -Force -Path $onMarker | Out-Null }
    else { Remove-Item $onMarker -Force -ErrorAction SilentlyContinue }
}

# 跑一次测量脚本，返回每次 activate->visible 的毫秒数。
function Measure-Arm([string]$arm, [string]$pkgName, [string]$procName, [int]$n) {
    Set-Arm $arm
    # 6>&1：measure-app-startup.ps1 用 Write-Host 打印，走 information stream，必须显式合并。
    $out = & $measure -Runs $n -PackageName $pkgName -ProcessName $procName *>&1
    $ms = @()
    foreach ($line in $out) {
        $s = [string]$line
        if ($s -match 'activate->visible=(\d+)ms') { $ms += [int]$Matches[1] }
        if ($s -match 'TIMEOUT') { Write-Warning "TIMEOUT: $s" }
    }
    return ,$ms
}

$samples = @{ 'prefab' = @(); 'legacy' = @() }
if ($IncludeOfficial) { $samples['official'] = @() }

Write-Host "==> 预热（丢弃）"
[void](Measure-Arm 'prefab' $PackageName $ProcessName 1)
[void](Measure-Arm 'legacy' $PackageName $ProcessName 1)

for ($r = 1; $r -le $Rounds; $r++) {
    # 每轮交替顺序，抵消单调漂移
    $order = if ($r % 2 -eq 1) { @('prefab', 'legacy') } else { @('legacy', 'prefab') }
    foreach ($arm in $order) {
        $ms = Measure-Arm $arm $PackageName $ProcessName $Runs
        $samples[$arm] += $ms
        Write-Host ("round {0} {1,-8} n={2} {3}" -f $r, $arm, $ms.Count, ($ms -join ', '))
    }
    if ($IncludeOfficial) {
        $ms = & $measure -Runs $Runs -PackageName $OfficialPackage -ProcessName $OfficialProcess *>&1 |
              ForEach-Object { if ([string]$_ -match 'activate->visible=(\d+)ms') { [int]$Matches[1] } }
        $samples['official'] += $ms
        Write-Host ("round {0} official n={1} {2}" -f $r, $ms.Count, ($ms -join ', '))
    }
}

Remove-Item $onMarker -Force -ErrorAction SilentlyContinue

Write-Host ''
Write-Host '=== 汇总（activate -> 可见窗口，ms）==='
foreach ($arm in @('prefab', 'legacy', 'official')) {
    if (-not $samples.ContainsKey($arm) -or $samples[$arm].Count -eq 0) { continue }
    $s = $samples[$arm]
    $avg = ($s | Measure-Object -Average).Average
    $med = ($s | Sort-Object)[[int]($s.Count / 2)]
    $min = ($s | Measure-Object -Minimum).Minimum
    $max = ($s | Measure-Object -Maximum).Maximum
    Write-Host ("{0,-8} n={1,-3} avg={2:N0}ms  median={3}ms  min={4}  max={5}  [{6}]" -f `
        $arm, $s.Count, $avg, $med, $min, $max, (($s | Sort-Object) -join ','))
}
if ($samples['prefab'].Count -gt 0 -and $samples['legacy'].Count -gt 0) {
    $d = ($samples['legacy'] | Measure-Object -Average).Average - ($samples['prefab'] | Measure-Object -Average).Average
    Write-Host ("`n骨架臂 vs 全量臂：{0:N0}ms（正数 = 骨架更快）" -f $d)
}
