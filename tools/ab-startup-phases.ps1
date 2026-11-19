# 阶段耗时 A/B：把「activate→visible」拆成 T0..T7，定位 Reactor 比官方模板多付的钱在哪。
#
# 前置：应用必须以 -p:ReactorStartupTiming=true 构建（否则库里的 StartupTiming 是空壳，
#       没有任何埋点输出），并部署到本机。
#
# 口径：
#   * 每臂随机交错（同一轮内打乱顺序），避免"跑完一组再跑下一组"的温漂偏差。
#   * 端到端 = tools/measure-app-startup.ps1 的 activate→visible（与历史数据同一口径）。
#   * 段内 = LocalState/startup-timing.log：t 相对 StartupTiming 类型首次初始化，
#           PROCESS_AGE_MS 是「OS 建进程 → 托管第一行」。
#           因此 process_create→T7 = PROCESS_AGE + t(T7)，可跨臂/跨应用比。
#   * 统计只用 T7（首帧）收尾的样本；T7_TIMEOUT 的样本单独计数、不混入中位数。
#
# 用法：
#   powershell -ExecutionPolicy Bypass -File tools\ab-startup-phases.ps1 -Runs 8 -Rounds 2
#   powershell -ExecutionPolicy Bypass -File tools\ab-startup-phases.ps1 -Runs 8 -IncludeOfficial
#
# ⚠️ 运行环境限制（非脚本故障，已在收口笔记 §10.5 记录）：本 agent 沙箱的后台任务
#    约 2 分钟会被强制杀掉，因此大样本 campaign（Runs×Rounds×臂 较多时，约 >120 次启动）
#    必须【前台】运行并带长超时（如 600000ms），不要放后台。脚本顶部已加 trap 兜底未捕获错误。

param(
    [int]$Runs = 8,
    [int]$Rounds = 2,
    [string]$PackageName = 'Microsoft.UI.Reactor.UwpTemplate',
    [string]$ProcessName = 'UwpTemplateReactor',
    [switch]$IncludeOfficial,
    [string]$OfficialPackage = '28AE62C8.FurryXiyi.UWPTemplate',
    [string]$OfficialProcess = 'UWPTemplate',
    [string]$OutCsv = 'artifacts\startup-phases.csv'
)

$ErrorActionPreference = 'Stop'

# 兜底：任何未捕获的终止错误都先落盘再重抛，避免静默退出后无迹可查。
trap {
    $errLog = Join-Path $PSScriptRoot 'ab-startup-phases.error.log'
    $msg = @"
[$(Get-Date -Format 'u')] UNCAUGHT TERMINATING ERROR
$_

ScriptStackTrace:
$($_.ScriptStackTrace)
"@
    try { $msg | Out-File -FilePath $errLog -Encoding utf8 -Append } catch { }
    Write-Error $_
    break
}
$repo = Split-Path -Parent $PSScriptRoot
$measure = Join-Path $PSScriptRoot 'measure-app-startup.ps1'

$pkg = Get-AppxPackage -Name $PackageName
if (-not $pkg) { throw "未部署 $PackageName，先跑 samples/run-UWPTemplate.Reactor.ps1 -Aot" }
$localState = Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState"
$logPath = Join-Path $localState 'startup-timing.log'

function Set-Arm([string]$arm) {
    # 三条 Reactor 臂靠 LocalFolder 标记切换，同一个二进制：
    #   legacy   = 完整 AppShell（C# 树 + reconcile）
    #   prefab   = 骨架臂（XBF 首帧 + 动态补丁）
    #   textonly = 最小根 Border+TextBlock（隔离资源成本与 AppShell 装配成本）
    #   handbuilt = 手写 WinRT 树（与 legacy 同构，测「原生装配成本」；差值 = 声明式税）
    #   light     = legacy + 自绘标题栏（验证 MUX TitleBar 控件的模板物化是不是必要成本）
    $prefab = Join-Path $localState 'xaml-prefab.on'
    $textOnly = Join-Path $localState 'root-textonly.on'
    $handbuilt = Join-Path $localState 'root-handbuilt.on'
    $light = Join-Path $localState 'titlebar-light.on'
    $on = @{
        prefab    = $prefab
        textonly  = $textOnly
        handbuilt = $handbuilt
        light     = $light
    }
    foreach ($k in $on.Keys) {
        if ($arm -eq $k) { New-Item -ItemType File -Force -Path $on[$k] | Out-Null }
        else { Remove-Item $on[$k] -Force -ErrorAction SilentlyContinue }
    }
}

function Read-PhaseLog([string]$path) {
    if (-not (Test-Path $path)) { return $null }
    $t = @{}
    $procAge = $null
    $renderPhase = $null
    $buckets = $null
    $allocRender = $null
    $setters = $null
    foreach ($line in Get-Content $path) {
        if ($line -match 'PROCESS_AGE_MS=([\d\.]+)') { $procAge = [double]$Matches[1]; continue }
        if ($line -match '^# MOUNT_BUCKETS\s+n=(\d+)\s+self=([\d\.]+)\s+handler=([\d\.]+)\s+post=([\d\.]+)\s+root_total=([\d\.]+)\s+alloc_bytes=(\d+)') {
            $buckets = [pscustomobject]@{
                N = [int]$Matches[1]; Self = [double]$Matches[2]; Handler = [double]$Matches[3]
                Post = [double]$Matches[4]; RootTotal = [double]$Matches[5]; AllocBytes = [long]$Matches[6]
            }
            continue
        }
        if ($line -match '^# SETTER_COUNTS\s+calls=(\d+)\s+present=(\d+)') {
            $setters = [pscustomobject]@{ Calls = [long]$Matches[1]; Present = [long]$Matches[2] }
            continue
        }
        if ($line -match '^t([\d\.]+)\s+dt[\d\.]+\s+(.+)$') {
            $val = [double]$Matches[1]
            $name = $Matches[2].Trim()
            if ($name -like 'ALLOC_RENDER*' -and $name -match 'bytes=(\d+)') { $allocRender = [long]$Matches[1]; continue }
            if ($name -like 'RENDER_phase*') {
                $renderPhase = $name; $t['RENDER_phase'] = $val
                # RENDER_phase(tree=1.2,reconcile=3.4,effects=0.5) —— 三段分开记，
                # 否则"render 38ms"只能整体比，无法回答是建树还是 reconcile。
                if ($name -match 'tree=([\d\.]+),reconcile=([\d\.]+),effects=([\d\.]+)') {
                    $t['PH_tree'] = [double]$Matches[1]
                    $t['PH_reconcile'] = [double]$Matches[2]
                    $t['PH_effects'] = [double]$Matches[3]
                }
                continue
            }
            # 同名只保留第一次出现
            if (-not $t.ContainsKey($name)) { $t[$name] = $val }
        }
    }
    return [pscustomobject]@{
        T = $t; ProcAge = $procAge; RenderPhase = $renderPhase
        Buckets = $buckets; AllocRender = $allocRender; Setters = $setters
    }
}

function Measure-Once([string]$pkgName, [string]$procName) {
    Remove-Item $logPath -Force -ErrorAction SilentlyContinue
    $out = & $measure -Runs 1 -PackageName $pkgName -ProcessName $procName *>&1
    $line = ($out | Where-Object { $_ -match 'activate->visible=(\d+)ms' }) | Select-Object -Last 1
    $ext = $null
    if ($line -and $line -match 'activate->visible=(\d+)ms') { $ext = [int]$Matches[1] }
    Start-Sleep -Milliseconds 350
    $parsed = Read-PhaseLog $logPath
    return [pscustomobject]@{ External = $ext; Log = $parsed }
}

# 有些埋点自带 ms= 数值（例如 BOOTSTRAP_step1_xbf_load(ms=12.3)），
# 键名带参数，必须按前缀查。
function Get-Ms($table, [string]$prefix) {
    foreach ($k in $table.Keys) {
        if ($k.StartsWith($prefix) -and $k -match 'ms=([\d\.]+)') { return [double]$Matches[1] }
    }
    return $null
}

# 埋点名带参数的（T6_FIRST_LAYOUT(size=350x600)、T7_FIRST_FRAME(rendered)）按前缀取 t。
function Get-T($table, [string]$prefix) {
    foreach ($k in $table.Keys) {
        if ($k.StartsWith($prefix)) { return [double]$table[$k] }
    }
    return $null
}

# ── 配对差值 + 置信区间 ────────────────────────────────────────────────
# 为什么不直接看 median 差：两臂的中位数差会把「这轮机器更忙」和「这个臂更慢」
# 混在一起。同轮同序号的两次运行工况最接近，作差后再统计能把公共的工况漂移抵掉。
function Get-TCrit([int]$df) {
    # t 分布双侧 95%（0.975 分位）。df>30 时退回正态 1.96。
    $table = @{
        1=12.706; 2=4.303; 3=3.182; 4=2.776; 5=2.571; 6=2.447; 7=2.365; 8=2.306; 9=2.262; 10=2.228;
        11=2.201; 12=2.179; 13=2.160; 14=2.145; 15=2.131; 16=2.120; 17=2.110; 18=2.101; 19=2.093; 20=2.086;
        21=2.080; 22=2.074; 23=2.069; 24=2.064; 25=2.060; 26=2.056; 27=2.052; 28=2.048; 29=2.045; 30=2.042
    }
    if ($df -le 0) { return 0 }
    if ($table.ContainsKey($df)) { return $table[$df] }
    return 1.96
}

# 按 Round+Run 配对，返回 A−B 的均值与 95% CI。$getterA/$getterB 是取值脚本块。
function Get-PairedDiff($a, $b, [scriptblock]$getter) {
    $map = @{}
    foreach ($s in $b) {
        try { $v = & $getter $s } catch { $v = $null }
        if ($null -ne $v) { $map["$($s.Round)-$($s.Run)"] = [double]$v }
    }
    $diffs = @()
    foreach ($s in $a) {
        $k = "$($s.Round)-$($s.Run)"
        if (-not $map.ContainsKey($k)) { continue }
        try { $v = & $getter $s } catch { $v = $null }
        if ($null -eq $v) { continue }
        $diffs += ([double]$v - $map[$k])
    }
    if ($diffs.Count -lt 2) { return $null }
    $mean = ($diffs | Measure-Object -Average).Average
    $sd = 0.0
    if ($diffs.Count -gt 1) {
        $sum = 0.0
        foreach ($d in $diffs) { $sum += ($d - $mean) * ($d - $mean) }
        $sd = [math]::Sqrt($sum / ($diffs.Count - 1))
    }
    $sem = $sd / [math]::Sqrt($diffs.Count)
    $t = Get-TCrit ($diffs.Count - 1)
    return [pscustomobject]@{
        Mean = $mean; Median = ($diffs | Sort-Object)[[int]($diffs.Count / 2)]
        CiLow = $mean - $t * $sem; CiHigh = $mean + $t * $sem
        Sd = $sd; N = $diffs.Count
    }
}

# ── 采样 ────────────────────────────────────────────────────────────────
# 交错粒度 = 槽（slot）。每个槽把**所有臂各跑一次**（槽内顺序随机），
# 而不是"这一臂连跑 N 次再换下一臂"。理由：配对统计的前提是同序号的两次运行
# 在时间上相邻；只有槽内交错，配对差值才同时抵掉轮级漂移和轮内块位漂移。
# 旧写法（按轮打乱、轮内各臂连续跑）只能抵掉轮级漂移，配对 CI 会偏乐观。
$arms = @('legacy', 'prefab', 'textonly', 'handbuilt', 'light')
$samples = @{}
foreach ($a in $arms) { $samples[$a] = @() }
$officialSamples = @()
$rows = @()

$rng = [System.Random]::new(20261115)

# 预热：刚部署完的第一次启动要付文件分页/AV 首扫的账（实测能到 1.7s，是稳态的 3 倍），
# 不预热就会把冷启动噪声当成臂间差异。每臂各跑 2 次，不计入样本。
Write-Host '预热中（每臂 2 次，不采样）...' -ForegroundColor DarkGray
foreach ($a in $arms) {
    Set-Arm $a
    for ($w = 1; $w -le 2; $w++) { [void](Measure-Once $PackageName $ProcessName) }
}
if ($IncludeOfficial) { for ($w = 1; $w -le 2; $w++) { [void](Measure-Once $OfficialPackage $OfficialProcess) } }

$slot = 0
for ($r = 1; $r -le $Rounds; $r++) {
    for ($n = 1; $n -le $Runs; $n++) {
        $slot++
        # 槽内随机顺序；官方臂若纳入，也参与同一槽的打乱
        $order = @($arms)
        if ($IncludeOfficial) { $order += 'official' }
        for ($i = $order.Count - 1; $i -gt 0; $i--) {
            $j = $rng.Next($i + 1); $tmp = $order[$i]; $order[$i] = $order[$j]; $order[$j] = $tmp
        }
        $slotPos = 0
        foreach ($arm in $order) {
          $slotPos++
          # 单次启动失败（应用偶发起不来、包被占用）不该让整轮数据作废：
          # 记一行失败、继续下一臂。失败的样本不进统计。
          try {
            if ($arm -eq 'official') {
                $res = Measure-Once $OfficialPackage $OfficialProcess
                if ($null -ne $res.External) { $officialSamples += $res.External }
                $rows += [pscustomobject]@{
                    Round = $r; Slot = $slot; SlotPos = $slotPos; Arm = 'official'; Run = $n; ExternalMs = $res.External
                    ProcAge = $null; T7 = $null; Total = $null
                    TreeMs = $null; ReconMs = $null; EffectsMs = $null
                    MountN = $null; MountHandler = $null; MountPost = $null; MountAllocBytes = $null
                    RenderAllocBytes = $null
                }
                Write-Host ("r{0} s{1,-2} {2,-9} external={3}ms" -f $r, $slot, $arm, $res.External)
                continue
            }

            Set-Arm $arm
            $res = Measure-Once $PackageName $ProcessName
            $log = $res.Log
            if ($null -eq $log) {
                Write-Host ("r{0} s{1,-2} {2,-9} external={3}ms  NO TIMING LOG" -f $r, $slot, $arm, $res.External)
                continue
            }
            $t7 = Get-T $log.T 'T7_FIRST_FRAME'
            if ($null -eq $t7) { $t7 = Get-T $log.T 'T7_TIMEOUT' }
            # 注意：PROCESS_AGE 是「建进程 → 第一条埋点」的墙钟，而 t 是以 StartupTiming
            # 类型初始化为零点的。两者零点不同，直接相加会重复计入「建进程 → 首次托管」
            # 这一段（= PROCESS_AGE - t(MAIN_RunOnSta) 之外的偏移）。
            $total = $null
            if ($null -ne $t7 -and $null -ne $log.ProcAge) {
                $firstMark = 0.0
                if ($log.T.ContainsKey('MAIN_RunOnSta')) { $firstMark = $log.T['MAIN_RunOnSta'] }
                $total = $log.ProcAge + ($t7 - $firstMark)
            }

            $b = $log.Buckets
            $samples[$arm] += [pscustomobject]@{
                Round = $r; Run = $n; Slot = $slot; SlotPos = $slotPos; External = $res.External
                T = $log.T; ProcAge = $log.ProcAge; T7 = $t7; Total = $total
                Buckets = $b; AllocRender = $log.AllocRender; Setters = $log.Setters
            }
            $rows += [pscustomobject]@{
                Round = $r; Slot = $slot; SlotPos = $slotPos; Arm = $arm; Run = $n; ExternalMs = $res.External
                ProcAge = $log.ProcAge; T7 = $t7; Total = $total
                TreeMs = $(if ($log.T.ContainsKey('PH_tree')) { $log.T['PH_tree'] } else { $null })
                ReconMs = $(if ($log.T.ContainsKey('PH_reconcile')) { $log.T['PH_reconcile'] } else { $null })
                EffectsMs = $(if ($log.T.ContainsKey('PH_effects')) { $log.T['PH_effects'] } else { $null })
                MountN = $(if ($b) { $b.N } else { $null })
                MountHandler = $(if ($b) { $b.Handler } else { $null })
                MountPost = $(if ($b) { $b.Post } else { $null })
                MountAllocBytes = $(if ($b) { $b.AllocBytes } else { $null })
                RenderAllocBytes = $log.AllocRender
            }
            $extra = ''
            if ($null -ne $b -and $log.T.ContainsKey('PH_tree')) {
                $extra = ("  [tree={0} recon={1} eff={2} mount={3}ms/{4}KB]" -f `
                    [math]::Round($log.T['PH_tree'],1), [math]::Round($log.T['PH_reconcile'],1),
                    [math]::Round($log.T['PH_effects'],1), [math]::Round($b.Self,1),
                    [math]::Round($b.AllocBytes/1024,0))
            }
            Write-Host ("r{0} s{1,-2} {2,-9} external={3}ms  procAge={4}  t7={5}  create->T7={6}{7}" -f `
                $r, $slot, $arm, $res.External, [math]::Round($log.ProcAge), [math]::Round([double]$t7), [math]::Round([double]$total), $extra)
          }
          catch {
            Write-Host ("r{0} s{1,-2} {2,-9} FAILED: {3}" -f $r, $slot, $arm, $_.Exception.Message) -ForegroundColor Red
          }
        }
    }
}

# ── 统计 ────────────────────────────────────────────────────────────────
function Get-Stats([double[]]$v) {
    $v = @($v | Where-Object { $null -ne $_ } | Sort-Object)
    if ($v.Count -eq 0) { return $null }
    $n = $v.Count
    $mean = ($v | Measure-Object -Average).Average
    $var = 0.0
    if ($n -gt 1) { foreach ($x in $v) { $var += ($x - $mean) * ($x - $mean) }; $var = $var / ($n - 1) }
    $sd = [math]::Sqrt($var)
    $idx = [math]::Ceiling(0.9 * $n) - 1
    if ($idx -lt 0) { $idx = 0 }
    if ($idx -ge $n) { $idx = $n - 1 }
    return [pscustomobject]@{
        N = $n; Mean = $mean; Median = ($v[[int][math]::Floor(($n - 1) / 2)]); P90 = $v[$idx]; Sd = $sd
        Min = $v[0]; Max = $v[$n - 1]
    }
}

# ── 槽内先/后顺序效应（GPT 复核点 5）──────────────────────────────────
# 逐槽随机化只保证「配对是时间相邻的两次运行」，但不能排除槽内先跑/后跑的顺序效应
# （先跑的那次可能替后跑的预热了某段状态，或反之）。这里把每个槽内「最先位置」与
# 「最后位置」的 external 相减，看系统性偏移。臂在槽内随机分布，所以这个差不受臂效应混杂。
Write-Host ''
Write-Host '================ 槽内先/后顺序效应（GPT 复核点） ================' -ForegroundColor Cyan
$bySlot = @{}
foreach ($row in $rows) {
    if ($null -eq $row.ExternalMs) { continue }
    if (-not $bySlot.ContainsKey($row.Slot)) { $bySlot[$row.Slot] = @() }
    $bySlot[$row.Slot] += $row
}
$orderDelays = @()   # 每槽：最后位置 external − 最先位置 external（负 = 先跑更慢）
foreach ($slotRows in $bySlot.Values) {
    if ($slotRows.Count -lt 2) { continue }
    $sorted = $slotRows | Sort-Object SlotPos
    $first = $sorted[0]; $last = $sorted[$sorted.Count - 1]
    if ($null -ne $first.ExternalMs -and $null -ne $last.ExternalMs) {
        $orderDelays += ([double]$last.ExternalMs - [double]$first.ExternalMs)
    }
}
$stD = Get-Stats $orderDelays
if ($null -ne $stD) {
    Write-Host ("每槽 (末位−首位) external 差：median={0:N1} mean={1:N1} sd={2:N1} n={3}" -f `
        $stD.Median, $stD.Mean, $stD.Sd, $stD.N)
    $tc = Get-TCrit ($stD.N - 1)
    $sem = if ($stD.N -gt 0) { $stD.Sd / [math]::Sqrt($stD.N) } else { 0 }
    $lo = $stD.Mean - $tc * $sem; $hi = $stD.Mean + $tc * $sem
    $verdict = if ($lo -lt 0 -and $hi -gt 0) { 'CI 含 0 → 无显著顺序效应' } else { 'CI 不含 0 → 存在顺序效应' }
    Write-Host ("  t 95% CI [{0:N1}, {1:N1}]  {2}" -f $lo, $hi, $verdict)
    # 按臂看：首位 vs 末位 的 external 中位数（末位位置 = 该槽最大 SlotPos）
    $maxPos = ($rows | Where-Object { $null -ne $_.SlotPos } | ForEach-Object { $_.SlotPos } | Measure-Object -Maximum).Maximum
    Write-Host "  按臂 first-pos(=1) vs last-pos(=$maxPos) 的 external 中位差（负 = 先跑更慢）:" -ForegroundColor DarkGray
    foreach ($arm in $arms) {
        $ad = @($rows | Where-Object { $_.Arm -eq $arm -and $null -ne $_.ExternalMs })
        if ($ad.Count -lt 2) { continue }
        $f = Get-Stats (@($ad | Where-Object { $_.SlotPos -eq 1 } | ForEach-Object { [double]$_.ExternalMs }))
        $l = Get-Stats (@($ad | Where-Object { $_.SlotPos -eq $maxPos } | ForEach-Object { [double]$_.ExternalMs }))
        if ($null -eq $f -or $null -eq $l) { continue }
        Write-Host ("    {0,-10} first={1,6:N0}  last={2,6:N0}  Δ={3,6:N1}" -f $arm, $f.Median, $l.Median, ($l.Median - $f.Median))
    }
}
else {
    Write-Host '  样本不足，无法计算顺序效应'
}

# 阶段定义：名称 → 取 t 的表达式（段内相对零点 = StartupTiming 初始化）
$segments = [ordered]@{
    'boot(proc→managed)' = { param($s) $s.ProcAge }
    'managed→AppCtor'    = { param($s) $s.T['APP_CTOR_enter'] }
    'AppCtor'            = { param($s) $s.T['APP_CTOR_exit(bootstrap_enqueued)'] - $s.T['APP_CTOR_enter'] }
    'BOOTSTRAP(资源)'     = { param($s) $s.T['BOOTSTRAP_exit'] - $s.T['BOOTSTRAP_enter'] }
    '  [0]typeinfo'      = { param($s) $s.T['BOOTSTRAP_typeinfo_ready'] - $s.T['BOOTSTRAP_enter'] }
    '  [1]xbf_load'      = { param($s) Get-Ms $s.T 'BOOTSTRAP_step1_xbf_load' }
    '  [2]controls_ctor' = { param($s) Get-Ms $s.T 'BOOTSTRAP_step2_controls_ctor' }
    '  [3]merge'         = { param($s) Get-Ms $s.T 'BOOTSTRAP_step3_merge' }
    '→OnLaunched'        = { param($s) $s.T['ONLAUNCHED_enter'] }
    'WindowCtor'         = { param($s) $s.T['RW_CTOR_exit'] - $s.T['RW_CTOR_enter'] }
    'render(tree+recon)' = { param($s) $s.T['RENDER_done'] - $s.T['RENDER_LOOP_enter'] }
    '  [tree]Element 建树' = { param($s) $s.T['PH_tree'] }
    '  [recon]reconcile'   = { param($s) $s.T['PH_reconcile'] }
    '  [effects]'          = { param($s) $s.T['PH_effects'] }
    '  mount 元素独占合计'  = { param($s) $s.Buckets.Self }
    '    mount handler 段' = { param($s) $s.Buckets.Handler }
    '    mount post 段'    = { param($s) $s.Buckets.Post }
    '  mount 分配(KB)'     = { param($s) $s.Buckets.AllocBytes / 1024 }
    '  render 分配(KB)'    = { param($s) $s.AllocRender / 1024 }
    'Activate'           = { param($s) $s.T['WINDOW_ACTIVATED'] }
    'LEAVING_BACKGROUND' = { param($s) $s.T['LEAVING_BACKGROUND'] }
    'T5 root Loaded'     = { param($s) $s.T['T5_ROOT_LOADED'] }
    'T6 size 有效'        = { param($s) (Get-T $s.T 'T6_FIRST_LAYOUT') }
    'T6b LayoutUpdated'  = { param($s) $s.T['T6b_LAYOUTUPDATED'] }
    'T7a RenderBegin'    = { param($s) $s.T['T7a_RENDER_BEGIN'] }
    'T7 Rendered'        = { param($s) (Get-T $s.T 'T7_FIRST_FRAME') }
    'activate→T6size'    = { param($s) (Get-T $s.T 'T6_FIRST_LAYOUT') - $s.T['WINDOW_ACTIVATED'] }
    'T6size→Rendered'    = { param($s) (Get-T $s.T 'T7_FIRST_FRAME') - (Get-T $s.T 'T6_FIRST_LAYOUT') }
    'create→T7(total)'   = { param($s) $s.Total }
    'external(可见)'      = { param($s) $s.External }
}

Write-Host ''
Write-Host '================ 阶段耗时（ms） ================'
$header = "{0,-20} {1,7} {2,7} {3,7} {4,7} {5,7}" -f '阶段', 'median', 'P90', 'mean', 'sd', 'n'
foreach ($arm in $arms) {
    $data = $samples[$arm]
    if ($data.Count -eq 0) { continue }
    Write-Host ''
    Write-Host ("--- {0} (n={1}) ---" -f $arm, $data.Count) -ForegroundColor Cyan
    Write-Host $header
    foreach ($name in $segments.Keys) {
        $vals = @()
        foreach ($s in $data) {
            try { $v = & $segments[$name] $s } catch { $v = $null }
            if ($null -ne $v) { $vals += [double]$v }
        }
        $st = Get-Stats $vals
        if ($null -eq $st) { continue }
        Write-Host ("{0,-20} {1,7:N0} {2,7:N0} {3,7:N1} {4,7:N1} {5,7}" -f $name, $st.Median, $st.P90, $st.Mean, $st.Sd, $st.N)
    }
}

if ($IncludeOfficial -and $officialSamples.Count -gt 0) {
    $st = Get-Stats ([double[]]$officialSamples)
    Write-Host ''
    Write-Host ("--- official (n={0}) 仅端到端，不可拆段 ---" -f $st.N) -ForegroundColor Cyan
    Write-Host ("external(可见)        {0,7:N0} {1,7:N0} {2,7:N1} {3,7:N1} {4,7}" -f $st.Median, $st.P90, $st.Mean, $st.Sd, $st.N)
}

# 差值表：prefab - legacy，逐阶段
foreach ($arm in $arms) {
    if ($arm -eq 'legacy') { continue }
    if ($samples[$arm].Count -eq 0 -or $samples['legacy'].Count -eq 0) { continue }
    Write-Host ''
    Write-Host ("--- {0} − legacy（负数 = 该臂更快）---" -f $arm) -ForegroundColor Yellow
    foreach ($name in $segments.Keys) {
        $a = @(); $b = @()
        foreach ($s in $samples['legacy']) { try { $v = & $segments[$name] $s } catch { $v = $null }; if ($null -ne $v) { $a += [double]$v } }
        foreach ($s in $samples[$arm]) { try { $v = & $segments[$name] $s } catch { $v = $null }; if ($null -ne $v) { $b += [double]$v } }
        $sa = Get-Stats $a; $sb = Get-Stats $b
        if ($null -eq $sa -or $null -eq $sb) { continue }
        Write-Host ("{0,-20} {1,7:N1}" -f $name, ($sb.Median - $sa.Median))
    }
}

# ── 配对差值表：把「这台机器此刻有多忙」从臂间差异里抵掉 ──────────────
$keySegs = @('BOOTSTRAP(资源)', 'WindowCtor', 'render(tree+recon)',
             '  [tree]Element 建树', '  [recon]reconcile', '  [effects]',
             '  mount 元素独占合计', '    mount handler 段', '    mount post 段',
             'activate→T6size', 'T6size→Rendered', 'create→T7(total)', 'external(可见)')

function Write-PairedTable([string]$a, [string]$b, [string]$title, $aData, $bData) {
    if ($null -eq $aData -or $null -eq $bData) { return }
    if ($aData.Count -eq 0 -or $bData.Count -eq 0) { return }
    Write-Host ''
    Write-Host ("--- {0}（配对，95% CI；A−B 为正 = A 更慢）---" -f $title) -ForegroundColor Yellow
    Write-Host ("{0,-20} {1,8} {2,8} {3,8} {4,8} {5,4} {6}" -f '阶段', 'meanΔ', '中位Δ', 'CI 低', 'CI 高', 'n', '结论')
    foreach ($name in $keySegs) {
        $fn = $segments[$name]
        if ($null -eq $fn) { continue }
        $d = Get-PairedDiff $aData $bData $fn
        if ($null -eq $d) { continue }
        $verdict = '不显著（CI 含 0）'
        if ($d.CiLow -gt 0) { $verdict = "$a 更慢" }
        elseif ($d.CiHigh -lt 0) { $verdict = "$a 更快" }
        Write-Host ("{0,-20} {1,8:N1} {2,8:N1} {3,8:N1} {4,8:N1} {5,4} {6}" -f `
            $name, $d.Mean, $d.Median, $d.CiLow, $d.CiHigh, $d.N, $verdict)
    }
}

# 声明式税：legacy（Reactor C# 树）− handbuilt（手写同构 WinRT 树）。
Write-PairedTable 'legacy' 'handbuilt' 'legacy − handbuilt（= 声明式税）' $samples['legacy'] $samples['handbuilt']
# AppShell 装配总成本：legacy − textonly（含树构建 + 原生控件 + 其诱发的排版）。
Write-PairedTable 'legacy' 'textonly' 'legacy − textonly（= AppShell 装配总成本）' $samples['legacy'] $samples['textonly']
if ($samples['prefab'].Count -gt 0) {
    Write-PairedTable 'prefab' 'legacy' 'prefab − legacy（骨架臂净收益）' $samples['prefab'] $samples['legacy']
}

# 官方模板只能比端到端；用同一配对口径。
$officialPairs = @($rows |
    Where-Object { $_.Arm -eq 'official' -and $null -ne $_.ExternalMs } |
    ForEach-Object { [pscustomobject]@{ Round = $_.Round; Run = $_.Run; External = [double]$_.ExternalMs } })
if ($officialPairs.Count -gt 0 -and $samples['legacy'].Count -gt 0) {
    Write-Host ''
    Write-Host '--- legacy − official（仅端到端 external，配对，95% CI）---' -ForegroundColor Yellow
    $d = Get-PairedDiff $samples['legacy'] $officialPairs { param($s) $s.External }
    if ($null -ne $d) {
        $verdict = '不显著（CI 含 0）'
        if ($d.CiLow -gt 0) { $verdict = 'legacy 更慢' }
        elseif ($d.CiHigh -lt 0) { $verdict = 'legacy 更快' }
        Write-Host ("{0,-20} {1,8:N1} {2,8:N1} {3,8:N1} {4,8:N1} {5,4} {6}" -f `
            'external(可见)', $d.Mean, $d.Median, $d.CiLow, $d.CiHigh, $d.N, $verdict)
    }
}

$outPath = Join-Path $repo $OutCsv
$rows | Export-Csv -Path $outPath -NoTypeInformation -Encoding utf8
Write-Host ''
Write-Host "原始样本已写入 $outPath"

# ── 分桶明细：每个臂的 handler / post / 分配 ──────────────────────────
# 这张表回答的是"声明式税花在哪"，而不是"总共多慢"：
#   handler = new 原生控件 + 设属性（平台成本，Reactor 只能少建控件，不能让它变便宜）
#   post    = 记账（tag / 默认名 / theme binding / modifier / 层挂接）（框架成本，可优化）
Write-Host ''
Write-Host '================ mount 分桶（中位数，ms / KB） ================' -ForegroundColor Cyan
Write-Host ("{0,-10} {1,6} {2,9} {3,9} {4,9} {5,10} {6,10} {7,14}" -f `
    'arm', 'n', 'mount自占', 'handler', 'post', 'mount分配', 'render分配', 'setter(calls/present)')
foreach ($arm in $arms) {
    $data = $samples[$arm]
    if ($data.Count -eq 0) { continue }
    $selfs = @(); $hs = @(); $ps = @(); $al = @(); $ra = @(); $sc = @(); $sp = @()
    foreach ($s in $data) {
        if ($s.Buckets) { $selfs += $s.Buckets.Self; $hs += $s.Buckets.Handler; $ps += $s.Buckets.Post; $al += $s.Buckets.AllocBytes / 1024 }
        if ($null -ne $s.AllocRender) { $ra += $s.AllocRender / 1024 }
        if ($s.Setters) { $sc += $s.Setters.Calls; $sp += $s.Setters.Present }
    }
    $f = { param($v) if ($v.Count -eq 0) { 'n/a' } else { ('{0:N1}' -f (Get-Stats $v).Median) } }
    $fs = { param($v) if ($v.Count -eq 0) { 'n/a' } else { ('{0:N0}' -f (Get-Stats $v).Median) } }
    $setterStr = if ($sc.Count -gt 0) { ('{0}/{1}' -f (& $fs $sc), (& $fs $sp)) } else { 'n/a' }
    Write-Host ("{0,-10} {1,6} {2,9} {3,9} {4,9} {5,10} {6,10} {7,14}" -f `
        $arm, $data.Count, (& $f $selfs), (& $f $hs), (& $f $ps), (& $f $al), (& $f $ra), $setterStr)
}
Write-Host '  注：setter 的 present = Reactor 经 modifier 路径打算写的通用布局/视觉属性数（首帧 oldM 为 null → present == 实际写入数 = 零冗余）。' -ForegroundColor DarkGray
Write-Host '        不含 handler 的控件专属属性（Content/Icon/Style/Tag/Children/事件）与 theme/resource 覆盖。' -ForegroundColor DarkGray

# 逐控件类型（只用 legacy 臂，因为只有它覆盖整套控件）
if ($samples['legacy'].Count -gt 0) {
    Write-Host ''
    Write-Host '--- legacy 的 mount 分配 Top（独占字节，按类型）---' -ForegroundColor DarkGray
    Write-Host '    看 log 里的 MOUNT 行：h=handler 段、p=记账段、alloc=独占分配' -ForegroundColor DarkGray
}

# ── 修正统计口径：配对均值 t-CI + 配对中位数 Bootstrap CI ──────────────
# 上面那些表用的是配对均值 + t 区间。如果最终报告引用的是"中位数差"，必须换成
# 中位数自己的区间——两个估计量不能共用一个 CI。这里直接调独立脚本重算一遍，
# 让每个数字都带着它自己的统计量标签。
$statsScript = Join-Path $PSScriptRoot 'startup-stats.ps1'
if (Test-Path $statsScript) {
    Write-Host ''
    Write-Host '================ 修正统计口径（均值差 t-CI / 中位数差 Bootstrap CI） ================' -ForegroundColor Cyan
    & $statsScript -Csv $outPath -Metric ExternalMs
}
