# 无人值守基线：构建 Reactor.uwp.csproj，按错误码分类计数，落盘可断言的读数。
#
# 【为什么单独一条】P0/P1 的所有验收都以"错误码分类计数"为准，不以肉眼看
# MSBuild 汇总行（"713 个错误"）为准——汇总行不可断言、不可 diff、换机器漂移。
# 本脚本是唯一的库级计数口径来源；改口径必须改这里，不许在别处手数。
#
# 用法：
#   .\tools\p0\baseline-build.ps1                  # 只记录读数（基线模式）
#   .\tools\p0\baseline-build.ps1 -GateCS0101      # CS0101 != 0 即退出 1（P1 硬门①）
#   .\tools\p0\baseline-build.ps1 -GateMaxErrors 0 # 错误总数 > N 即退出 1
# 退出码：
#   0 读数落盘成功且所有启用的门禁都过；
#   1 有门禁没过（数字写在 stdout 与 summary.json）；
#   2 脚本自身没跑成（dotnet 不在 / 项目文件不存在）。
#
# 口径说明（与 diag-*.ps1 保持一致）：
#   · --no-restore：包资产齐（obj/project.assets.json 在），不要为验证去碰网络；
#   · 错误行按 MSBuild 标准格式 `<path>(<line>,<col>): error CSxxxx:` 提取，
#     一条错误一行，同码累加——分组口径下与 run_probe.sh 数 build.txt 的方式同源；
#   · 上游 commit 一并记入 summary：基线读数脱离上游 pin 就没有复现意义。
param(
  [string]$Project   = 'Reactor.uwp\Reactor.uwp.csproj',
  [string]$OutDir    = 'artifacts\p0',
  [string]$Upstream  = 'D:\fluentapps\repos\参考仓库\microsoft-ui-reactor',
  [switch]$GateCS0101,
  [int]$GateMaxErrors = -1    # -1 = 不启用
)
$ErrorActionPreference = 'Continue'
# 脚本在 tools\p0\，仓库根是它的父的父。
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)

$projAbs = Join-Path $repo $Project
if (-not (Test-Path $projAbs)) { "=== 项目不存在：$projAbs ===" ; exit 2 }
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { "=== dotnet 不在 PATH ===" ; exit 2 }
$outAbs = Join-Path $repo $OutDir
if (-not (Test-Path $outAbs)) { New-Item -ItemType Directory -Force -Path $outAbs | Out-Null }

# 构建。输出全量落盘，stdout 只给汇总。
$logPath = Join-Path $outAbs 'build.log'
$build = & dotnet build $projAbs --no-restore -v minimal 2>&1
$dotnetExit = $LASTEXITCODE
$build | ForEach-Object { "$_" } | Out-File -FilePath $logPath -Encoding utf8

# 计数。错误行形如：<path>(<line>,<col>): error CS0234: <消息>
$errors = @($build | ForEach-Object { "$_" } | Select-String -Pattern 'error (CS\d+):' | ForEach-Object { $_.Matches[0].Groups[1].Value })
$total = $errors.Count
$byCode = @{}
foreach ($c in $errors) { if ($byCode.ContainsKey($c)) { $byCode[$c]++ } else { $byCode[$c] = 1 } }
$top = @($byCode.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { [pscustomobject]@{ code = $_.Key; count = $_.Value } })

function Try-Rev([string]$dir) {
  if (-not (Test-Path $dir)) { return 'missing' }
  try { $r = (& git -C $dir rev-parse --short HEAD 2>$null | Out-String).Trim() ; if ($r) { return $r } } catch { }
  return 'unknown'
}
$commit     = Try-Rev $repo
$upstreamCm = Try-Rev $Upstream

$cs0101 = 0
if ($byCode.ContainsKey('CS0101')) { $cs0101 = $byCode['CS0101'] }
$summary = [pscustomobject]@{
  timestamp   = (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')
  commit      = $commit
  upstream    = $upstreamCm
  project     = $Project
  command     = "dotnet build $Project --no-restore -v minimal"
  dotnetExit  = $dotnetExit
  totalErrors = $total
  cs0101      = $cs0101
  byCode      = $top
}
$summary | ConvertTo-Json -Depth 5 | Out-File -FilePath (Join-Path $outAbs 'summary.json') -Encoding utf8

"commit     = $commit  (upstream $upstreamCm)"
"project    = $Project"
"totalErrors= $total"
"CS0101     = $cs0101"
"dotnetExit = $dotnetExit"
"---- top error codes ----"
$top | Select-Object -First 12 | ForEach-Object { "{0,-8} {1}" -f $_.code, $_.count }
"log = $logPath"

# 门禁：先数后判，两个门禁可同时启用；没启用就不设卡（基线模式恒 0）。
$failed = $false
if ($GateCS0101 -and $cs0101 -ne 0) { "GATE FAIL: CS0101 = $cs0101（要求 0）" ; $failed = $true }
if ($GateMaxErrors -ge 0 -and $total -gt $GateMaxErrors) { "GATE FAIL: totalErrors = $total（要求 <= $GateMaxErrors）" ; $failed = $true }
if ($failed) { exit 1 }
exit 0
