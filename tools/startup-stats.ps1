# 启动数据的统计口径工具：把「均值差」和「中位数差」当成两个不同的统计量分别给区间。
#
# 为什么需要这个脚本：ab-startup-phases.ps1 里原来只有配对均值 + t 区间，但报告时
# 引用的是中位数差（"legacy 比 handbuilt 慢 23.5ms"）。两者不是同一个统计量——
# 用 t 区间去解释中位数差，等于给一个估计量配了另一个估计量的区间。这里把两套都算出来。
#
# 输出三件事：
#   1) 每臂描述统计（n / mean / sd / median / P90 / IQR）
#   2) 配对均值差 Δ + t 分布 95% CI（假设：差值近似正态，或 n 足够大）
#   3) 配对中位数差 Δ + 百分位 Bootstrap 95% CI（不假设分布形状）
#   4) Hodges–Lehmann 位移估计 + 其 Bootstrap CI（对离群不敏感的"典型差值"）
#
# 配对单位：同 Round 同 Run。**这条前提很重要**——只有当同序号的两次运行确实在
# 时间上接近（逐次交错）时，配对才真的抵掉了工况漂移；如果是"一段跑完换下一臂"，
# 配对只消除了轮级漂移，轮内块位漂移仍在。脚本会把它写进报告的 caveat 里。
#
# 用法：
#   powershell -ExecutionPolicy Bypass -File tools\startup-stats.ps1
#   powershell -ExecutionPolicy Bypass -File tools\startup-stats.ps1 -Csv artifacts\startup-phases-v6-five-arms.csv -Metric ExternalMs

param(
    [string]$Csv = 'artifacts\startup-phases-v6-five-arms.csv',
    [ValidateSet('ExternalMs', 'Total', 'ProcAge', 'T7')]
    [string]$Metric = 'ExternalMs',
    [int]$Bootstrap = 20000,
    [int]$Seed = 20261115,
    [string[]]$Pairs = @('legacy|handbuilt', 'legacy|official', 'legacy|textonly', 'light|handbuilt', 'prefab|legacy')
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$path = if ([System.IO.Path]::IsPathRooted($Csv)) { $Csv } else { Join-Path $repo $Csv }
if (-not (Test-Path $path)) { throw "找不到 $path" }

$rows = Import-Csv $path
foreach ($r in $rows) {
    # Import-Csv 给的是字符串；空单元格会变 $null。
    $v = $null
    $raw = $r.$Metric
    if ($null -ne $raw -and $raw -ne '') { $v = [double]::Parse($raw, [Globalization.CultureInfo]::InvariantCulture) }
    Add-Member -InputObject $r -NotePropertyName _v -NotePropertyValue $v -Force
}

$arms = @($rows | Where-Object { $null -ne $_._v } | Select-Object -ExpandProperty Arm -Unique)

function Get-Descriptive([double[]]$v) {
    $v = @($v | Sort-Object)
    $n = $v.Count
    if ($n -eq 0) { return $null }
    $mean = ($v | Measure-Object -Average).Average
    $sd = 0.0
    if ($n -gt 1) {
        $s = 0.0
        foreach ($x in $v) { $s += ($x - $mean) * ($x - $mean) }
        $sd = [math]::Sqrt($s / ($n - 1))
    }
    # 中位数：偶数个取中间两个的均值（与 R 的 median 一致）
    $median = if ($n % 2 -eq 1) { $v[[int](($n - 1) / 2)] }
              else { ($v[$n / 2 - 1] + $v[$n / 2]) / 2 }
    $idx = [math]::Ceiling(0.9 * $n) - 1
    if ($idx -lt 0) { $idx = 0 }; if ($idx -ge $n) { $idx = $n - 1 }
    $q1 = $v[[int][math]::Floor(0.25 * ($n - 1))]
    $q3 = $v[[int][math]::Ceiling(0.75 * ($n - 1))]
    return [pscustomobject]@{
        N = $n; Mean = $mean; Sd = $sd; Median = $median; P90 = $v[$idx]
        Min = $v[0]; Max = $v[$n - 1]; Iqr = ($q3 - $q1)
    }
}

function Get-TCrit([int]$df) {
    $t = @{ 1=12.706;2=4.303;3=3.182;4=2.776;5=2.571;6=2.447;7=2.365;8=2.306;9=2.262;10=2.228;
            11=2.201;12=2.179;13=2.160;14=2.145;15=2.131;16=2.120;17=2.110;18=2.101;19=2.093;20=2.086;
            21=2.080;22=2.074;23=2.069;24=2.064;25=2.060;26=2.056;27=2.052;28=2.048;29=2.045;30=2.042 }
    if ($df -le 0) { return 0 }
    if ($t.ContainsKey($df)) { return $t[$df] }
    return 1.96
}

function Get-Median([double[]]$v) {
    $v = @($v | Sort-Object)
    $n = $v.Count
    if ($n -eq 0) { return 0 }
    if ($n % 2 -eq 1) { return $v[[int](($n - 1) / 2)] }
    return ($v[$n / 2 - 1] + $v[$n / 2]) / 2
}

# 配对：同 Round 同 Run 作差 d_i = A_i − B_i
function Get-Pairs($aData, $bData) {
    $map = @{}
    foreach ($s in $bData) { $map["$($s.Round)|$($s.Run)"] = $s._v }
    $d = New-Object System.Collections.Generic.List[double]
    foreach ($s in $aData) {
        $k = "$($s.Round)|$($s.Run)"
        if ($map.ContainsKey($k)) { $d.Add($s._v - $map[$k]) }
    }
    return $d.ToArray()
}

# 百分位 Bootstrap：对差值样本有放回重采样，取重采样中位数的 2.5/97.5 分位
function Get-BootstrapMedianCI([double[]]$d, [int]$B, [int]$seed) {
    $rng = [System.Random]::new($seed)
    $n = $d.Count
    $meds = [double[]]::new($B)
    # 复用缓冲，避免每次分配数组（B=20000 时这点开销不可忽略）。
    # 注意：循环变量不能叫 $b —— PowerShell 变量名大小写不敏感，$b 就是 $B，
    # 会把重采样次数覆盖成 0，循环一次都不跑（我在这里踩过，CI 静默变成 [0,0]）。
    $buf = [double[]]::new($n)
    for ($k = 0; $k -lt $B; $k++) {
        for ($i = 0; $i -lt $n; $i++) { $buf[$i] = $d[$rng.Next($n)] }
        [Array]::Sort($buf)
        $m = if ($n % 2 -eq 1) { $buf[[int](($n - 1) / 2)] }
             else { ($buf[$n / 2 - 1] + $buf[$n / 2]) / 2 }
        $meds[$k] = $m
    }
    [Array]::Sort($meds)
    $lo = $meds[[int][math]::Floor(0.025 * ($B - 1))]
    $hi = $meds[[int][math]::Ceiling(0.975 * ($B - 1))]
    return [pscustomobject]@{ Low = $lo; High = $hi }
}

function Get-BootstrapMeanCI([double[]]$d, [int]$B, [int]$seed) {
    $rng = [System.Random]::new($seed + 1)
    $n = $d.Count
    $means = [double[]]::new($B)
    for ($k = 0; $k -lt $B; $k++) {
        $s = 0.0
        for ($i = 0; $i -lt $n; $i++) { $s += $d[$rng.Next($n)] }
        $means[$k] = $s / $n
    }
    [Array]::Sort($means)
    return [pscustomobject]@{
        Low = $means[[int][math]::Floor(0.025 * ($B - 1))]
        High = $means[[int][math]::Ceiling(0.975 * ($B - 1))]
    }
}

# Hodges–Lehmann：所有 i<=j 的 (d_i+d_j)/2 的中位数；比均值抗离群，比中位数更稳。
function Get-HodgesLehmann([double[]]$d) {
    $all = New-Object System.Collections.Generic.List[double]
    $n = $d.Count
    for ($i = 0; $i -lt $n; $i++) {
        for ($j = $i; $j -lt $n; $j++) { $all.Add(($d[$i] + $d[$j]) / 2) }
    }
    return Get-Median $all.ToArray()
}

# Welch t（两独立样本）——只在配对失效时做对照，不用于主结论。
function Get-Welch($a, $b) {
    $sa = Get-Descriptive $a; $sb = Get-Descriptive $b
    if ($sa.N -lt 2 -or $sb.N -lt 2) { return $null }
    $va = $sa.Sd * $sa.Sd / $sa.N; $vb = $sb.Sd * $sb.Sd / $sb.N
    $se = [math]::Sqrt($va + $vb)
    if ($se -le 0) { return $null }
    $df = [math]::Pow($va + $vb, 2) / ([math]::Pow($va, 2) / ($sa.N - 1) + [math]::Pow($vb, 2) / ($sb.N - 1))
    $t = Get-TCrit ([int][math]::Floor($df))
    $diff = $sa.Mean - $sb.Mean
    return [pscustomobject]@{ Diff = $diff; Low = $diff - $t * $se; High = $diff + $t * $se; Df = $df }
}

# ── 描述统计 ────────────────────────────────────────────────────────────
Write-Host ''
Write-Host "度量：$Metric    文件：$([IO.Path]::GetFileName($path))"
Write-Host '================ 每臂描述统计（ms） ================'
Write-Host ("{0,-10} {1,4} {2,8} {3,7} {4,8} {5,7} {6,8} {7,8}" -f 'arm', 'n', 'mean', 'sd', 'median', 'P90', 'IQR', 'min~max')
$desc = @{}
foreach ($a in $arms) {
    $v = @($rows | Where-Object { $_.Arm -eq $a -and $null -ne $_._v } | ForEach-Object { $_._v })
    $d = Get-Descriptive $v
    $desc[$a] = $d
    Write-Host ("{0,-10} {1,4} {2,8:N1} {3,7:N1} {4,8:N1} {5,7:N1} {6,8:N1} {7,8}" -f `
        $a, $d.N, $d.Mean, $d.Sd, $d.Median, $d.P90, $d.Iqr, ("{0:N0}~{1:N0}" -f $d.Min, $d.Max))
}
Write-Host ''

# ── 配对对比 ────────────────────────────────────────────────────────────
# powershell -File 传数组参数时，'a|b','c|d' 会变成**一个**字符串 "a|b,c|d"，
# 不摊平就会静默跳过所有对比（我在这里踩过一次）。所以先按逗号摊平。
$pairList = @($Pairs | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ -match '\|' })
foreach ($pair in $pairList) {
    $parts = $pair -split '\|'
    $an = $parts[0]; $bn = $parts[1]
    $aData = @($rows | Where-Object { $_.Arm -eq $an -and $null -ne $_._v })
    $bData = @($rows | Where-Object { $_.Arm -eq $bn -and $null -ne $_._v })
    if ($aData.Count -eq 0 -or $bData.Count -eq 0) {
        Write-Host ''
        Write-Host ("--- {0} − {1}：跳过（A {2} 条 / B {3} 条样本）---" -f $an, $bn, $aData.Count, $bData.Count) -ForegroundColor DarkYellow
        continue
    }

    $d = Get-Pairs $aData $bData
    if ($d.Count -lt 3) { Write-Host "`n--- $an − $bn ：配对样本不足（n=$($d.Count)）---" -ForegroundColor DarkYellow; continue }

    $mean = ($d | Measure-Object -Average).Average
    $sd = 0.0
    foreach ($x in $d) { $sd += ($x - $mean) * ($x - $mean) }
    $sd = [math]::Sqrt($sd / ($d.Count - 1))
    $se = $sd / [math]::Sqrt($d.Count)
    $tc = Get-TCrit ($d.Count - 1)
    $med = Get-Median $d
    $mb = Get-BootstrapMedianCI $d $Bootstrap $Seed
    $mm = Get-BootstrapMeanCI $d $Bootstrap $Seed
    $hl = Get-HodgesLehmann $d

    Write-Host ''
    Write-Host ("--- {0} − {1}（配对，n={2}）---" -f $an, $bn, $d.Count) -ForegroundColor Yellow
    Write-Host ''
    $meanVerdict = if (($mean - $tc * $se) -gt 0 -or ($mean + $tc * $se) -lt 0) { '区间不含 0 → 显著' } else { '区间含 0 → 不显著' }
    $medVerdict = if ($mb.Low -gt 0 -or $mb.High -lt 0) { '区间不含 0 → 显著' } else { '区间含 0 → 不显著' }
    # 两个估计量给结论不一致时单独标出来——小样本 + 离群值时很常见，别硬解释成一个数。
    $disagree = ($meanVerdict -ne $medVerdict)
    Write-Host ("  ★ 配对均值差   Δmean = {0,7:N1} ms   t({1}) 95% CI [{2:N1}, {3:N1}]   （{4}）" -f `
        $mean, ($d.Count - 1), ($mean - $tc * $se), ($mean + $tc * $se), $meanVerdict)
    Write-Host ("    同一量的 Bootstrap 复核 95% CI [{0:N1}, {1:N1}]" -f $mm.Low, $mm.High)
    Write-Host ("  ★ 配对中位数差 Δmed  = {0,7:N1} ms   Bootstrap 95% CI [{1:N1}, {2:N1}]   （B={3}）" -f `
        $med, $mb.Low, $mb.High, $Bootstrap, $medVerdict)
    Write-Host ("    Hodges–Lehmann 位移   = {0,7:N1} ms（所有 pair 均值的中位数，抗离群）" -f $hl)
    Write-Host ("    差值的 sd={0:N1} ms —— 单次配对差值的散布，比 CI 宽得多" -f $sd)
    if ($disagree) {
        Write-Host '    ⚠ 均值与中位数结论不一致：差值分布有长尾/离群。报告里应写明引用的是哪个统计量，' -ForegroundColor Yellow
        Write-Host '      并优先看 Hodges–Lehmann（它对长尾不敏感，且与中位数同向）。' -ForegroundColor Yellow
    }

    $w = Get-Welch @($aData | ForEach-Object { $_._v }) @($bData | ForEach-Object { $_._v })
    if ($null -ne $w) {
        Write-Host ("    [对照] 非配对 Welch 差值 {0:N1} ms，95% CI [{1:N1}, {2:N1}]，df={3:N1}" -f `
            $w.Diff, $w.Low, $w.High, $w.Df) -ForegroundColor DarkGray
    }
}

Write-Host ''
Write-Host '口径说明：' -ForegroundColor DarkGray
Write-Host '  * 上表的均值差与中位数差是两个不同的估计量，各自带各自的区间，不可互换套用。' -ForegroundColor DarkGray
Write-Host '  * 配对单位是 Round+Run。只有当同轮内各臂是逐次交错（而不是一段跑完换下一臂）' -ForegroundColor DarkGray
Write-Host '    时，配对才同时抵掉轮级漂移与轮内块位漂移；否则只抵掉前者。' -ForegroundColor DarkGray
Write-Host '  * Bootstrap 用固定种子，可复现；百分位法在 n 很小时会略微偏窄，故并列给出 t 区间。' -ForegroundColor DarkGray
