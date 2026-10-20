# 无人值守跑「环境钩子实验室」（TestShell 菜单第 23 项，W1.6 那一族的运行期验收）。
#
# 与 diag-run.ps1 的分工：那条脚本服务于压测页——它等的是 ReactorRuns/<runId>/summary.json，
# 而那个归档目录只有 FactoryProbePage 会写。环境钩子页不产压测归档，它产
# LocalState\env-hooks.ndjson：每次渲染一行十条钩子读数 + 一行窗口宿主层读数。本脚本就围着这个文件取证。
#
# 为什么这一族能在没人动手的情况下验一半：
# UseWindowSize / UseBreakpoint 的触发源是 Window.SizeChanged，而应用内部
# ApplicationView.TryResizeView / TryEnterFullScreenMode 改窗口尺寸走的是同一个事件
# （真人拖边框也是它）。页面里的"自动驾驶"就是靠这两条把 900 断点来回跨两次，
# 于是"订阅接上 → 状态更新 → 组件重渲染"三步在文件里各留可比对的证据。
# 剩下几条（切主题 / 高对比度 / 跨屏 DPI / 关动画效果）要改的是系统设置，
# 那是本机可用性，脚本不动它，仍然挂在真人验收上。
#
# 2026-10-20 起这一脚本同时服务 W2.1（窗口宿主层）：页面⑥那一行读的是
# ReactorApp.PrimaryWindow 那个对象本身（id / Dpi / DipScale / IsActive / IsVisible /
# Spec.Title）并单独计数 ReactorWindow 自己的四条事件。它抓出过一条静态面全绿的错：
# 首帧跑在挂窗口之前，于是官方能拿到窗口的地方我们给的是 null（见 api-gap.md §23）。
#
# 用法：.\diag-env-hooks.ps1 [-NoBuild] [-WaitSec 75]
# 退出码：0 拿到证据，1 没跑成。
param([switch]$NoBuild, [int]$WaitSec = 75)
$ErrorActionPreference = 'Continue'
$proj = 'D:\fluentapps\repos\test\ReactorForUWP\UwpApp\UwpApp.csproj'
$base = 'D:\fluentapps\repos\test\ReactorForUWP\UwpApp\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64'
$identity = '996f8761-686b-4dd5-b261-7301ef0e55a5'   # Package.appxmanifest / Identity Name
$evidenceName = 'env-hooks.ndjson'

# 1) 构建。--no-restore：包资产齐（obj/project.assets.json 在），不要为验证去碰网络。
if (-not $NoBuild) {
  $build = dotnet build $proj -p:Platform=x64 --no-restore 2>&1
  if ($LASTEXITCODE -ne 0) {
    "=== BUILD FAILED ==="
    $build | Select-String -Pattern 'error' | Select-Object -First 15
    exit 1
  }
  $build | Select-String -Pattern '警告|错误|已成功' | Select-Object -Last 3
}

# 2) 定位包：InstallLocation 就是松散布局的 AppX 目录，LocalState 在包数据目录下。
$appx = Get-AppxPackage -Name $identity -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $appx) {
  "=== 未安装 $identity：先在 VS 里部署一次（F5 或右键部署），再重跑本脚本 ==="
  exit 1
}
"package    = $($appx.PackageFamilyName)"
"install    = $($appx.InstallLocation)"
if ($appx.Status -ne 'Ok') { "=== 包状态异常：$($appx.Status) ===" ; exit 1 }

$pkgDir = Join-Path $env:LOCALAPPDATA ("Packages\" + $appx.PackageFamilyName)
$localState = Join-Path $pkgDir 'LocalState'
if (-not (Test-Path $localState)) { New-Item -ItemType Directory -Force -Path $localState | Out-Null }
$evidence = Join-Path $localState $evidenceName

# 3) 杀旧进程 + 同步产物。库 DLL 是 ProjectReference 的产物，改框架代码必须一起换。
Get-Process -Name UwpApp -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 1
foreach ($f in 'UwpApp.dll', 'UwpApp.exe', 'Reactor.uwp.dll', 'Reactor.Uwp.Native.dll') {
  $src = Join-Path $base $f
  if (Test-Path $src) { Copy-Item $src (Join-Path $appx.InstallLocation $f) -Force }
  else { "=== 缺 $f，本轮没同步它 ===" }
}

# 4) 冷启动落在第 23 页；写自动驾驶开关；把上轮证据挪走（保留一份 .prev 便于对比）。
Set-Content -Path (Join-Path $localState 'probe-mode.txt') -Value '23' -Encoding ASCII
Set-Content -Path (Join-Path $localState 'env-hooks-autopilot.txt') -Value 'run' -Encoding ASCII
if (Test-Path $evidence) {
  Move-Item $evidence (Join-Path $localState 'env-hooks.prev.ndjson') -Force
}

# 5) 启动，等文件里攒够证据：初帧 1 行 + 三步各 1 行 + 每步触发的重渲染 + autopilot_done。
Start-Process "shell:AppsFolder\$($appx.PackageFamilyName)!App"
$deadline = (Get-Date).AddSeconds($WaitSec)
$done = $false
while ((Get-Date) -lt $deadline) {
  Start-Sleep -Seconds 2
  if (Test-Path $evidence) {
    $raw = @(Get-Content $evidence -ErrorAction SilentlyContinue | Where-Object { $_.Trim() })
    if ($raw -match '"evt":"autopilot_done"') { $done = $true; break }
  }
}
$p = Get-Process -Name UwpApp -ErrorAction SilentlyContinue | Sort-Object StartTime -Descending | Select-Object -First 1
if ($p) { "alive pid=$($p.Id) Responding=$($p.Responding)" } else { "EXITED（可能崩了）" }
"autopilot_done = $done"

if (-not (Test-Path $evidence)) {
  "=== 没有 $evidenceName：页面没挂上或写盘失败 ==="
  exit 1
}

# 6) 静置 4 秒：环境不再变的话，不该有新的渲染行进来（防止"钩子自己触发重渲染"的自激环）。
Start-Sleep -Seconds 4
$lines = @(Get-Content $evidence | Where-Object { $_.Trim() })
$beforeIdle = $lines.Count
Start-Sleep -Seconds 4
$afterIdle = @(Get-Content $evidence | Where-Object { $_.Trim() }).Count
"idle_growth  = $($afterIdle - $beforeIdle)（应为 0）"

# 7) 读数归档与结论。
"=== $evidenceName（$($lines.Count) 行）==="
$lines | ForEach-Object { $_ }

$reads = @()
foreach ($l in $lines) {
  try {
    $o = $l | ConvertFrom-Json
    if ($null -ne $o.render) { $reads += $o }
  } catch { }
}
"`n=== 结论 ==="
"读数行数   = $($reads.Count)"
if ($reads.Count -gt 0) {
  $first = $reads[0]; $last = $reads[-1]
  "尺寸序列   = " + (($reads | ForEach-Object { "$($_.width)X$($_.height)" }) -join ' -> ')
  "断点序列   = " + (($reads | ForEach-Object { "900:$($_.wide900) 1400:$($_.ultrawide1400)" }) -join ' | ')
  "渲染计数   = $(($reads | ForEach-Object { $_.render }) -join ',')"
  "首次读数   = scheme=$($first.scheme) HC=$($first.highContrast)/$($first.hcScheme) reducedMotion=$($first.reducedMotion) dpi=$($first.dpi)"
  "末次读数   = scheme=$($last.scheme) HC=$($last.highContrast)/$($last.hcScheme) reducedMotion=$($last.reducedMotion) dpi=$($last.dpi)"
  $widths = @($reads | ForEach-Object { $_.width } | Sort-Object -Unique)
  "不同宽度数 = $($widths.Count)（>=2 才算 SizeChanged 真的把新值推进来了）"
}
$events = @()
foreach ($l in $lines) {
  try { $o = $l | ConvertFrom-Json; if ($null -ne $o.evt) { $events += "  $($o.evt): $($o.detail)" } } catch { }
}
if ($events.Count) { "窗口/自动驾驶事件:`n" + ($events -join "`n") }

# 9) W2.1 窗口宿主层（ReactorWindow / UseWindow）单独一段结论。
# 这一段量的是"窗口对象那一半"，与上面的 ④（UseWindowSize 钩子）分账：两条共用
# Window.SizeChanged 这一个平台事件，各自计数才看得出是不是只接上了一条。
"`n=== W2.1 窗口宿主层 ==="
$winReads = @($reads | Where-Object { $null -ne $_.window })
"带 window 字段的读数行 = $($winReads.Count) / $($reads.Count)"
if ($reads.Count -gt 0) {
  $r1 = $reads[0].window
  "第 1 帧的 UseWindow = $r1"
  if ($r1 -like 'UseWindow()=null*') {
    "=== 挂早了没？第 1 帧拿不到窗口（官方那一帧拿得到）——OnLaunched 的首帧顺序被改回去了 ==="
  }
  $lastWin = $winReads[-1].window
  "末帧的 UseWindow   = $lastWin"
}
$sizeEvts   = @($events | Where-Object { $_ -match 'win_size_changed' }).Count
$dpiEvts    = @($events | Where-Object { $_ -match 'win_dpi_changed' }).Count
$actEvts    = @($events | Where-Object { $_ -match 'win_activated' }).Count
$deactEvts  = @($events | Where-Object { $_ -match 'win_deactivated' }).Count
"ReactorWindow 事件计数 = size:$sizeEvts dpi:$dpiEvts act:$actEvts deact:$deactEvts"
# 钩子那一路的窗口变化次数 = 读数行数 - 1（第 1 帧不是事件推的）
"两条路对照            = 钩子推的渲染 $(($reads.Count - 1)) 次 vs 窗口对象报的 size 事件 $sizeEvts 次"
if ($sizeEvts -eq 0 -and $reads.Count -gt 1) {
  "=== 钩子在动而 ReactorWindow.SizeChanged 一次没报：窗口那半条订阅没接上 ==="
}

# 8) 收工：关掉应用，别留一个被脚本缩放过的小窗口在本机上。
Get-Process -Name UwpApp -ErrorAction SilentlyContinue | Stop-Process -Force
Remove-Item (Join-Path $localState 'env-hooks-autopilot.txt') -Force -ErrorAction SilentlyContinue
"`napp stopped / autopilot 开关已删（证据文件留在 $evidenceName）"
