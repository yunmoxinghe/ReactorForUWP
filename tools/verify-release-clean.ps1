# 验证发布二进制里没有诊断残留。
#
# 为什么需要单独一步：埋点全部由 [Conditional("REACTOR_STARTUP_TIMING")] 承载，
# 理论上未定义该符号时调用点连同参数求值会被编译器整条删掉。但"理论上"和"实测"
# 是两件事——只要有任何一个调用点漏了特性、或者某个类型被别处引用到，AOT 就会把
# 整个 StartupTiming 连带 Stopwatch / StringBuilder / 文件 IO 留在二进制里。
# 这个脚本做两件事：查字符串残留 + 查运行期是否还会写出 timing 日志。
#
# 用法：
#   powershell -ExecutionPolicy Bypass -File tools\verify-release-clean.ps1
param(
    [string]$PackageName = 'Microsoft.UI.Reactor.UwpTemplate',
    [string]$ProcessName = 'UwpTemplateReactor',
    # 对齐官方 csproj 后 PublishProfile 的 PublishDir 不含 $(Platform) 层级。
    [string]$ExePath = 'samples\UWPTemplate.Reactor\bin\Release\net10.0-windows10.0.26100.0\win-x64\publish\UwpTemplateReactor.exe',
    [switch]$SkipLaunch
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$exe = if ([IO.Path]::IsPathRooted($ExePath)) { $ExePath } else { Join-Path $repo $ExePath }
if (-not (Test-Path $exe)) { throw "找不到 $exe（先 dotnet publish）" }

# 埋点里独一无二的字符串。任何一条出现在二进制里，就说明诊断代码没被裁掉。
$needles = @(
    'MOUNT_BUCKETS',
    'T7_FIRST_FRAME',
    'T6_FIRST_LAYOUT',
    'RENDER_LOOP_enter',
    'startup-timing.log',
    'ALLOC_RENDER',
    'FRAME_COUNTS',
    'REACTOR_STARTUP_TIMING'
)

$bytes = [IO.File]::ReadAllBytes($exe)
$text = [Text.Encoding]::GetEncoding('latin1').GetString($bytes)
# .NET 的字符串字面量在 Native AOT 下多为 UTF-8；也查一遍 UTF-16LE 以防万一。
$textU16 = [Text.Encoding]::Unicode.GetString($bytes)

Write-Host ("检查 {0}（{1:N1} MB）" -f (Split-Path -Leaf $exe), ($bytes.Length / 1MB))
$bad = 0
foreach ($n in $needles) {
    $hitUtf8 = $text.IndexOf($n, [StringComparison]::Ordinal) -ge 0
    $hitUtf16 = $textU16.IndexOf($n, [StringComparison]::Ordinal) -ge 0
    if ($hitUtf8 -or $hitUtf16) {
        Write-Host ("  ✗ 命中 {0}（utf8={1} utf16={2}）" -f $n, $hitUtf8, $hitUtf16) -ForegroundColor Red
        $bad++
    }
}
if ($bad -eq 0) {
    Write-Host "  ✓ 8 个诊断锚点全部不存在" -ForegroundColor Green
} else {
    Write-Host ("  {0} 个锚点仍在二进制里 —— 发布构建没关掉诊断宏？" -f $bad) -ForegroundColor Red
}

if ($SkipLaunch) { if ($bad -gt 0) { exit 1 } else { exit 0 } }

# 运行期验证：启动一次，确认不会生成 startup-timing.log，也不会有异常退出。
$pkg = Get-AppxPackage -Name $PackageName -ErrorAction SilentlyContinue
if (-not $pkg) {
    Write-Host '  未部署该包，跳过运行期验证'
    if ($bad -gt 0) { exit 1 } else { exit 0 }
}
$localState = Join-Path $env:LOCALAPPDATA "Packages\$($pkg.PackageFamilyName)\LocalState"
$log = Join-Path $localState 'startup-timing.log'
if (Test-Path $log) { Remove-Item $log -Force }

Write-Host '启动一次做运行期验证...' -ForegroundColor DarkGray
$measure = Join-Path $PSScriptRoot 'measure-app-startup.ps1'
$out = & $measure -Runs 1 -PackageName $PackageName -ProcessName $ProcessName
$line = ($out | Where-Object { $_ -match 'activate->visible=' }) | Select-Object -Last 1
Write-Host "  $line"
Start-Sleep -Milliseconds 600
if (Test-Path $log) {
    Write-Host '  ✗ 仍然写出了 startup-timing.log —— 诊断代码在发布版里还活着' -ForegroundColor Red
    $bad++
} else {
    Write-Host '  ✓ 没有写出 startup-timing.log' -ForegroundColor Green
}

if ($bad -gt 0) { exit 1 } else { exit 0 }
