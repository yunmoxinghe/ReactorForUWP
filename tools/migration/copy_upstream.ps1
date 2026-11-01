<#
.SYNOPSIS
  阶段 1：按官方目录结构批量复制 microsoft-ui-reactor 范围内项目到本仓 src/，
  逐文件记 SHA256 到 docs/Migration/FILE-MAPPING.csv，并按 <=BatchSize 文件分批提交。

.WARNING
  本脚本只在阶段 1（纯复制）使用。阶段 2 开始修改官方代码后不得再跑全量，
  否则会把 MODIFIED/BLOCKED 状态重置为 COPIED（脚本会保留非 COPIED 行，但仍应避免）。
  上游克隆只读；脚本只从上游读、不向上游写。

.NOTES
  幂等：重跑会跳过内容未变的文件，空批次不产生提交。
  只 add 显式列出的路径，绝不触碰工作区其他未提交改动。
#>
param(
  [string]$Upstream = 'D:\fluentapps\repos\参考仓库\microsoft-ui-reactor',
  [string]$Repo     = 'd:\fluentapps\repos\ReactorForUWP',
  [string]$Pin      = '74791562c11792f7c0e2dd875f1e82b94d70b397',
  [int]$BatchSize   = 20
)
$ErrorActionPreference = 'Stop'

# ── 0. 基线核对：上游 commit 必须等于冻结 pin ──────────────────────────────
$actual = (git -C $Upstream log -1 --format=%H).Trim()
if ($actual -ne $Pin) {
  Write-Error "上游基线漂移：期望 $Pin，实际 $actual。停下报告，不得继续。"
}
$dirty = git -C $Upstream status --porcelain
if ($dirty) { Write-Error "上游克隆工作区不干净，先查明原因：`n$dirty" }

# ── 1. 枚举复制清单 ────────────────────────────────────────────────────────
$projects = @(
  'Reactor', 'Reactor.Advanced',
  'Reactor.Wrappers.Abstractions', 'Reactor.Wrappers.Generator',
  'Reactor.SourceMap.Generator', 'Reactor.Localization.Generator',
  'Reactor.Analyzers', 'Reactor.Analyzers.Internal', 'Reactor.Compile.Analyzer'
)

# 上游根部文件 → 本仓落点（布局偏差 D-001 / D-002，见 BASELINE.md）
$rootFiles = [ordered]@{
  'Directory.Build.props'     = 'src/Directory.Build.props'
  'Directory.Build.targets'   = 'src/Directory.Build.targets'
  'Directory.Packages.props'  = 'src/Directory.Packages.props'
  'nuget.config'              = 'src/nuget.config'
  'global.json'               = 'src/global.json'
  'LICENSE'                   = 'src/LICENSE.microsoft-ui-reactor.txt'
  'ThirdPartyNoticeText.txt'  = 'src/ThirdPartyNotices.microsoft-ui-reactor.txt'
}

$items = New-Object System.Collections.Generic.List[object]
foreach ($p in $projects) {
  $srcDir = Join-Path $Upstream "src\$p"
  if (-not (Test-Path $srcDir)) { Write-Error "上游缺项目目录：$srcDir" }
  Get-ChildItem $srcDir -Recurse -File | Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } | ForEach-Object {
    $rel = $_.FullName.Substring($srcDir.Length + 1)
    $items.Add([pscustomobject]@{
      Official = "src/$p/" + ($rel -replace '\\','/')
      Local    = "src/$p/" + ($rel -replace '\\','/')
      SrcPath  = $_.FullName
      Reason   = ''
    })
  }
}
foreach ($k in $rootFiles.Keys) {
  $sp = Join-Path $Upstream $k
  if (-not (Test-Path $sp)) { Write-Error "上游缺根部文件：$k" }
  $items.Add([pscustomobject]@{
    Official = $k
    Local    = $rootFiles[$k]
    SrcPath  = $sp
    Reason   = '落点位移 D-001/D-002，内容逐字节相同'
  })
}
"── 复制清单：$($items.Count) 个文件"

# ── 2. 读取既有映射表，保留非 COPIED 行 ───────────────────────────────────
$csvPath = Join-Path $Repo 'docs\Migration\FILE-MAPPING.csv'
$existing = @{}
if (Test-Path $csvPath) {
  Import-Csv $csvPath | ForEach-Object { $existing[$_.OfficialPath] = $_ }
}

# ── 3. 复制 + 记 hash + 生成映射表 ────────────────────────────────────────
$rows = New-Object System.Collections.Generic.List[string]
$rows.Add('OfficialPath,LocalPath,Status,OriginalHash,AdaptationReason')
$copied = 0; $skipped = 0
foreach ($it in $items) {
  $hash = (Get-FileHash $it.SrcPath -Algorithm SHA256).Hash.ToLower()
  $dst  = Join-Path $Repo ($it.Local -replace '/','\')
  $needCopy = $true
  if ((Test-Path $dst) -and ((Get-FileHash $dst -Algorithm SHA256).Hash.ToLower() -eq $hash)) {
    $needCopy = $false
  }
  if ($needCopy) {
    New-Item -ItemType Directory -Force -Path (Split-Path $dst) | Out-Null
    Copy-Item $it.SrcPath $dst -Force
    $copied++
  } else { $skipped++ }

  $status = 'COPIED'; $reason = $it.Reason
  if ($existing.ContainsKey($it.Official)) {
    $old = $existing[$it.Official]
    if ($old.Status -ne 'COPIED') { $status = $old.Status; $reason = $old.AdaptationReason }
  }
  $rows.Add(('{0},{1},{2},{3},{4}' -f $it.Official, $it.Local, $status, $hash, $reason))
}
$rows | Set-Content $csvPath -Encoding UTF8
"── 复制 $copied 个，跳过（内容相同）$skipped 个；映射表 $($rows.Count - 1) 行"

# ── 4. 分批提交（每批 <=BatchSize 个文件，永不 add 其他路径） ─────────────
$allLocal = @('docs/Migration/FILE-MAPPING.csv') + ($items | ForEach-Object { $_.Local })
$batchNo = 0
$totalBatches = [math]::Ceiling($allLocal.Count / $BatchSize)
for ($i = 0; $i -lt $allLocal.Count; $i += $BatchSize) {
  $batchNo++
  $chunk = @($allLocal[$i..([math]::Min($i + $BatchSize - 1, $allLocal.Count - 1))])
  git -C $Repo add -- $chunk
  $staged = (git -C $Repo diff --cached --name-only | Measure-Object -Line).Lines
  if ($staged -eq 0) { "── 批次 ${batchNo}/${totalBatches}：无变化，跳过"; continue }
  git -C $Repo commit -m "migration(copy): 阶段1批量复制 批次$batchNo/$totalBatches (pin $Pin)" | Out-Null
  "── 批次 ${batchNo}/${totalBatches} 已提交（暂存 $staged 个路径）"
}
$left = git -C $Repo status --porcelain -- src/ docs/Migration/FILE-MAPPING.csv
if ($left) { Write-Error "提交后仍有未落盘项：`n$left" }
"── 完成。git status 中 src/ 应无残留未提交项："
git -C $Repo status --porcelain -- src/ docs/Migration/
