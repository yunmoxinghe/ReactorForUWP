# 无人值守跑「Frame / 反向嵌入实验室」（TestShell 菜单第 25 项，W3.3 那一族的运行期验收）。
#
# 与另外两条脚本的分工（三条各证一层，不许互借读数）：
#   diag-run.ps1        —— 压测页，等 ReactorRuns/<runId>/summary.json（只有 FactoryProbePage 写）。
#   diag-env-hooks.ps1  —— 环境钩子 + 窗口宿主层，等 env-hooks.ndjson 的 autopilot_done。
#   diag-frame-nav.ps1  —— 裸平台 Frame：量"UWP 的 Navigate 到底能导航到什么"，
#                          那一族里有预期把进程打死的取证发。
#   本脚本              —— 我们接好之后的那条路：内容驱动的 Frame、SourcePageType 那条互操作路、
#                          XamlPageElement / XamlHostElement 两个新 handler，全部经协调器挂载。
#
# 【为什么必须再跑这一条】W3.3 之前那两族只有两类证据：文本哨兵（字没写错）与
# 闸门决策缝的无头真跑（决策没算错）。这两类都不等于"控件真建出来了、事件真回来了"。
# 尤其：本仓库里没有任何调用点用过 Frame(content)（TestShell 走的是 NavigationHost），
# 反向嵌入族更是新移植的——不跑这一条，§24 里就只能写"真机未验"。
#
# 【与 diag-frame-nav.ps1 最关键的区别】那一族允许进程死（死就是结论）；
# 这一族<b>绝不允许</b>：纯代码页只交类型、闸门必须先拦下，所以"跑完整一轮且进程还在"
# 本身就是这一族的主判据（红线 R1）。
#
# 【第二轮改了什么、为什么改】那轮两条红线红的是<b>量具</b>，不是库，两条都记在这里免得改回去：
#   · R4 写死 frames=4，真机是 5 —— 多出来那只是宿主的根 Frame（ReactorHost.Root）。
#     判据从"数总数"改成"按名单数"：命名的三只 + 宿主一只 + 未命名恰好一只（⑤ 反向嵌入那只）。
#   · R10 报"Update 没重导航"，实为页面把 pageParameter 算出来没交给 XamlPageElement，
#     阶段 4 什么都没换。参数交进去之后这条才第一次真正有效。
#   另外读到一个会骗人的地方：①②⑤ 的 Page 实例号在阶段 3 一起变了，而库的 trace 那一刻
#   一次导航都没调 —— 所以 Content 的托管壳号不能直接当身份。页面现在把壳钉住并加
#   sameRef/equals 两列，R12 就是钉这一列的。
#
# 用法：.\diag-frame-interop.ps1 [-NoBuild] [-WaitSec 60]
# 退出码：0 完整一轮且红线全过；1 没跑成（没证据/进程死了）；2 跑完了但红线有 FAIL。
param([switch]$NoBuild, [int]$WaitSec = 60)
$ErrorActionPreference = 'Continue'
$proj = 'D:\fluentapps\repos\test\ReactorForUWP\UwpApp\UwpApp.csproj'
$base = 'D:\fluentapps\repos\test\ReactorForUWP\UwpApp\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64'
$identity = '996f8761-686b-4dd5-b261-7301ef0e55a5'   # Package.appxmanifest / Identity Name
$evidenceName = 'frame-interop.ndjson'
$switchName = 'frame-interop-autopilot.txt'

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

# 2) 定位包。
$appx = Get-AppxPackage -Name $identity -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $appx) {
  "=== 未安装 $identity：先在 VS 里部署一次（F5 或右键部署），再重跑本脚本 ==="
  exit 1
}
"package    = $($appx.PackageFamilyName)"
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

# 4) 冷启动落在第 25 页；写自动驾驶开关；把上轮证据挪走（留一份 .prev 便于对比）。
#    开关文件在收工前一定要删：留着等于下次冷启动又白跑一轮自动驾驶。
Set-Content -Path (Join-Path $localState 'probe-mode.txt') -Value '25' -Encoding ASCII
Set-Content -Path (Join-Path $localState $switchName) -Value 'run' -Encoding ASCII
if (Test-Path $evidence) { Move-Item $evidence (Join-Path $localState 'frame-interop.prev.ndjson') -Force }

# 5) 启动，等 probe_done（六个阶段 × 若干行 + 收尾那一条汇总）。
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
$alive = [bool]$p
if ($alive) { "alive pid=$($p.Id) Responding=$($p.Responding)" } else { "EXITED（进程没了）" }
"probe_done = $done"

# 收工：先把自动驾驶开关删掉，再看证据（顺序有意——崩了也不能把开关留在那台机器上）。
Remove-Item (Join-Path $localState $switchName) -ErrorAction SilentlyContinue

if (-not (Test-Path $evidence)) {
  "=== 没有 $evidenceName：页面没挂上或写盘失败 ==="
  exit 1
}

$lines = @(Get-Content $evidence | Where-Object { $_.Trim() })
"=== $evidenceName（$($lines.Count) 行）==="
$lines | ForEach-Object { $_ }

$parsed = @($lines | ForEach-Object { try { $_ | ConvertFrom-Json } catch { $null } } | Where-Object { $_ })

# 6) 按事件类型把读数摊开，脚本判据与人眼读的是同一份数。
"`n=== 阶段推进 ==="
$parsed | Where-Object { $_.evt -in @('autopilot_begin', 'advance', 'stage_begin', 'rerender', 'rerender_failed') } |
  ForEach-Object { "  seq=$($_.seq) [$($_.evt)] $($_.detail)" }

"`n=== 控件身份（Set 每帧回报一次，同一实例 = 复用）==="
$parsed | Where-Object { $_.evt -eq 'identity' } | ForEach-Object { "  seq=$($_.seq) $($_.detail)" }

"`n=== 事件回调 ==="
$parsed | Where-Object { $_.evt -eq 'evt' } | ForEach-Object { "  seq=$($_.seq) $($_.detail)" }

"`n=== 外部宿主（Factory / Updater）==="
$parsed | Where-Object { $_.evt -in @('factory', 'updater') } | ForEach-Object { "  seq=$($_.seq) [$($_.evt)] $($_.detail)" }

"`n=== 可视树现读 ==="
$trees = @($parsed | Where-Object { $_.evt -eq 'tree' })
$trees | ForEach-Object { "  seq=$($_.seq) $($_.detail)" }
$doneLine = @($parsed | Where-Object { $_.evt -eq 'probe_done' })
if ($doneLine.Count) { "`nprobe_done: $($doneLine[-1].detail)" }

# 7) 红线判据。每条都写清"歪了会怎样"，因为这一族的结论以后会随实现动，动的人得看见代价。
"`n=== 红线 ==="
$redFail = 0
function Red($name, $ok, $note) {
  if ($ok) { "  PASS $name" }
  else { "  FAIL $name —— $note" ; $script:redFail++ }
}

$evts = @($parsed | Where-Object { $_.evt -eq 'evt' })
function EvtCount($key) { @($evts | Where-Object { $_.detail -match [regex]::Escape($key) }).Count }

# R1 主判据：跑完整轮且进程还活着。这一页把三发"解析不了的类型"交进了两条路，
# 只要有任何一发真的到了 Frame.Navigate，UWP 会把进程打死在 coreclr.dll 里（实测 F1）——
# 所以"活着"三个字就是"闸门拦在导航之前"这条设计的运行期凭证。
Red 'R1 完整一轮且进程存活（拒绝都拦在 Navigate 之前）' ($done -and $alive) `
  'probe_done 或进程任一缺失 ⇒ 要么自动驾驶没跑完（接线断了），要么某发拒绝真到了平台导航（闸门没拦住）。两种都得停下改实现，不能记成"环境不稳"'

# R2 有回调那条臂：拒绝必须原样进 OnNavigationFailed，话术里点名被拒的类型。
$cb = @($evts | Where-Object { $_.detail -match 'refused\.callback' })
Red 'R2 拒绝进回调（Frame(纯代码页)+NavigationFailed 收到拒绝，条数>=1）' ($cb.Count -ge 1) `
  '回调没响 ⇒ 要么闸门没拒（那就走到真导航、迟早崩），要么拒了但没报给应用（静默失败，正是官方 :7557-7569 两条臂要避免的事）'
if ($cb.Count) { "  refused.callback detail: $($cb[0].detail)" }

# R3 无回调那两发：落到可见的占位块，而不是把进程带走。
# 占位块的判据是页面里现读的（Border.Tag == reactor:build-failure），与库里那条 private 判据同形。
$lastTree = if ($trees.Count) { $trees[-1].detail } else { '' }
Red 'R3 无回调的拒绝降级成可见占位块（最后一帧树里 placeholders=2）' ($lastTree -match 'placeholders=2(?!\d)') `
  '不是 2 ⇒ 0 = 拒绝被静默吞了（应用看不见，官方那条"可诊断"就没了）；1 = 两臂里有一臂走错；>=3 = 有别处元素也在挂载期抛，本族的证据就不再干净'

# R4 树里应当有 <b>5</b> 只 Frame，而且每只都认得出是谁：
#    ① 内容路 1 + ② SourcePageType 路 1 + ③ 回调臂 1 + ⑤ 反向嵌入 1 + 宿主根 Frame 1。
#    另外两发拒绝（④ 无回调的 Frame、⑥ XamlPageElement）在 Mount 里就抛了，
#    控件被占位块顶掉，<b>不该</b>出现在树里。
#    【第二轮改的判据】原来这里只钉"frames=4"，真机读回 5 就一律算歪——
#    多出来那只是 <c>ReactorHost.Root</c>（<c>Hosting/ReactorHost.cs:98-102</c>，
#    宿主的根 Frame，<c>Window.Current.Content</c> 就是它，Content 是壳的 NavigationView）。
#    现在改成"按名字数"：.Set 命名的三只各在、宿主那只在、未命名恰好一只（只可能是 ⑤，
#    因为 XamlPageElement 按官方口径<b>没有</b> .Set，别的都命名了）。
#    总数不再单独当判据——它跟着名单走，谁加了第五只 Frame 也得先把自己的名字交出来。
$frameSegs = @()
if ($lastTree -match '::\s*(.+)$') { $frameSegs = @($matches[1] -split ' \| ') }
$frameNames = @($frameSegs | ForEach-Object { if ($_ -match 'name=(\S+)') { $matches[1] } })
$unnamed = @($frameSegs | Where-Object { $_ -match 'name=未命名' })
$hostFrame = @($frameSegs | Where-Object { $_ -match 'name=host-root-frame' })
$namedNeed = @('frame-content', 'frame-pagetype', 'frame-refused-callback')
$missing = @($namedNeed | Where-Object { $frameNames -notcontains $_ })
$okR4 = $missing.Count -eq 0 -and $hostFrame.Count -eq 1 -and $unnamed.Count -eq 1
Red 'R4 名单对得上：命名的三只 + 宿主根 Frame 一只 + 未命名（就是反向嵌入那只）恰好一只' $okR4 `
  "读到 name=$(($frameNames | Sort-Object) -join ',')：缺哪只 ⇒ 那条路压根没建出控件（接线只在文本上是通的）；未命名多于一只 ⇒ 冒出一只没人认领的 Frame，要么闸门松了，要么量具的登记表漏了源头，两种都得先解释再改判据"

# R5 内容驱动那条路：真的导航过一次，且三个事件里至少 Navigated 回来了。
Red 'R5 内容那条路导航成功并有事件回来（content.navigated>=1）' ((EvtCount 'content.navigated#') -ge 1) `
  '内容那条路是本仓库此前唯一没有调用点的 Frame 用法；导航没响 ⇒ 页面上那个"内容"根本不是经 Frame 建的，tick 守卫也就没验过'

# R6 SourcePageType 那条路：Frame.SourcePageType 现读到的是 Page（闸门放行后真交给 UWP 导航了）。
$idPageType = @($parsed | Where-Object { $_.evt -eq 'identity' -and $_.detail -match 'frame-pagetype' })
$okPageType = @($idPageType | Where-Object { $_.detail -match 'sourcePageType=Page' -and $_.detail -notmatch 'content=\(null\)' })
Red 'R6 SourcePageType 那条路把页挂上了（frame-pagetype 现读 sourcePageType=Page、content 非空）' ($okPageType.Count -ge 1) `
  '闸门放行但页面没建出来 ⇒ "接了个半截"：编译面与决策面都对，运行期还是空的'

# R7 反向嵌入的更新模型：换 TypeKey 必须重建（Factory 第二次被调）。
$facts = @($parsed | Where-Object { $_.evt -eq 'factory' })
Red 'R7 换 TypeKey 触发重建（host-slider 的 Factory 被调 2 次）' ($facts.Count -eq 2) `
  "实际 $($facts.Count) 次：1 次 = TypeKey 没参与复用判据（CanReuse 那条白写）；>2 次 = 每帧都在重建，焦点/动画会闪"

# R8 Updater 每帧都跑（官方 :96-97 那条"不加值相等抑制"的口径）。
$ups = @($parsed | Where-Object { $_.evt -eq 'updater' })
Red 'R8 Updater 每轮都被调（>= 阶段数 6）' ($ups.Count -ge 6) `
  "实际 $($ups.Count) 次：少一轮就是有人在 XamlHost 上加了值相等抑制——那条'每帧推数据'的用法会整体失效"

# R9 换内容只 patch：Frame 控件本身跨阶段不换实例（换了就是"每次重渲染整只重建"，焦点丢）。
$idContent = @($parsed | Where-Object { $_.evt -eq 'identity' -and $_.detail -match 'frame-content' })
$idsContent = @($idContent | ForEach-Object { if ($_.detail -match '实例=(0x[0-9A-F]+)') { $matches[1] } } | Sort-Object -Unique)
Red 'R9 内容变化不换 Frame 控件实例（frame-content 只见过 1 个实例）' ($idsContent.Count -eq 1) `
  "实际 $($idsContent -join ',')：出现第二个实例说明内容变化把 Frame 整个重建了（官方靠记录类型相等判复用，这里得查 CanPatch/CanReuse 那条链）"

# R10 反向嵌入那条"换参数就再导航"（官方 XamlInterop.cs:41-45 的判据）：
# 看的是<b>未命名那只</b>（⑤ XamlPageElement，它没有 .Set，所以只能从树里认）的回退栈。
# ①② 都只导航一次（内容路每次前进都清栈、SourcePageType 路是 mount-only），
# 宿主根 Frame 从不导航，所以 back>=1 只可能来自这一发。
# 【第二轮为什么是红的】不是库的错——页面把 pageParameter 算出来却没交给
# XamlPageElement，阶段 4 什么都没换，量具空转。现在参数真交进去了，这条才第一次有效。
$xamlPageSegs = @($unnamed)
$maxBackUnnamed = 0
foreach ($seg in $xamlPageSegs) {
  foreach ($m in [regex]::Matches($seg, 'back=(\d+)')) {
    if ([int]$m.Groups[1].Value -gt $maxBackUnnamed) { $maxBackUnnamed = [int]$m.Groups[1].Value }
  }
}
Red 'R10 换 Parameter 触发再导航（未命名那只 XamlPageElement 的 Frame 回退栈>=1）' ($maxBackUnnamed -ge 1) `
  "实际 back=$maxBackUnnamed ⇒ XamlPageHandler.Update 没被调到，或调到了却没把参数变化认出来（官方 :41-45 那条判据在 UWP 上没兑现），" +
  '"换页由数据决定"这个用法就是假的。先分清是量具没喂参数（本轮就犯过一次）还是库没重导航：看 stage4 之后那几行 identity/tree 里 ⑤ 的 content 换没换'

# R12 ⑤ 那发重导航要留下"页面真的换了"的证据，而且这个"换了"不能被托管壳的回收骗出来：
# 未命名那只的内容读数里 sameRef=False 才算真换页（详见页面里 ContentText 那段注释）。
$unnamedSwitched = @($unnamed | Where-Object { $_ -match 'sameRef=False' })
Red 'R12 反向嵌入重导航后页面实例真的换了（未命名那只读到 sameRef=False）' ($unnamedSwitched.Count -ge 1) `
  "没有一条 sameRef=False ⇒ 要么那一发压根没导航（与 R10 同源），要么读数量到的是可回收的托管壳而不是页面本身——后者会把'复用'读成'重建'，本族的实例判据就不该再用它"

# R11 收尾汇总里的身份结论与 R9 同源，独立读一遍防止只信树。
$stable = $doneLine.Count -gt 0 -and $doneLine[-1].detail -match 'frame-content:同实例'
Red 'R11 probe_done 的汇总里 frame-content 记为同实例' $stable `
  '汇总与逐帧身份对不上 ⇒ 两处读数量到了不同的东西，本族的证据不可信'

# 12) 结论与退出码。
"`n=== 结论 ==="
"证据行数   = $($lines.Count)（解析成功 $($parsed.Count)）"
"阶段行数   = $(@($parsed | Where-Object { $_.evt -eq 'stage_begin' }).Count)"
"事件计数   = navigated(内容)=$(EvtCount 'content.navigated#') navigated(页类型)=$(EvtCount 'pagetype.navigated#') 拒绝回调=$(EvtCount 'refused.callback#')"
"红线 FAIL  = $redFail"

if (-not $done) { "`n没有 probe_done：这一轮不算取证成功（退出码 1）" ; exit 1 }
if ($redFail -gt 0) { "`n跑完了，但红线有 $redFail 条 FAIL（退出码 2）" ; exit 2 }
"`n完整一轮且红线全过（退出码 0）"
exit 0
