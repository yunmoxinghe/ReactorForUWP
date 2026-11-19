# 采集启动期 CPU 采样（需要管理员权限）
#
# 为什么单独一个脚本：Windows 的内核 ETW logger（PROFILE 采样）必须提权才能开。
# 非管理员会得到 "无效标志 (0x3ec)" 或 "Failed to enable the policy to profile
# system performance"——看起来像参数写错了，其实只是权限不够。
#
# 用法（**必须在管理员 PowerShell 里跑**）：
#   powershell -ExecutionPolicy Bypass -File tools\profile-startup-cpu.ps1 -Arm legacy -Runs 8
#   powershell -ExecutionPolicy Bypass -File tools\profile-startup-cpu.ps1 -Arm handbuilt -Runs 8
#
# 产物：artifacts\cpu-<arm>-<时间戳>.etl，用 WPA 打开看
#       「CPU Usage (Sampled)」→ Filter 到 UwpTemplateReactor → 展开 Stack。
#
# ⚠️ 分辨率预期（先看这段再决定值不值得跑）
#   默认采样间隔 1ms。一次启动里 render 段约 38ms（legacy）/ 18ms（handbuilt），
#   也就是每臂每次启动只有几十个样本。单次运行想分辨 10ms 差额，
#   等于要在标准差 ≈√n 的泊松噪声里读 10 个样本的差——不够。
#   所以这个 trace 的用途**不是**测差值，而是：
#     (a) 验证"耗时都落在我们埋点覆盖的那几段里"，找出没被埋到的意外热点；
#     (b) 看 render 段内的**占比**（多次运行合并后样本量够，占比可读）。
#   要测差值，用 tools/ab-startup-phases.ps1 的墙钟配对统计，精度高一个量级。

param(
    [ValidateSet('legacy', 'prefab', 'textonly', 'handbuilt', 'light')]
    [string]$Arm = 'legacy',
    [int]$Runs = 8,
    [int]$LaunchGapMs = 400,
    [string]$PackageName = 'Microsoft.UI.Reactor.UwpTemplate',
    [string]$ProcessName = 'UwpTemplateReactor',
    [string]$OutDir = 'artifacts',
    [switch]$Export
)

$ErrorActionPreference = 'Stop'

$id = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($id)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw @'
需要管理员权限：内核 ETW 采样 logger 不允许普通用户开启。
请用「以管理员身份运行」的 PowerShell 再执行本脚本，例如：
  Start-Process powershell -Verb RunAs -ArgumentList '-ExecutionPolicy Bypass -File tools\profile-startup-cpu.ps1 -Arm legacy -Runs 8'
'@
}

$repo = Split-Path -Parent $PSScriptRoot
$wpt = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\Windows Performance Toolkit'
$xperf = Join-Path $wpt 'xperf.exe'
$wpa = Join-Path $wpt 'wpa.exe'
if (-not (Test-Path $xperf)) { throw "找不到 xperf.exe（装 Windows ADK 的 Windows Performance Toolkit）" }

$pkg = Get-AppxPackage -Name $PackageName
if (-not $pkg) { throw "未部署 $PackageName，先跑 samples/run-UWPTemplate.Reactor.ps1 -Aot" }
$localState = Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState"

# 臂开关与 ab-startup-phases.ps1 完全一致：同一个二进制，靠 LocalFolder 标记切换。
$markers = @{
    prefab    = 'xaml-prefab.on'
    textonly  = 'root-textonly.on'
    handbuilt = 'root-handbuilt.on'
    light     = 'titlebar-light.on'
}
foreach ($k in $markers.Keys) {
    $p = Join-Path $localState $markers[$k]
    if ($Arm -eq $k) { New-Item -ItemType File -Force -Path $p | Out-Null }
    else { Remove-Item $p -Force -ErrorAction SilentlyContinue }
}

# 符号：应用自己的 publish 目录（Native AOT 的 pdb 就在这里）+ 微软符号服务器。
# 少了前半段，栈里只会出现模块+偏移，看不出函数名。
# 对齐官方 csproj 后 PublishProfile 的 PublishDir 不含 $(Platform) 层级；旧布局回退，
# 避免对齐前已部署的包重新采样时找不到符号。
$layout = Join-Path $repo "samples/UWPTemplate.Reactor/bin/Release/net10.0-windows10.0.26100.0/win-x64/publish"
if (-not (Test-Path $layout)) {
    $layout = Join-Path $repo "samples/UWPTemplate.Reactor/bin/x64/Release/net10.0-windows10.0.26100.0/win-x64/publish"
}
$env:_NT_SYMBOL_PATH = "$layout;srv*C:\symbols*https://msdl.microsoft.com/download/symbols"
$env:_NT_SYMCACHE_PATH = 'C:\symbols'

$outRoot = Join-Path $repo $OutDir
New-Item -ItemType Directory -Force -Path $outRoot | Out-Null
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$kern = Join-Path $outRoot "cpu-$Arm-$stamp.kern.etl"
$etl = Join-Path $outRoot "cpu-$Arm-$stamp.etl"

Write-Host "==> 启动内核采样（PROC_THREAD+LOADER+PROFILE, stackwalk Profile）" -ForegroundColor Cyan
& $xperf -on PROC_THREAD+LOADER+PROFILE -stackwalk Profile `
    -buffersize 2048 -minbuffers 128 -maxbuffers 512 -f $kern
if ($LASTEXITCODE -ne 0) { throw "xperf -on 失败（0x$('{0:X}' -f $LASTEXITCODE)）" }

try {
    # 复用测速脚本的激活路径，保证"启动"的口径与墙钟实验一致。
    $measure = Join-Path $PSScriptRoot 'measure-app-startup.ps1'
    for ($i = 1; $i -le $Runs; $i++) {
        Write-Host ("==> 第 {0}/{1} 次启动（arm={2}）" -f $i, $Runs, $Arm)
        & $measure -Runs 1 -PackageName $PackageName -ProcessName $ProcessName | Out-Null
        Start-Sleep -Milliseconds $LaunchGapMs
    }
}
finally {
    Write-Host '==> 停止并合并 trace' -ForegroundColor Cyan
    & $xperf -stop -d $etl
    Remove-Item $kern -Force -ErrorAction SilentlyContinue
}

if (-not (Test-Path $etl)) { throw "没有生成 $etl" }
Write-Host "==> 产物：$etl（$([math]::Round((Get-Item $etl).Length/1MB,1)) MB）" -ForegroundColor Green

if ($Export) {
    # wpaexporter 需要一个 .wpaprofile 才能出表；不同 WPA 版本的表名有小差异，
    # 失败不影响 ETL 本身——直接开 GUI 看即可。
    $profile = Join-Path $outRoot 'cpu-sampled.wpaprofile'
    @'
<?xml version="1.0" encoding="utf-8"?>
<WPAProfile xmlns="http://schemas.microsoft.com/win/2009/01/profile">
  <Export>
    <Profile Id="6d2b0d3e-1c1f-4a3e-9c1e-000000000001" Name="cpu-sampled" Description="CPU Usage (Sampled) by process and stack">
      <Table Name="CPU Usage (Sampled)">
        <Column Name="Process"/>
        <Column Name="Stack"/>
        <Column Name="Count"/>
        <Column Name="Weight"/>
      </Table>
    </Profile>
  </Export>
</WPAProfile>
'@ | Set-Content -Path $profile -Encoding UTF8
    $expOut = Join-Path $outRoot "cpu-$Arm-$stamp-export"
    Write-Host "==> 尝试导出 CSV 到 $expOut" -ForegroundColor DarkGray
    & (Join-Path $wpt 'wpaexporter.exe') -i $etl -profile $profile -outputfolder $expOut
    if ($LASTEXITCODE -ne 0) {
        Write-Host '    导出失败（profile 表名与当前 WPA 版本不匹配）。改用 GUI 看，或先跑 wpaexporter -listplugins 核对。' -ForegroundColor Yellow
    }
}

Write-Host ''
Write-Host '在 WPA 里怎么看：' -ForegroundColor Cyan
Write-Host '  1. 打开上面的 etl；左侧 Graphs → Computation → CPU Usage (Sampled)。'
Write-Host '  2. 表格 Filter 到 Process = UwpTemplateReactor（含子进程）。'
Write-Host '  3. 把 Stack 列放最左、Count/Weight 求和——这就是"这段时间 CPU 花在哪些函数"。'
Write-Host '  4. 用时间轴框住 render 段（约 T2→T3 之间）再加一层过滤，才对应得上埋点的段。'
Write-Host ''
Write-Host '⚠️ 别用这个 trace 去算 10ms 差额：1ms 采样在 38ms 的段里只有几十个样本，' -ForegroundColor Yellow
Write-Host '   差值会被泊松噪声淹没。要差值看 tools/ab-startup-phases.ps1 的配对统计；' -ForegroundColor Yellow
Write-Host '   这个 trace 用来看"有没有没被埋到的意外热点"和"段内占比"。' -ForegroundColor Yellow
