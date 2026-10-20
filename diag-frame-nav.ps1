# 无人值守跑「Frame 导航探针」（TestShell 菜单第 24 项，W3.3 的前置实测）。
#
# 与 diag-env-hooks.ps1 的分工：那条服务于环境钩子/窗口宿主层，等的是 env-hooks.ndjson 里的
# autopilot_done；本脚本等的是 frame-nav-probe.ndjson 里的 probe_done，
# 并且多干一件这一族特有的事——**探针可能把进程打死**（官方
# src/Reactor/Hosting/FrameNavigation.cs:11-16 就是这么说的："导航到解析不了的页面
# 是 access violation，不是托管异常，谁都 catch 不住"）。
# 所以要监的不是"跑完没跑完"，还有"死在哪一发"：每个阶段先落 begin 再落 result，
# 于是最后一条没有配对 result 的 begin 就是凶手名字。
#
# 用法：.\diag-frame-nav.ps1 [-NoBuild] [-WaitSec 60]
# 退出码：0 拿到完整一轮（probe_done 落盘），1 没跑成或跑一半死了。
param([switch]$NoBuild, [int]$WaitSec = 60)
$ErrorActionPreference = 'Continue'
$proj = 'D:\fluentapps\repos\test\ReactorForUWP\UwpApp\UwpApp.csproj'
$base = 'D:\fluentapps\repos\test\ReactorForUWP\UwpApp\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64'
$identity = '996f8761-686b-4dd5-b261-7301ef0e55a5'   # Package.appxmanifest / Identity Name
$evidenceName = 'frame-nav-probe.ndjson'
$repo = 'D:\fluentapps\repos\test\ReactorForUWP'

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
if ($appx.Status -ne 'Ok') { "=== 包状态异常：$($appx.Status) ===" ; exit 1 }

$pkgDir = Join-Path $env:LOCALAPPDATA ("Packages\" + $appx.PackageFamilyName)
$localState = Join-Path $pkgDir 'LocalState'
if (-not (Test-Path $localState)) { New-Item -ItemType Directory -Force -Path $localState | Out-Null }
$evidence = Join-Path $localState $evidenceName

# 3) 杀旧进程 + 同步产物。库 DLL 是 ProjectReference 的产物，改框架代码必须一起换。
Get-Process -Name UwpApp -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 1
$dumpsBefore = @(Get-ChildItem (Join-Path $repo 'dumps') -Filter '*.dmp' -ErrorAction SilentlyContinue).Count
foreach ($f in 'UwpApp.dll', 'UwpApp.exe', 'Reactor.uwp.dll', 'Reactor.Uwp.Native.dll') {
  $src = Join-Path $base $f
  if (Test-Path $src) { Copy-Item $src (Join-Path $appx.InstallLocation $f) -Force }
  else { "=== 缺 $f，本轮没同步它 ===" }
}

# 4) 冷启动落在第 24 页，把上轮证据挪走。
Set-Content -Path (Join-Path $localState 'probe-mode.txt') -Value '24' -Encoding ASCII
if (Test-Path $evidence) { Move-Item $evidence (Join-Path $localState 'frame-nav-probe.prev.ndjson') -Force }

# 5) 启动，等 probe_done：静态面 1 行 + 5 行 type_meta + 7 个阶段各 3 行 + 事件行若干。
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
if ($p) { "alive pid=$($p.Id) Responding=$($p.Responding)" } else { "EXITED（进程没了）" }
"probe_done = $done"

if (-not (Test-Path $evidence)) {
  "=== 没有 $evidenceName：页面没挂上或写盘失败 ==="
  exit 1
}

$lines = @(Get-Content $evidence | Where-Object { $_.Trim() })
"=== $evidenceName（$($lines.Count) 行）==="
$lines | ForEach-Object { $_ }

# 6) 死在哪一发：begin 与 result 同序一一对应，少了几条 result，最后那条 begin 就是凶手。
"`n=== 配对检查 ==="
$parsed = @($lines | ForEach-Object { try { $_ | ConvertFrom-Json } catch { $null } } | Where-Object { $_ })
$begins = @($parsed | Where-Object { $_.evt -eq 'begin' })
$results = @($parsed | Where-Object { $_.evt -eq 'result' })
"begin=$($begins.Count) result=$($results.Count)"
if ($begins.Count -ne $results.Count) {
  $killed = $begins[-1]
  "=== 阶段数不等：最后落盘的 begin 是「$($killed.detail)」——凶手就是它 ==="
} else {
  "全部阶段都有配对 result（没有一发把进程打死）"
}

# 7) 关键结论：纯 C# 页面到底能不能导航（这一条决定 Frame 一族同形还是超集）。
"`n=== 关键读数 ==="
$parsed | Where-Object { $_.evt -in @('app_metadata_provider', 'type_meta', 'api_shape') } |
  ForEach-Object { "  [$($_.evt)] $($_.detail)" }

"`n=== 导航结果 ==="
$parsed | Where-Object { $_.evt -eq 'result' } | ForEach-Object { "  $($_.detail)" }
$navFailed = @($parsed | Where-Object { $_.evt -eq 'evt' -and $_.detail -match 'NavigationFailed' })
"NavigationFailed 行数 = $($navFailed.Count)"
$evtLines = @($parsed | Where-Object { $_.evt -eq 'evt' })
"事件行（按落盘顺序）:"
$evtLines | ForEach-Object { "  seq=$($_.seq) $($_.detail)" }

# 8) 红线判据：把这一族的每一条结论变成退出码，不许只靠人读上面那堆文本。
#    每条都写了"歪了会怎样"，因为判据本身会随实现动——动的人得看见代价。
"`n=== 红线 ==="
$redFail = 0
function Red($name, $ok, $note) {
  if ($ok) { "  PASS $name" }
  else { "  FAIL $name —— $note" ; $script:redFail++ }
}

$guard = @($parsed | Where-Object { $_.evt -eq 'guard_verdict' })
$usage = @($parsed | Where-Object { $_.evt -eq 'winrt_attr_usage' })
$meta  = @($parsed | Where-Object { $_.evt -eq 'type_meta' })

Red '闸门本体在真机可问（guard_verdict 落盘）' ($guard.Count -eq 1) '移植过来的 CanResolvePageType 没被真机跑过，SourcePageType 那条路等于没验收'

# R1 是这一轮的主判据：投影类型放行 ⇒ SourcePageType 这条路在 UWP 上"接得住"；
#   纯代码子类拒绝 ⇒ 闸门还在挡那记 0xc0000005。两头任一头歪，实现就得改口径。
if ($guard.Count -eq 1) {
  $g = $guard[0].detail
  Red 'R1a 闸门对投影基类 Page 放行（接了不是白接）' ($g -match 'Page\)=true') `
    'CanResolvePageType(typeof(Page))=false ⇒ UWP 上 SourcePageType 那条路永远被自己拒，属"做不到"，必须按未修记账而不是留着骗过编译'
  Red 'R1b 闸门对纯代码 Page 子类拒绝（崩还是会被拦住）' ($g -match '子类\)=false') `
    'CanResolvePageType(纯代码子类)=true ⇒ 闸门拆了，官方调用点迁过来会直接撞访问违例'
  Red 'R1c 解析器那条臂在 UWP 是活代码（MUX NavigationView 放行）' ($g -match 'NavigationView\)=true') `
    'MUX 类型也 false ⇒ 第二条判据在 UWP 上恒 false，只能靠特性那条判，形同单腿'
}

# R2/R3：官方 :51-52 那句"inherit:false 是承重的"在我们的依赖面上不成立——
#   特性自己声明 Inherited=false，所以 flag 改成 true 也算不出差异。
#   这两条钉的是"纠正后的口径"，别让旧说法从文档里长回来。
if ($usage.Count -eq 1) {
  Red 'R2 WinRT.WindowsRuntimeTypeAttribute 声明 Inherited=false' ($usage[0].detail -match 'Inherited=false') `
    '读不到 ⇒ 无头哨兵里"子类按 inherit:true 也查不到"那两条的解释要重做'
}
$managed = @($meta | Where-Object { $_.detail -match 'FrameProbeManagedOnlyPage' })
if ($managed.Count -eq 1) {
  Red 'R3 纯代码子类按 inherit:true 同样查不到（真机侧对照）' ($managed[0].detail -match 'isDefinedInherit=false') `
    'true ⇒ 说明 UWP 投影层的 AttributeUsage 与 net8 参考面不同，那条"flag 不承重"的结论只对无头面成立，得分平台写'
  Red 'R4 手动扫链与 IsDefined 两列不同值（两把尺子别互借）' ($managed[0].detail -match 'winrtAttrInherited=true' -and $managed[0].detail -match 'isDefinedInherit=false') `
    '两列同形 ⇒ 这轮踩过的"按名字扫链"与"闸门真正用的查找"混为一谈，证据面失去分辨力'
}

# R5：tick 守卫的前提——同一个类型连续导航每次都响一次 Navigated（UWP 不合并同目标导航）。
#   前提不成立的话，内容驱动那条路会把"其实成功了"误判成失败而不换页。
#   只数 mode=New：goBack 那一发也是 source=Page，混进来会让判据数错（本轮实测踩过）。
$pageNew = @($parsed | Where-Object { $_.evt -eq 'evt' -and $_.detail -match '^Navigated source=Page' -and $_.detail -match 'mode=New' })
$pageNavigateBegins = @($parsed | Where-Object { $_.evt -eq 'begin' -and $_.detail -match '^navigate:Page' })
Red 'R5 每次导航到同一 Page 都响一次 Navigated（导航不被合并，tick 守卫可用）' `
  ($pageNew.Count -eq $pageNavigateBegins.Count -and $pageNew.Count -ge 3) `
  "begin=$($pageNavigateBegins.Count) 而 Navigated(mode=New)=$($pageNew.Count) ⇒ UWP 把同目标导航合并了，FrameNavigatedTicks 那条守卫会误判失败"

# R6：崩的就是那一发（F1 复现第三次）。凶手换了名字说明有别的路径也崩，得单独查。
if ($begins.Count -ne $results.Count) {
  Red 'R6 死的那一发是 NoParameterlessCtorPage（预期内的 F1）' ($begins[-1].detail -match 'NoParameterlessCtorPage') `
    "凶手换成「$($begins[-1].detail)」⇒ 又一条会把进程打死的路径，F1 那张表要加行"
} else {
  Red 'R6 本轮没有任何一发把进程打死' $false 'NoParameterlessCtorPage 那一发本该打死进程；没死说明它被跳过了，F1 的证据链断了'
}

# R7：改 SourcePageType 这个 DP 不驱动导航（本轮新读到的，官方口径靠的是调 Navigate）。
#   窗口按"这一发到下一发之间"切，不按 seq 加减固定值：固定窗口会把下一发的
#   Navigating/Navigated 圈进来，读成"DP 会导航"（本脚本自己差点犯这个错）。
$dpBegin = @($parsed | Where-Object { $_.evt -eq 'begin' -and $_.detail -match '^dp:' })
if ($dpBegin.Count -ge 1) {
  $dpIdx = [Array]::IndexOf($parsed, $dpBegin[0])
  $nextBeginIdx = $parsed.Count
  for ($i = $dpIdx + 1; $i -lt $parsed.Count; $i++) {
    if ($parsed[$i].evt -eq 'begin') { $nextBeginIdx = $i; break }
  }
  if ($nextBeginIdx - $dpIdx -ge 2) {
    $evtInDpWindow = @($parsed[($dpIdx + 1)..($nextBeginIdx - 1)] | Where-Object { $_.evt -eq 'evt' })
  } else {
    # 这一发后面紧跟下一发（中间啥都没落）——那也叫"没有导航事件"，但不能拿反向切片去凑。
    $evtInDpWindow = @()
  }
  Red 'R7 赋 Frame.SourcePageType 不产生导航事件（我们显式调 Navigate 才是对的）' ($evtInDpWindow.Count -eq 0) `
    '赋值就导航 ⇒ 可以照 XAML 语义只写 DP，handler 里那次 Navigate 是多余的'
}

# R8：UWP 的 NavigationFailed 在这一族里恒不响（F1/F6 两次都没响）。
#      所以"报失败"只能靠我们自己在调用点前拦 + 宽捕获，不能等事件——这条钉的是实现路线。
$navFailedCount = @($parsed | Where-Object { $_.evt -eq 'evt' -and $_.detail -match 'NavigationFailed' }).Count
Red 'R8 全程 NavigationFailed 一行没有（事件指望不上，闸门必须前置）' ($navFailedCount -eq 0) `
  '有 NavigationFailed ⇒ 判据可以退化成"照样导航、失败靠事件回报"，那才是官方拒绝的方案'

if ($redFail -gt 0) { "`n红线失败 $redFail 条" } else { "`n红线全过" }

# 9) 崩溃取证：dumps 目录多出文件就说明这一轮被打死过。
$dumpsAfter = @(Get-ChildItem (Join-Path $repo 'dumps') -Filter '*.dmp' -ErrorAction SilentlyContinue)
"`ndumps 文件数 = $dumpsBefore -> $($dumpsAfter.Count)"
if ($dumpsAfter.Count -gt $dumpsBefore) {
  "本轮新增：" + (($dumpsAfter | Sort-Object LastWriteTime -Descending | Select-Object -First ($dumpsAfter.Count - $dumpsBefore) | ForEach-Object { $_.Name }) -join ', ')
}

# 10) 收工：关掉应用，把菜单落点清掉（别下轮冷启动又进探针页）。
Get-Process -Name UwpApp -ErrorAction SilentlyContinue | Stop-Process -Force
Remove-Item (Join-Path $localState 'probe-mode.txt') -Force -ErrorAction SilentlyContinue
"`napp stopped / probe-mode.txt 已删（证据留在 $evidenceName）"

# 退出码把三件事分开报，别让"跑完了"冒充"结论对"：
#   没拿到 probe_done ⇒ 1（这轮不算数）；跑完了但红线挂了 ⇒ 2（证据在，结论变了）。
if (-not $done) { exit 1 }
if ($redFail -gt 0) { exit 2 }
exit 0
