# 无人值守跑「内联组件探针」（TestShell 菜单第 27 项，W4.1 那一族的<b>第四档</b>验收）。
#
# 【五条脚本各证一层，读数不许互借】
#   diag-run.ps1            —— 压测页，等 ReactorRuns/<runId>/summary.json（只有 FactoryProbePage 写）。
#   diag-env-hooks.ps1      —— 环境钩子 + 窗口宿主层，等 env-hooks.ndjson。
#   diag-frame-nav.ps1      —— 裸平台 Frame，量"UWP 能导航到什么"。
#   diag-frame-interop.ps1  —— 接好之后的 Frame / 反向嵌入那三族。
#   diag-command-host.ps1   —— 命令宿主（唯一一条要从外面投键的）。
#   本脚本                  —— 内联函数组件：<b>一条都不需要外部输入</b>的那一档。
#
# 【为什么这一族不需要投键、也不需要改系统设置】它量的是协调器<b>自己的</b>三条闸门
# （RenderEachTime 每轮都渲染 / Memo 依赖没变就不渲染 / Memo 只被自己的状态戳动）。
# 触发源全在应用内部：父级 setState、内联组件自己的 setState、整块卸载重挂。
# 与 §23 那一轮"首帧拿不到窗口"不同——那种要平台配合的判据才必须人到机器前面，
# 这一族的每一条都能自己跑出来。<b>做不到自己验的族不要往这一条上挂。</b>
#
# 【红线在判什么】九步各一条主判据 + 三条量具自检：
#   每轮的 delta 必须是"只有该动的那一块动了"；totals 一律写成<b>正好 N 次</b>
#   （不是"至少 N"——上一轮量具的教训：空转轮里"重复型/计数型"判据双双读绿）。
#   R7 是这一族最硬的一条：跳过重渲染那一轮有没有换掉声明元素，只能靠
#   "自渲染那一行读出来的 tick"分开——tick=0 就是拿挂载那份旧闭包渲染的。
#
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File .\diag-inline-component.ps1 [-NoBuild] [-WaitSec 90]
# 退出码：0 完整一轮且红线全过；1 没跑成（没证据 / 进程死了）；2 跑完了但红线有 FAIL。
param([switch]$NoBuild, [int]$WaitSec = 90)
$ErrorActionPreference = 'Continue'
$proj = 'D:\fluentapps\repos\test\ReactorForUWP\UwpApp\UwpApp.csproj'
$base = 'D:\fluentapps\repos\test\ReactorForUWP\UwpApp\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64'
$identity = '996f8761-686b-4dd5-b261-7301ef0e55a5'   # Package.appxmanifest / Identity Name
$evidenceName = 'inline-component.ndjson'
$switchName = 'inline-component-autopilot.txt'
$pageIndex = '27'                                     # TestShell 数组下标（加在末尾，不许挪号）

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

# 4) 冷启动落在第 27 页；写自动驾驶开关；把上轮证据挪走（保留一份 .prev 便于对比）。
Set-Content -Path (Join-Path $localState 'probe-mode.txt') -Value $pageIndex -Encoding ASCII
Set-Content -Path (Join-Path $localState $switchName) -Value 'run' -Encoding ASCII
if (Test-Path $evidence) {
  Move-Item $evidence (Join-Path $localState 'inline-component.prev.ndjson') -Force
}

# 5) 启动，等 autopilot 跑完九步（每步约 0.75 秒，整轮 < 10 秒；WaitSec 只兜底）。
Start-Process "shell:AppsFolder\$($appx.PackageFamilyName)!App"
$deadline = (Get-Date).AddSeconds($WaitSec)
$done = $false
while ((Get-Date) -lt $deadline) {
  Start-Sleep -Seconds 2
  if (Test-Path $evidence) {
    $raw = @(Get-Content $evidence -ErrorAction SilentlyContinue | Where-Object { $_.Trim() })
    if ($raw -match '"evt":"probe_done"') { $done = $true; break }
  }
}
$p = Get-Process -Name UwpApp -ErrorAction SilentlyContinue | Sort-Object StartTime -Descending | Select-Object -First 1
$alive = $null -ne $p
if ($alive) { "alive pid=$($p.Id) Responding=$($p.Responding)" } else { "EXITED（可能崩了）" }
"probe_done     = $done"

if (-not (Test-Path $evidence)) {
  "=== 没有 $evidenceName：页面没挂上或写盘失败 ==="
  exit 1
}

# 6) 静置 4 秒：环境不再变的话不该有新行进来（内联组件在自己的渲染里戳自己 = 自激环）。
$beforeIdle = @(Get-Content $evidence | Where-Object { $_.Trim() }).Count
Start-Sleep -Seconds 4
$afterIdle = @(Get-Content $evidence | Where-Object { $_.Trim() }).Count
"idle_growth  = $($afterIdle - $beforeIdle)（应为 0）"

# 7) 读数归档。
$lines = @(Get-Content $evidence | Where-Object { $_.Trim() })
"=== $evidenceName（$($lines.Count) 行）==="
$lines | ForEach-Object { $_ }

$rows = @()
foreach ($l in $lines) {
  try {
    $o = $l | ConvertFrom-Json
    if ($null -ne $o.evt) { $rows += [pscustomobject]@{ evt = $o.evt; seq = $o.seq; detail = $o.detail } }
  } catch { }
}

function DetailOf($evt) { @($rows | Where-Object { $_.evt -eq $evt } | ForEach-Object { $_.detail }) }
function Field($detail, $name) {
  $m = [regex]::Match($detail, [regex]::Escape($name) + '=([^\s]+)')
  if ($m.Success) { return $m.Groups[1].Value } else { return $null }
}

$renders = @(DetailOf 'inline_render')
$steps = @(DetailOf 'step_result')
$cleanups = @(DetailOf 'cleanup')
$mounts = @(DetailOf 'effect_mount')
$drivers = @(DetailOf 'driver_failed')
$doneRow = @(DetailOf 'probe_done')

# 每一块的渲染次数（从"每块最后一次的 total="读，而不是数行数：数行数会把同一次渲染写两行算重）。
function LastTotal($name) {
  $hit = @($renders | Where-Object { $_ -match ('name=' + $name + ' ') })
  if ($hit.Count -eq 0) { return $null }
  return [int](Field $hit[-1] 'total')
}
function RowOf($name, $phase) {
  @($renders | Where-Object { $_ -match ('name=' + $name + ' ') -and $_ -match ('phase=' + $phase + ' ') })
}
function NamesInDelta($delta) {
  if ([string]::IsNullOrWhiteSpace($delta) -or $delta -eq '-') { return @() }
  return @(($delta -split ',') | ForEach-Object { ($_ -split '\+')[0] })
}
function StepByName($name) { @($steps | Where-Object { $_ -match ('name=' + [regex]::Escape($name) + ' ') })[0] }

"`n=== 计数读数 ==="
"func         = $(LastTotal 'func')"
"memo_stable  = $(LastTotal 'memo_stable')"
"memo_var     = $(LastTotal 'memo_var')"
"class_child  = $(LastTotal 'class_child')"
"cleanup 行数 = $($cleanups.Count) / effect_mount 行数 = $($mounts.Count) / driver_failed = $($drivers.Count)"
"阶段收尾行数 = $($steps.Count)（应为 9）"
$renders | ForEach-Object { "  render: $_" }

# 8) 红线。
"`n=== 红线 ==="
$redFail = 0
function Red($name, $ok, $note) {
  if ($ok) { "  PASS  $name" }
  else { "  FAIL  $name — $note" ; $script:redFail++ }
}

# R0 量具自检：九步都走完、没有推动口失败、进程活着。这三条不成立时下面全读不得。
Red 'R0 完整一轮（probe_done + 九个 step_result）' ($done -and $steps.Count -eq 9) `
  "probe_done=$done，step_result=$($steps.Count) 行"
Red 'R0b 自动驾驶没有一处推不动（driver_failed=0）' ($drivers.Count -eq 0) `
  ($drivers -join ' | ')

# R1 这一族绝不允许崩：hook 顺序错位会抛 HookOrderException，进程当场没。
Red 'R1 进程还活着（本族纯挂树，崩了只能解释成接线有 bug）' $alive '进程中途退出'

# R2 RenderEachTime 每轮都重渲染：挂载 1 + 父级 4 轮 + 重挂 1 = 正好 6 次。
$funcTotal = LastTotal 'func'
Red 'R2 RenderEachTime 每轮都渲染（正好 6 次：挂载 + 父级四轮 + 重挂）' ($funcTotal -eq 6) `
  "实际 $funcTotal"

# R3 Memo(null 依赖) 不随父级重渲染，但响应自己的状态：挂载 1 + 自渲染 2 + 重挂 1 = 正好 4 次。
$memoStable = LastTotal 'memo_stable'
Red 'R3 Memo 无依赖：只挂载 + 自渲染（正好 4 次，父级四轮一次都不涨）' ($memoStable -eq 4) `
  "实际 $memoStable"

# R3b 反向判据：四个父级轮那四行的 delta 里【不许】出现 memo_stable。
$parentSteps = @('父级第 1 轮', '父级第 2 轮', '父级第 3 轮')
$leak = @($parentSteps | Where-Object { (NamesInDelta (Field (StepByName $_) 'delta')) -contains 'memo_stable' })
Red 'R3b 父级每一轮的 delta 里都没有 memo_stable（写反闸门就是这里响）' ($leak.Count -eq 0) `
  ("泄漏在 " + ($leak -join '、'))

# R4 自渲染那两步只动 memo_stable 一块（"子组件只重渲染自己那一截"）。
function OnlyMoved($name, $expect) {
  $s = StepByName $name
  if ($null -eq $s) { return "没有这一行" }
  # 【PowerShell 的摊平坑，别改回不加 @ 的写法】函数 return 单元素数组时，PowerShell 会把它
  # 摊平成一个字符串——于是 `$moved.Count` 仍是 1（标量也假装自己有 Count），而 `$moved[0]`
  # 取到的是<b>首字符</b> 'm' 而不是元素 'memo_stable'，这条红线会假红。
  # 读数本身在这一步是对的，红的是判据脚本自己。
  $moved = @(NamesInDelta (Field $s 'delta'))
  if ($moved.Count -ne 1) { return "动了 $($moved -join ',')" }
  if ($moved[0] -ne $expect) { return "动的是 $($moved[0])" }
  return $null
}
$onlyA = OnlyMoved 'memo 自渲染（不带动父级）' 'memo_stable'
Red 'R4 戳 memo 自己只渲染它那一截（func / class_child / memo_var 都不动）' ($null -eq $onlyA) `
  "$onlyA"

# R5 非空依赖：只有换值那一轮涨一次。挂载 1 + 换依赖 1 + 重挂 1 = 正好 3 次。
$memoVar = LastTotal 'memo_var'
Red 'R5 Memo 带依赖：只在值变的那一轮涨（正好 3 次）' ($memoVar -eq 3) "实际 $memoVar"

# R6 类组件对照组：本批把 ComponentNode.Instance 改成可空，这条盯类组件那条路没被改坏。
# 它的期望值<b>与 func 差一次</b>，而且是语义本身给的差：func 在切换挂载的那个开关<b>里面</b>
# （重挂那一步新建一次），class_child 在开关<b>外面</b>，那两轮的 props 都是 round=4、
# 相等 ⇒ 按 props 闸门跳过。所以正好 5 次 = 挂载 + 四轮 props 变化，多一次少一次都读得出来。
$classTotal = LastTotal 'class_child'
$onlyB = OnlyMoved 'memo 第二次自渲染（读 tick）' 'memo_stable'
Red 'R6 类组件对照：props 变才渲染（正好 5 次 = 挂载 + 四轮 tick 变化）' ($classTotal -eq 5) "实际 $classTotal"
Red 'R6b 第二次自渲染同样只动 memo_stable' ($null -eq $onlyB) "$onlyB"

# R7【本族最硬的一条】跳过重渲染那一轮仍要换掉声明元素。
# 父级已渲染到 round=3 时戳 memo 自己：那一次渲染写出的 tick 必须是 3（用的是最新那份闭包）。
# 没做那处刷新 ⇒ 节点上还挂着挂载那一份委托 ⇒ 读出来是 tick=0，内容退回上一版。
$rowSelfA = @(RowOf 'memo_stable' '5')
$rowSelfB = @(RowOf 'memo_stable' '7')
$tickSelfA = if ($rowSelfA.Count) { Field $rowSelfA[-1] 'tick' } else { $null }
$tickSelfB = if ($rowSelfB.Count) { Field $rowSelfB[-1] 'tick' } else { $null }
Red 'R7 自渲染用的是【最新那份】闭包（第一次 tick=3、第二次 tick=4，绝不是 0）' `
  ($tickSelfA -eq '3' -and $tickSelfB -eq '4') `
  "实际第一次 tick=$tickSelfA、第二次 tick=$tickSelfB（0 = 拿了挂载那份旧委托 ⇒ stale-delegate guard 没接上）"

# R8 卸载真跑 cleanup，且只在卸载那一次跑。
$cleanupStep = StepByName '卸载内联那一块'
Red 'R8 卸载跑了 cleanup（正好一行，且出现在卸载那一步之前）' ($cleanups.Count -eq 1 -and $null -ne $cleanupStep) `
  "cleanup 行数=$($cleanups.Count)"

# R9 重挂是新节点：memo_stable 的 RenderContext 实例号必须与挂载那一次不同，
# effect_mount 因此正好两次（挂载 + 重挂），cleanup 一次（只卸载过一回）。
$ctxFirst = if (@(RowOf 'memo_stable' '1').Count) { Field @(RowOf 'memo_stable' '1')[-1] 'ctx' } else { $null }
$ctxAgain = if (@(RowOf 'memo_stable' '9').Count) { Field @(RowOf 'memo_stable' '9')[-1] 'ctx' } else { $null }
Red 'R9 重挂后是新节点（ctx 实例号换新、effect_mount 正好 2 行）' `
  ($null -ne $ctxFirst -and $null -ne $ctxAgain -and $ctxFirst -ne $ctxAgain -and $mounts.Count -eq 2) `
  "首次 ctx=$ctxFirst，重挂后 ctx=$ctxAgain，effect_mount=$($mounts.Count) 行"

# R10 静置不涨 = 没有自激环（任何一块在自己的渲染里戳自己都会把这一条读出来）。
Red 'R10 静置 4 秒没有新增渲染行（无自激环）' (($afterIdle - $beforeIdle) -eq 0) `
  "新增 $($afterIdle - $beforeIdle) 行"

# R11 依赖值那一列真被捕获进闭包：换值后那一行写的是 dep=B，说明新委托真被存过。
$rowDepB = @($renders | Where-Object { $_ -match 'name=memo_var ' -and $_ -match 'dep=B' })
Red 'R11 换依赖后那一行读得出 dep=B（委托真被换成新的那一份）' ($rowDepB.Count -ge 1) `
  "带 dep=B 的行数=$($rowDepB.Count)"

"`n红线 FAIL  = $redFail"

# 12) 收工：关掉应用、删掉自动驾驶开关（别留下一枚让下次冷启动又自己跑一轮的开关）。
Get-Process -Name UwpApp -ErrorAction SilentlyContinue | Stop-Process -Force
Remove-Item (Join-Path $localState $switchName) -Force -ErrorAction SilentlyContinue
"`napp stopped / 自动驾驶开关已删（证据留在 $evidenceName）"

if (-not $alive) { "`n进程中途退出（退出码 1）" ; exit 1 }
if (-not $done) { "`n没拿到 probe_done（退出码 1）" ; exit 1 }
if ($redFail -gt 0) { "`n跑完了，但红线有 $redFail 条 FAIL（退出码 2）" ; exit 2 }
"`n完整一轮且红线全过（退出码 0）"
