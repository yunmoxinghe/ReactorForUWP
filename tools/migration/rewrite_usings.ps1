<#
.SYNOPSIS
  把官方 WinUI 3 示例里的 Microsoft.UI.* 命名空间前缀改写成 UWP 的 Windows.UI.*，
  让代码能在 Reactor.Uwp（UWP + WinUI 2 双层）下编译。

.DESCRIPTION
  官方 Microsoft.UI.Reactor 跑在 WinUI 3 上，平台类型在 `Microsoft.UI.Xaml.*`；
  本库跑在 UWP，平台类型在 `Windows.UI.Xaml.*`。本脚本做「改名」而非「桥接」：
  直接改写样本 .cs 文件里的命名空间前缀。

  安全红线（与 MigrationBridge/Usings.cs 同一套判断）：
  · 绝不改写 `Microsoft.UI.Xaml.Controls` —— 该命名空间在 WinUI 3 是「平台 + WinUI 2
    控件（NumberBox / NavigationView / ...）」的并集，UWP 拆成两半。若整体改成
    `Windows.UI.Xaml.Controls`，WinUI 2 控件（如 NumberBox）就找不到类型了。
  · 用负向先行断言只放行【非 Controls】的子命名空间与根类型：
      Microsoft.UI.Xaml.Media            -> Windows.UI.Xaml.Media
      Microsoft.UI.Xaml.Media.Animation  -> Windows.UI.Xaml.Media.Animation
      Microsoft.UI.Xaml.Media.Imaging    -> Windows.UI.Xaml.Media.Imaging
      Microsoft.UI.Xaml.Input            -> Windows.UI.Xaml.Input
      Microsoft.UI.Xaml.HorizontalAlignment（根类型）-> Windows.UI.Xaml.HorizontalAlignment
      ... 其余根类型同理
  · Microsoft.UI.Text -> Windows.UI.Text（该命名空间无 WinUI 2 冲突，可整体改）。

  注意：控件名（Button / Grid / NumberBox ...）本身不动——它们在 Reactor 里是工厂方法，
  改名会打断 DSL。本脚本只动命名空间前缀。

.PARAMETER Path
  要处理的文件或目录。目录会递归处理里面所有 .cs。默认取官方 samples 兄弟目录。

.PARAMETER WhatIf
  只打印会改哪些文件、每条替换命中几次，不落盘。

.EXAMPLE
  # 预览官方 samples 全量会改什么（不落盘）
  pwsh tools/migration/rewrite_usings.ps1 -WhatIf

.EXAMPLE
  # 改写某个已拷到本地的示例目录
  pwsh tools/migration/rewrite_usings.ps1 -Path ./samples/local-copy

.EXAMPLE
  # 直接改写官方兄弟目录（会落盘，谨慎）
  pwsh tools/migration/rewrite_usings.ps1 -Path ../microsoft-ui-reactor/samples
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$Path = "$PSScriptRoot\..\..\..\microsoft-ui-reactor\samples"
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path $Path)) {
    Write-Error "找不到路径：$Path（用 -Path 指定样本目录）"
    exit 1
}

# 每条规则：查找正则 -> 替换串。顺序无关，都是互不重叠的前缀。
$rules = @(
    # Microsoft.UI.Text 整体可改（无 WinUI 2 冲突）
    @{ Find = 'Microsoft\.UI\.Text\.';                Replace = 'Windows.UI.Text.' },
    @{ Find = 'using Microsoft\.UI\.Text;';          Replace = 'using Windows.UI.Text;' },
    # Microsoft.UI.Xaml.* 除 Controls 一整支外整体可改。
    # 负向先行断言 (?!Controls) 是关键防线：只要 Microsoft.UI.Xaml. 后面紧跟 Controls
    # （不论 Controls 是最后一段还是 Controls.Primitives 这种子命名空间），
    # 一律不重写——那一支在 WinUI 3 是「平台类型 + WinUI 2 控件」的并集，UWP 拆成两半，
    # 整段改成 Windows.UI.Xaml.Controls 会把 NumberBox 等真实 WinUI 2 类型打断。
    @{ Find = 'Microsoft\.UI\.Xaml\.(?!Controls)';   Replace = 'Windows.UI.Xaml.' }
)

$files = if (Test-Path $Path -PathType Leaf) {
    @($Path)
} else {
    Get-ChildItem -Path $Path -Recurse -Filter *.cs | ForEach-Object { $_.FullName }
}

$totalChanged = 0
$totalHits = 0

foreach ($file in $files) {
    $text = [System.IO.File]::ReadAllText($file)
    $orig = $text
    $hits = 0
    foreach ($r in $rules) {
        $c = ([System.Text.RegularExpressions.Regex]::Matches($text, $r.Find)).Count
        $text = [System.Text.RegularExpressions.Regex]::Replace($text, $r.Find, $r.Replace)
        $hits += $c
    }
    if ($text -ne $orig) {
        $totalChanged++
        $totalHits += $hits
        if ($WhatIfPreference) {
            Write-Host "[WhatIf] $file  ($hits 处)"
        } else {
            if ($PSCmdlet.ShouldProcess($file, "rewrite $hits namespace refs")) {
                [System.IO.File]::WriteAllText($file, $text)
                Write-Host "改写 $file  ($hits 处)"
            }
        }
    }
}

Write-Host ""
Write-Host "扫描 $(@($files).Count) 个 .cs 文件 ｜ 改动 $totalChanged 个 ｜ 命中 $totalHits 处"
if ($WhatIfPreference) { Write-Host "（WhatIf 模式，未落盘）" }
