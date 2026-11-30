# Reactor UWP 应用的「布局成型 + resources.pri」生成器。
#
# 这是 UWP 侧唯一一份实现：src/Reactor/build/Reactor.UwpLayout.targets 在 dotnet build
# 收尾时调它，samples/ 下的部署脚本在需要重建时也调它（经 tools/Build-AppPri.ps1 转发）。
#
# ── 为什么需要这一层 ────────────────────────────────────────────────────
# 官方 UWP 工程由 Microsoft.AppxPackage.Targets 产布局：清单（_GenerateAppxManifest）、
# 资源拷入（_CopyFilesToLayout）、先合成再展开 PRI（_GenerateProjectPriFileCore :1413 →
# _ExpandPriFiles :1417）。本仓走 .NET SDK + UseUwpTools，没有 wapproj，这条链不存在，
# 于是 `dotnet build` 只出 exe/dll —— 松散注册前必须自己把这三样补齐，否则
# Add-AppxPackage -Register 报 0x80070002，或首帧解析 ms-appx:/// 时 0xc000027b。
#
# ── PRI 的形状为什么必须是这样 ──────────────────────────────────────────
# 早期这里用 `makepri createconfig` 的默认配置，也就是 **folder 全目录遍历**。实测后果：
#   · 布局里每个 dll/exe/pdb 都被当资源收进 PRI（1034 条，其中 944 条二进制）；
#   · 连嵌套的 AppX\、AppX.p3old\ 旧布局一起扫，还把那些层里的 .pri 也合并进来；
#   · 同一路径只要同时有物理文件与库 PRI 内嵌数据，就 PRI175 0x80073B0F Duplicate Entry。
# 官方不做目录遍历，而是先写显式清单、再按清单开 index：
#     filtered.layout.resfiles -> 应用自有资源        indexer: RESFILES
#     resources.resfiles       -> .resw 输入           indexer: RESW / RESJSON / RESFILES
#     pri.resfiles             -> 要合并的类库 .pri     indexer: PRI / RESFILES
# 每个 <index> 只认自己清单里的文件，双来源在结构上就不可能成立。
#
# ── 用法 ────────────────────────────────────────────────────────────────
# 库模式（部署脚本 dot-source，显式调用）：
#   . (Join-Path $repoRoot 'tools/Build-AppPri.ps1')
#   $r = Update-UwpAppLayout -ProjectDir $projDir -Layout $layout -Platform x64 `
#                            -AssemblyName ReactorGallery -DefaultLanguage en-US
# 进程模式（MSBuild Exec 调，见 Reactor.UwpLayout.targets）：
#   powershell -File Reactor.UwpLayout.ps1
#   —— 参数走环境变量 REACTOR_UWP_LAYOUT_*，不用 param 块：本文件会被部署脚本
#      dot-source，param 块会把 $Layout/$ProjectDir 这类通用名注入调用方作用域
#      （PowerShell 变量名不区分大小写，样例脚本里的 $layout 会被就地覆盖成空串）。

# 构建产物目录：整棵跳过。AppX* 是 MSBuild 产出的嵌套 MSIX 布局副本（含它自己的 .pri）。
$script:UwpLayoutSkipDirs = @('AppX', 'hosts', 'native', 'runtimes', 'microsoft.system.package.metadata')

# 非资源扩展名。注意 .resfiles 必须在列：三份清单就写在布局根，RESFILES 索引器读到
# 同名条目会把它当 resfiles 格式再展开一次 —— 自我递归，makepri 空转不结束
# （实测 318s CPU）。只有第二次运行（清单已存在）才复现，首次运行一切正常。
$script:UwpLayoutSkipExt = @('.dll', '.exe', '.pdb', '.lib', '.exp', '.obj', '.winmd', '.json',
                             '.xml', '.config', '.deps', '.appxrecipe', '.mta', '.pfx', '.cer',
                             '.cat', '.nupkg', '.so', '.pri', '.resw', '.resfiles', '.txt',
                             '.log', '.md')

# CLI 布局成型时默认补充的资源目录。清单里的 Logo / 代码里的 ms-appx:///Assets/... 都
# 要落在布局根，而 .NET SDK 的 build 不会把 Content 拷进 win-<platform> 布局。
$script:UwpLayoutDefaultResourceDirs = @('Assets', 'Strings', 'Images', 'ControlImages', 'SampleImages')

# 读 XML 时容忍文件头多余的 BOM。
#
# 这不是防御性编程，是踩过的坑：XmlDocument.Save(MemoryStream) 会写出 UTF-8 BOM（EF BB BF），
# Encoding.UTF8.GetString 把这三个字节还原成 U+FEFF **字符**；如果随后再以"带 BOM"的方式
# WriteAllText 落盘，文件头就变成 BOM + U+FEFF —— 两道 BOM。[xml] 转换对这种文件报
# "Cannot convert value System.Object[] to type System.Xml.XmlDocument ... the wrong type"，
# 而错误点会飘到后面的 $m.SelectNodes 上，看起来像是别处的空引用。
# 实测触发条件：源 Package.appxmanifest 自带 BOM（画廊就是，模板不是）。
function Read-XmlFile {
    param([Parameter(Mandatory)][string]$Path)
    $text = [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
    return $text.TrimStart([char]0xFEFF)
}

function Find-MakePri {
    $candidates = @(
        (Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin\10.0.26100.0\x64\makepri.exe')
    )
    foreach ($c in $candidates) {
        if (Test-Path $c) { return $c }
    }
    $found = Get-ChildItem (Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin') `
        -Recurse -Filter 'makepri.exe' -ErrorAction SilentlyContinue |
        Where-Object FullName -Match '\\x64\\' | Select-Object -First 1 -ExpandProperty FullName
    if ($found) { return $found }
    return Get-ChildItem (Join-Path $env:USERPROFILE '.nuget\packages\microsoft.windows.sdk.buildtools') `
        -Recurse -Filter 'makepri.exe' -ErrorAction SilentlyContinue |
        Where-Object FullName -Match '\\x64\\' | Select-Object -First 1 -ExpandProperty FullName
}

# 文件内容指纹：长度 + SHA256。增量判据用它区分"内容真的变了"与"只是 mtime 被刷了"。
function Get-UwpFileSig {
    param([Parameter(Mandatory)][string]$Path)
    $item = Get-Item -LiteralPath $Path
    return ('{0}:{1}' -f $item.Length, (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash)
}

# 参与 PRI 的输入文件枚举。
#
# **只有这一份规则**：增量判据和正式生成都调它，两边不会漂。
# 具体踩过的点：.resw 在 SkipExt 里（它不是"资源文件"，但它进 resources.resfiles），
# 早先判据直接用 SkipExt 筛"哪些算输入"，于是 resw 在判据侧根本不存在。当时没暴露，
# 是因为 Update-UwpAppLayout 还额外要求 "$copied.Count -eq 0"——项目侧 resw 一改，
# Sync-Tree 必然拷贝，判据整体被跳过，间接兜住了。但那只是巧合，不是规则。
# 现在枚举同源，输入集合本身就能表达"resw 也是输入"。
#
# 返回三组条目（Rel = 相对布局根的路径，File = FileInfo）：
#   Layout —— 进 layout.resfiles，调用方还要过一遍"类库 PRI 已覆盖"过滤
#   Resw   —— 进 resources.resfiles
#   LibPri —— 要合并的类库 .pri（只看布局根，不递归）
function Get-UwpLayoutPriInput {
    param(
        [Parameter(Mandatory)][string]$Layout,
        [string[]]$KeepDirs = @(),
        [string[]]$KeepExt = @()
    )

    # 嵌套布局整棵跳过：布局根下面可能还躺着别的完整布局（画廊的 TFM 根里就嵌着一份
    # win-x64\，里面有它自己的清单和 resources.pri）。判据用"自带 AppxManifest.xml
    # 或 resources.pri 的子目录"，比按目录名硬编码稳。不跳的话同一批图片会被索引第二
    # 遍（实测 117 -> 236 条）。
    $nestedRoots = @(
        @(Get-ChildItem $Layout -Recurse -Filter 'AppxManifest.xml' -File -ErrorAction SilentlyContinue) +
        @(Get-ChildItem $Layout -Recurse -Filter 'resources.pri' -File -ErrorAction SilentlyContinue) |
            Where-Object { $_.DirectoryName -ne $Layout } |
            ForEach-Object { $_.DirectoryName.Substring($Layout.Length).TrimStart('\') } |
            Sort-Object -Unique
    )
    $skipDirs = $script:UwpLayoutSkipDirs + $KeepDirs
    $skipExt = $script:UwpLayoutSkipExt | Where-Object { $KeepExt -notcontains $_ }

    $layoutFiles = New-Object System.Collections.Generic.List[object]
    $reswFiles = New-Object System.Collections.Generic.List[object]
    $libPris = New-Object System.Collections.Generic.List[object]

    foreach ($p in @(Get-ChildItem $Layout -Filter '*.pri' -File |
                     Where-Object { $_.Name -notlike 'resources*' })) {
        $libPris.Add([pscustomobject]@{ Rel = $p.Name; File = $p })
    }

    foreach ($f in @(Get-ChildItem $Layout -Recurse -File)) {
        $rel = $f.FullName.Substring($Layout.Length).TrimStart('\')
        if ($rel.Contains('\')) {
            $firstSeg = ($rel -split '\\')[0]
            if (($skipDirs -contains $firstSeg) -or ($firstSeg -like 'AppX*')) { continue }
            $inNested = $false
            foreach ($nr in $nestedRoots) {
                if ($rel.StartsWith($nr + '\', [StringComparison]::OrdinalIgnoreCase)) { $inNested = $true; break }
            }
            if ($inNested) { continue }
        }
        # 三份清单 + 配置文件 + 增量指纹本身永远不收（见文件头 .resfiles 的说明）。
        if ($rel -in @('layout.resfiles', 'resources.resfiles', 'pri.resfiles',
                       'priconfig.xml', 'pri-inputs.json')) { continue }

        $ext = $f.Extension.ToLowerInvariant()
        if ($ext -eq '.resw') { $reswFiles.Add([pscustomobject]@{ Rel = $rel; File = $f }); continue }
        # .xr.xml 是真实的 XAML 类型注册资源；其余 .xml 是清单/配置/构建产物。
        $isXrXml = $f.Name.EndsWith('.xr.xml', [StringComparison]::OrdinalIgnoreCase)
        if ($skipExt -contains $ext -and -not ($ext -eq '.xml' -and $isXrXml)) { continue }
        # 官方 _LayoutFileXbfXaml:1596-1598：有同名 .xbf 就不收 .xaml。
        if ($ext -eq '.xaml' -and (Test-Path ([System.IO.Path]::ChangeExtension($f.FullName, '.xbf')))) { continue }
        $layoutFiles.Add([pscustomobject]@{ Rel = $rel; File = $f })
    }

    return [pscustomobject]@{ Layout = $layoutFiles; Resw = $reswFiles; LibPri = $libPris }
}

# 三组输入摊平成一个列表。
#
# 不能用 @($a) + @($b) 这种写法：$a/$b 是泛型 List[object]，PowerShell 5.1 在这上面
# 做数组相加会抛 "Argument types do not match"，而且因为此时 $ErrorActionPreference
# 被调成 Continue（makepri 要往 stderr 写进度），错误只打印不中断 —— 表现为 PRI 生成
# "成功"但指纹文件没写出来，下一次又判脏重扫。踩过一次，故显式循环。
function Get-UwpPriInputEntry {
    param([Parameter(Mandatory)]$Inputs)
    $entries = New-Object System.Collections.Generic.List[object]
    foreach ($e in $Inputs.Layout) { $entries.Add($e) }
    foreach ($e in $Inputs.Resw) { $entries.Add($e) }
    foreach ($e in $Inputs.LibPri) { $entries.Add($e) }
    return $entries
}

# 增量判据：能复用现有 resources.pri 就返回 $null，否则返回一句话说明为什么要重扫。
#
# 返回值只走 ASCII：这行会被 MSBuild 的 Exec 打出来，控制台代码页不一定是 UTF-8，
# 中文会在日志里变成乱码（本文件面向 Exec 的输出一律 ASCII，注释照旧写中文）。
#
# 为什么不是"最大 mtime 比 PRI 新就重扫"：XAML 桥的 Pass2 每次都把 *.xbf 重新写一遍
# （mtime 必然更新，内容多半一字不差），于是判据永远判脏、每次构建都白扫一遍 PRI。
# 官方那条链不存在这个问题——VS 的 MarkupCompilePass2 有 Inputs/Outputs，不动就不跑。
# 这里等价的做法：mtime 只是"嫌疑人"，最终按内容指纹裁决；同时比对输入集合与索引名，
# 文件增删、改名、改默认语言都能正确触发。
#
# 唯一放过的情形：内容变了但 mtime 反而更旧（有人手工回拨时间戳）。MSBuild 的
# Inputs/Outputs 同样放过这种情况，不为它付每次构建全量哈希的代价。
function Get-UwpPriRescanReason {
    param(
        [Parameter(Mandatory)][string]$Layout,
        [Parameter(Mandatory)][string]$PriPath,
        [Parameter(Mandatory)][string]$ManifestPath,
        [Parameter(Mandatory)][string]$IndexName,
        [Parameter(Mandatory)][string]$DefaultLanguage,
        [Parameter(Mandatory)]$Inputs
    )

    if (-not (Test-Path -LiteralPath $ManifestPath)) { return 'manifest-missing' }
    $old = $null
    try { $old = [System.IO.File]::ReadAllText($ManifestPath) | ConvertFrom-Json } catch { return 'manifest-unreadable' }
    if (-not $old -or $old.version -ne 2) { return 'manifest-version' }
    if ($old.index -ne $IndexName) { return ("index-changed ({0} -> {1})" -f $old.index, $IndexName) }
    if ($old.language -ne $DefaultLanguage) { return ("language-changed ({0} -> {1})" -f $old.language, $DefaultLanguage) }

    $oldMap = @{}
    if ($old.files) { foreach ($p in $old.files.PSObject.Properties) { $oldMap[$p.Name] = [string]$p.Value } }

    $entries = Get-UwpPriInputEntry -Inputs $Inputs
    $newSet = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($e in $entries) { [void]$newSet.Add($e.Rel) }
    foreach ($e in $entries) {
        if (-not $oldMap.ContainsKey($e.Rel)) { return "input-added ($($e.Rel))" }
    }
    foreach ($k in $oldMap.Keys) {
        if (-not $newSet.Contains($k)) { return "input-removed ($k)" }
    }

    $priTime = (Get-Item -LiteralPath $PriPath).LastWriteTimeUtc
    foreach ($e in $entries) {
        $full = Join-Path $Layout $e.Rel
        if (-not (Test-Path -LiteralPath $full)) { return "input-removed ($($e.Rel))" }
        if ((Get-Item -LiteralPath $full).LastWriteTimeUtc -le $priTime) { continue }  # 没动过
        if ($oldMap[$e.Rel] -ne (Get-UwpFileSig $full)) { return "content-changed ($($e.Rel))" }
    }
    return $null
}

function New-AppPriResources {
    param(
        [Parameter(Mandatory)][string]$Layout,
        [Parameter(Mandatory)][string]$IndexName,
        [string]$DefaultLanguage = 'zh-CN',
        [string]$Makepri,
        # 额外要保留的目录/扩展名（按目录名传进来即可）。
        [string[]]$KeepDirs = @(),
        [string[]]$KeepExt = @(),
        # 增量：能复用现有 resources.pri 就不重扫，理由与判据见 Get-UwpPriRescanReason。
        # 不放 MSBuild 的 Inputs/Outputs 是因为那边一旦把 $(IntermediateAssembly) 列进
        # Inputs 就永远判脏——每次构建都会重写 dll，target 会变成"每次必跑"。
        [switch]$SkipIfUpToDate
    )

    $Layout = (Resolve-Path $Layout).Path
    if (-not $Makepri) { $Makepri = Find-MakePri }
    if (-not $Makepri) { throw 'makepri.exe not found (Windows SDK or Microsoft.Windows.SDK.BuildTools)' }

    $priPath = Join-Path $Layout 'resources.pri'
    $configPath = Join-Path $Layout 'priconfig.xml'
    $layoutResfilePath = Join-Path $Layout 'layout.resfiles'
    $resResfilePath = Join-Path $Layout 'resources.resfiles'
    $priResfilePath = Join-Path $Layout 'pri.resfiles'
    # 上一版 PRI 的输入指纹，写在布局根。.json 不在索引范围内（SkipExt），不会被 makepri 收。
    $manifestPath = Join-Path $Layout 'pri-inputs.json'

    # 枚举放在判据之前，且只做一次：判据与生成用同一份输入集合，规则不会漂。
    $inputs = Get-UwpLayoutPriInput -Layout $Layout -KeepDirs $KeepDirs -KeepExt $KeepExt

    $rescanReason = $null
    if ($SkipIfUpToDate -and (Test-Path $priPath)) {
        $rescanReason = Get-UwpPriRescanReason -Layout $Layout -PriPath $priPath -ManifestPath $manifestPath `
            -IndexName $IndexName -DefaultLanguage $DefaultLanguage -Inputs $inputs
        if (-not $rescanReason) {
            $count = { param($p) if (Test-Path $p) { @(Get-Content $p | Where-Object { $_ }).Count } else { 0 } }
            return [pscustomobject]@{
                Path    = $priPath
                Config  = $configPath
                Layout  = (& $count $layoutResfilePath)
                Resw    = (& $count $resResfilePath)
                LibPri  = (& $count $priResfilePath)
                Index   = $IndexName
                Skipped = $true
                Reason  = 'input-unchanged'
            }
        }
    }

    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'   # makepri 往 stderr 写进度，Stop 会误判为失败
    try {
        # createconfig 只用来拿默认限定符（-dq 必须与清单 DefaultLanguage 一致），
        # index 段下面整体重写成官方形状。
        & $Makepri createconfig /cf $configPath /dq $DefaultLanguage /o 2>&1 | Out-Null
        if (-not (Test-Path $configPath)) { throw "makepri createconfig did not produce $configPath" }
        [xml]$priConfig = Read-XmlFile $configPath

        # 按 Language 拆语言资源包（resources.language-<lang>.pri）在**松散注册**下取不到：
        # 系统只在正式 MSIX 安装时按用户语言装分包。实测 PrimaryLanguageOverride=en-US
        # 仍整屏中文。所以去掉 Language 拆包，让所有语言都进主 PRI。
        # （Scale 拆包保留，图标的基础名回退另由 Repair-UwpUnqualifiedImages 处理。）
        if ($priConfig.resources.packaging) {
            $langPackages = @($priConfig.resources.packaging.autoResourcePackage) |
                Where-Object { $_.qualifier -eq 'Language' }
            foreach ($node in $langPackages) {
                [void]$priConfig.resources.packaging.RemoveChild($node)
            }
        }
        if (-not $priConfig.resources.index) { throw "$configPath has no <index> section" }
        $defaultQualifiers = $priConfig.resources.index.default.CloneNode($true)

        # --- 类库 PRI：只看布局根，不递归。官方从 @(PackagingOutputs) 取，也不会扫旧布局。
        $libPris = @($inputs.LibPri | ForEach-Object { $_.File })

        # --- 类库 PRI 已占用的资源路径：dump 出来的 uri 去掉 ms-resource://<map>/ 前缀。
        # 这份集合就是"物理清单必须让路"的名单，等价于官方的"先合成、后展开"顺序。
        $covered = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
        $dumpDir = Join-Path $Layout '.pri-dump'
        if ($libPris.Count -gt 0) {
            New-Item -ItemType Directory -Force -Path $dumpDir | Out-Null
            foreach ($p in $libPris) {
                $dumpFile = Join-Path $dumpDir ($p.BaseName + '.xml')
                & $Makepri dump /if $p.FullName /of $dumpFile /dt detailed /o 2>&1 | Out-Null
                if (-not (Test-Path $dumpFile)) { continue }
                [xml]$priDump = Read-XmlFile $dumpFile
                foreach ($nr in @($priDump.SelectNodes('//NamedResource'))) {
                    $uri = $nr.GetAttribute('uri')
                    if (-not $uri) { continue }
                    $rel = $uri -replace '^ms-resource://[^/]+/', ''
                    if ($rel.StartsWith('Files/')) { $rel = $rel.Substring(6) }
                    [void]$covered.Add($rel.Replace('/', '\'))
                }
            }
            Remove-Item $dumpDir -Recurse -Force -ErrorAction SilentlyContinue
        }

        # --- 应用自有资源清单（对应官方 filtered.layout.resfiles）
        # 枚举规则不在这里重写：Get-UwpLayoutPriInput 是唯一出处（判据侧也调它）。
        # 这里只补生成侧独有的一步——"类库 PRI 已提供的路径，物理副本让路"。
        $layoutFiles = New-Object System.Collections.Generic.List[string]
        foreach ($e in $inputs.Layout) {
            if ($covered.Contains($e.Rel)) { continue }
            $layoutFiles.Add($e.Rel)
        }
        $reswFiles = New-Object System.Collections.Generic.List[string]
        foreach ($e in $inputs.Resw) { $reswFiles.Add($e.Rel) }

        [System.IO.File]::WriteAllLines($layoutResfilePath, $layoutFiles)
        [System.IO.File]::WriteAllLines($resResfilePath, $reswFiles)
        [System.IO.File]::WriteAllLines($priResfilePath, @($libPris | ForEach-Object { $_.Name }))

        # --- 按官方形状重写 index 段：一份清单一个 index，互不越界。
        foreach ($old in @($priConfig.resources.SelectNodes('index'))) {
            [void]$priConfig.resources.RemoveChild($old)
        }
        $addIndex = {
            param($startIndexAt, $indexers)
            $idx = $priConfig.CreateElement('index')
            $idx.SetAttribute('root', '\')
            $idx.SetAttribute('startIndexAt', $startIndexAt)
            [void]$idx.AppendChild($defaultQualifiers.CloneNode($true))
            foreach ($cfg in $indexers) {
                $ic = $priConfig.CreateElement('indexer-config')
                foreach ($k in $cfg.Keys) { $ic.SetAttribute($k, $cfg[$k]) }
                [void]$idx.AppendChild($ic)
            }
            [void]$priConfig.resources.AppendChild($idx)
        }
        if ($layoutFiles.Count -gt 0) {
            & $addIndex 'layout.resfiles' @(@{ type = 'RESFILES'; qualifierDelimiter = '.' })
        }
        if ($reswFiles.Count -gt 0) {
            & $addIndex 'resources.resfiles' @(
                @{ type = 'RESW'; convertDotsToSlashes = 'true' },
                @{ type = 'RESJSON' },
                @{ type = 'RESFILES'; qualifierDelimiter = '.' })
        }
        if ($libPris.Count -gt 0) {
            & $addIndex 'pri.resfiles' @(
                @{ type = 'PRI' },
                @{ type = 'RESFILES'; qualifierDelimiter = '.' })
        }
        $priConfig.Save($configPath)

        # 关掉 Language 拆包后，上一次遗留的分包文件不会被 makepri 清掉，系统仍可能优先读它。
        Get-ChildItem $Layout -Filter 'resources.language-*.pri' -ErrorAction SilentlyContinue |
            Remove-Item -Force

        # 先删旧产物：makepri 被强杀时会留下上一次的文件，Test-Path 判断会假成功。
        if (Test-Path $priPath) { Remove-Item $priPath -Force }
        $log = & $Makepri new /pr $Layout /cf $configPath /of $priPath /in $IndexName /o 2>&1
        # 逐条看：失败既可能体现在 exit code，也可能只是一行 ERROR/PRIxxx 文本。
        # 只看文本会漏掉被强杀/超时，只看 exit code 会漏掉"报错但仍写出文件"。
        $errors = @($log | Select-String -Pattern 'ERROR|PRI\d{3}' -AllMatches)
        if ($LASTEXITCODE -ne 0 -or $errors.Count -gt 0) {
            $detail = if ($errors.Count) { $errors -join "`n" } else { "exit=$LASTEXITCODE" }
            throw "makepri failed:`n$detail"
        }
        if (-not (Test-Path $priPath)) {
            throw "makepri did not produce $priPath (WinUI 2 resource resolution will fail with 0xc000027b)"
        }

        # 记下这一版 PRI 的输入指纹，供下次增量判据裁决 mtime 变化的文件是否真变了。
        # 存的是**未过 covered 过滤**的输入集合：判据侧拿不到 covered（要 dump 库 PRI），
        # 两边必须用同一个集合，否则永远"集合不一致"。
        # 指纹在写盘后立刻算，此时文件与索引时的内容一致。
        $sigs = [ordered]@{}
        foreach ($e in (Get-UwpPriInputEntry -Inputs $inputs)) {
            $sigs[$e.Rel] = Get-UwpFileSig (Join-Path $Layout $e.Rel)
        }
        $priManifest = [ordered]@{
            version  = 2
            index    = $IndexName
            language = $DefaultLanguage
            files    = $sigs
        }
        [System.IO.File]::WriteAllText($manifestPath,
            ($priManifest | ConvertTo-Json -Depth 4),
            (New-Object System.Text.UTF8Encoding($false)))
    } finally {
        $ErrorActionPreference = $prevEap
    }

    return [pscustomobject]@{
        Path    = $priPath
        Config  = $configPath
        Layout  = $layoutFiles.Count
        Resw    = $reswFiles.Count
        LibPri  = $libPris.Count
        Index   = $IndexName
        Skipped = $false
        Reason  = $rescanReason
    }
}

# 从源 Package.appxmanifest 生成可注册的布局清单。
# 只做三件事，都是 CLI 构建缺失的平台步骤：
#   · Identity@ProcessorArchitecture = 当前平台（松散注册按它校验）
#   · Application@Executable = <AssemblyName>.exe（源清单里是 $targetnametoken$）
#   · Dependencies 补 Microsoft.UI.Xaml.2.8 / VCLibs（UWP 框架依赖，缺了注册被拒）
function Update-UwpAppxManifest {
    param(
        [Parameter(Mandatory)][string]$ProjectDir,
        [Parameter(Mandatory)][string]$Layout,
        [Parameter(Mandatory)][string]$Platform,
        [Parameter(Mandatory)][string]$AssemblyName,
        [string]$XamlFrameworkMinVersion = '8.2501.31001.0',
        [string]$VcLibsMinVersion = '14.0.33519.0'
    )

    $src = Join-Path $ProjectDir 'Package.appxmanifest'
    if (-not (Test-Path $src)) { throw "Package.appxmanifest not found: $src" }
    $manifest = Join-Path $Layout 'AppxManifest.xml'

    [xml]$x = Read-XmlFile $src
    $ns = $x.Package.NamespaceURI

    $x.Package.Identity.SetAttribute('ProcessorArchitecture', $Platform)
    foreach ($app in @($x.Package.Applications.Application)) {
        $app.SetAttribute('Executable', "$AssemblyName.exe")
    }

    # 源清单只声明 TargetDeviceFamily；框架依赖是 VS 的 Appx 打包目标补的。
    # 这里按官方 UWPTemplate 包的取值补，已存在则不重复。
    $muxPublisher = 'CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US'
    $vclibsName = if ($env:REACTOR_VCLIBS_DEBUG -eq '0') {
        'Microsoft.VCLibs.140.00'
    } else {
        'Microsoft.VCLibs.140.00.Debug'
    }
    $deps = $x.Package.SelectSingleNode('*[local-name()="Dependencies"]')
    if (-not $deps) {
        $deps = $x.CreateElement('Dependencies', $ns)
        [void]$x.Package.PrependChild($deps)
    }
    foreach ($d in @(
        @{ Name = 'Microsoft.UI.Xaml.2.8'; Min = $XamlFrameworkMinVersion },
        @{ Name = $vclibsName;           Min = $VcLibsMinVersion }
    )) {
        $exists = $deps.SelectSingleNode("*[local-name()='PackageDependency'][@Name='$($d.Name)']")
        if ($exists) { continue }
        $el = $x.CreateElement('PackageDependency', $ns)
        $el.SetAttribute('Name', $d.Name)
        $el.SetAttribute('MinVersion', $d.Min)
        $el.SetAttribute('Publisher', $muxPublisher)
        [void]$deps.AppendChild($el)
    }

    # 内容没变就不落盘：mtime 是下面 PRI 增量判据的输入，无谓重写会让每次都判"脏"。
    $ms = New-Object System.IO.MemoryStream
    $x.Save($ms)
    # 去掉 Save 写出的 BOM（见 Read-XmlFile 上方注释）：落盘时 WriteAllText 会再加一道，
    # 不 trim 就是双 BOM、文件不再是合法 XML。
    $newText = ([System.Text.Encoding]::UTF8.GetString($ms.ToArray())).TrimStart([char]0xFEFF)
    $ms.Dispose()

    $changed = $true
    if (Test-Path $manifest) {
        $oldText = ([System.IO.File]::ReadAllText($manifest, [System.Text.Encoding]::UTF8)).TrimStart([char]0xFEFF)
        if ($oldText -eq $newText) {
            # 内容一致还不够：旧版本写过双 BOM 的文件（见 Read-XmlFile 上方注释），
            # 那种文件不是合法 XML，但它的"内容"与期望一致 —— 不额外判一下就永远修不掉。
            $head = [System.IO.File]::ReadAllBytes($manifest)
            $doubleBom = ($head.Length -ge 6 -and $head[3] -eq 0xEF -and $head[4] -eq 0xBB -and $head[5] -eq 0xBF)
            if (-not $doubleBom) { $changed = $false }
        }
    }
    if ($changed) { [System.IO.File]::WriteAllText($manifest, $newText, (New-Object System.Text.UTF8Encoding $true)) }

    return [pscustomobject]@{ Path = $manifest; Changed = $changed }
}

# 目录同步：只拷内容或时间戳不一致的文件。
# 用 Copy-Item -Force 全量覆盖会把每个目标文件的 mtime 刷成"现在"，而 mtime 正是
# New-AppPriResources 的增量判据——全量拷会让每次构建都判"脏"，PRI 就永远重扫。
function Sync-Tree {
    param(
        [Parameter(Mandatory)][string]$Source,
        [Parameter(Mandatory)][string]$Destination
    )

    if (-not (Test-Path $Destination)) { New-Item -ItemType Directory -Force -Path $Destination | Out-Null }
    $changed = 0
    foreach ($f in @(Get-ChildItem $Source -Recurse -File)) {
        $rel = $f.FullName.Substring($Source.Length).TrimStart('\')
        $target = Join-Path $Destination $rel
        $dir = [System.IO.Path]::GetDirectoryName($target)
        if ($dir -and -not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
        if (Test-Path $target) {
            $ti = Get-Item $target
            if ($ti.Length -eq $f.Length -and $ti.LastWriteTimeUtc -eq $f.LastWriteTimeUtc) { continue }
        }
        Copy-Item $f.FullName $target -Force
        $changed++
    }
    return $changed
}

# 松散注册按清单里的**未限定**路径逐字找物理文件（实测），而 makepri 只索引带
# .scale-xxx 限定符的那份。于是清单引用的图像在不带限定符时补一份 scale-100 副本。
# 扫清单里所有 *.png 属性值，而不是硬编码几个字段——Logo/SplashScreen/Tile 变体都能覆盖。
function Repair-UwpUnqualifiedImages {
    param(
        [Parameter(Mandatory)][string]$ManifestPath,
        [Parameter(Mandatory)][string]$Layout
    )

    $fixed = New-Object System.Collections.Generic.List[string]
    [xml]$m = Read-XmlFile $ManifestPath
    $refs = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($node in @($m.SelectNodes('//*'))) {
        if (-not $node.Attributes) { continue }
        foreach ($a in @($node.Attributes)) {
            $v = $a.Value
            if ($v -and $v -match '\.png$' -and $v -notmatch '^(ms-appx|ms-resource|http)') {
                [void]$refs.Add($v.Replace('/', '\'))
            }
        }
    }
    foreach ($rel in $refs) {
        $target = Join-Path $Layout $rel
        if (Test-Path $target) { continue }
        $base = [System.IO.Path]::GetFileNameWithoutExtension($target)
        $dir = [System.IO.Path]::GetDirectoryName($target)
        $scale100 = Join-Path $dir "$base.scale-100.png"
        if (Test-Path $scale100) {
            Copy-Item $scale100 $target -Force
            $fixed.Add($rel)
        }
    }
    return $fixed
}

# UWP 的 XAML 类型注册文件 *.xr.xml：布局里必须是 <目录名>\<同名>.xr.xml，
# 由 makepri 索引成 Files\<目录名>\<同名>.xr.xml。用户 XAML 里的
# xmlns:xx="using:某库的命名空间" 就靠这些记录解析；缺了它，控件类型找不到。
#
# 为什么在脚本里补而不是 MSBuild：第三方包常把 uap10.0 资产单独放一层
# （CommunityToolkit 只提供 lib\uap10.0.17763\<包名>\<包名>.xr.xml），而我们的 TFM
# 解析到的是 lib\net9.0-windows10.0.26100\（那里只有 .pri）。per-dll 的通配查找在
# MSBuild 里做不到 —— @(Refs->'%(Directory)..\..\lib\uap10.0.*\%(Filename)\...')
# 不会展开通配，会得到字面量路径并 MSB3030 失败（实测 2026-11-29）。
#
# 这条以前一直没生效：旧规则只在"xr.xml 与 dll 同目录"时才命中，而这些包都不是。
# 之所以以前没暴露，是布局里躺着一个 VS 打包时代留下的陈旧 .xr.xml；清掉
# win-<platform> 从零重建就没了（PRI 51 → 48 条，少的就是这条类型注册）。
function Repair-UwpXamlTypeRegistration {
    param(
        [Parameter(Mandatory)][string]$Layout,
        [string]$NuGetRoot
    )

    $fixed = New-Object System.Collections.Generic.List[string]
    if (-not $NuGetRoot) {
        $NuGetRoot = $env:NUGET_PACKAGES
        if (-not $NuGetRoot) { $NuGetRoot = Join-Path $env:USERPROFILE '.nuget\packages' }
    }
    if (-not (Test-Path $NuGetRoot)) { return $fixed }

    # 只有缺文件的程序集才需要查包，绝大多数布局都不缺，先筛后扫。
    $missing = @(Get-ChildItem $Layout -Filter '*.dll' -File | Where-Object {
        -not (Test-Path (Join-Path $Layout (Join-Path $_.BaseName "$($_.BaseName).xr.xml")))
    })
    if ($missing.Count -eq 0) { return $fixed }

    # 索引：xr.xml 的 BaseName → 路径。包 id 与程序集名不保证一致
    # （communitytoolkit.uwp.controls.settingscontrols vs
    #  CommunityToolkit.WinUI.Controls.SettingsControls），所以不能按包 id 猜目录。
    # 只找 lib 目录：<包根>\<id>\<版本>\lib\uap10.0.*\...，深度 2 兜住这套层级。
    $index = @{}
    foreach ($lib in @(Get-ChildItem $NuGetRoot -Directory -Recurse -Depth 2 -Filter 'lib' -ErrorAction SilentlyContinue)) {
        foreach ($uap in @(Get-ChildItem $lib.FullName -Directory -Filter 'uap10.0*' -ErrorAction SilentlyContinue)) {
            foreach ($xr in @(Get-ChildItem $uap.FullName -Recurse -File -Filter '*.xr.xml' -ErrorAction SilentlyContinue)) {
                # 注意不能用 BaseName：它只剥最后一层扩展名，X.xr.xml 会变成 "X.xr"。
                $key = $xr.Name.Substring(0, $xr.Name.Length - '.xr.xml'.Length)
                if (-not $index.ContainsKey($key)) { $index[$key] = $xr.FullName }
            }
        }
    }

    foreach ($dll in $missing) {
        if (-not $index.ContainsKey($dll.BaseName)) { continue }
        $rel = "$($dll.BaseName)\$($dll.BaseName).xr.xml"
        $dest = Join-Path $Layout $rel
        New-Item -ItemType Directory -Force -Path (Split-Path $dest -Parent) | Out-Null
        Copy-Item $index[$dll.BaseName] $dest -Force
        $fixed.Add($rel)
    }
    return $fixed
}

# 把「CLI 构建只出 exe/dll」的缺口一次补齐：清单 → 资源 → 未限定图像回退 → PRI。
# 幂等：可重复调用，只在必要时改盘（-Incremental 时连 PRI 重扫也省掉）。
function Update-UwpAppLayout {
    param(
        [Parameter(Mandatory)][string]$ProjectDir,
        [Parameter(Mandatory)][string]$Layout,
        [string]$Platform = 'x64',
        [string]$AssemblyName,
        [string]$DefaultLanguage,
        [string[]]$ResourceDirs,
        [string[]]$KeepExt = @(),
        [string]$Makepri,
        [string]$NuGetRoot,
        [switch]$Incremental
    )

    $ProjectDir = (Resolve-Path $ProjectDir).Path
    if (-not (Test-Path $Layout)) { throw "layout directory not found: $Layout" }
    $Layout = (Resolve-Path $Layout).Path

    if (-not $AssemblyName) {
        $AssemblyName = Get-ChildItem $Layout -Filter '*.exe' -File |
            Where-Object { $_.Name -notmatch '^(createdump|.*\.vshost)' } |
            Sort-Object Length -Descending | Select-Object -First 1 -ExpandProperty BaseName
    }
    if (-not $AssemblyName) { throw "cannot determine AssemblyName (no .exe in $Layout)" }

    if (-not $DefaultLanguage) { $DefaultLanguage = 'zh-CN' }

    $manifestInfo = Update-UwpAppxManifest -ProjectDir $ProjectDir -Layout $Layout `
        -Platform $Platform -AssemblyName $AssemblyName
    $manifest = $manifestInfo.Path

    # 资源目录：Content 不随 CLI build 进 win-<platform> 布局，这里补一份。
    if (-not $ResourceDirs) { $ResourceDirs = $script:UwpLayoutDefaultResourceDirs }
    $copied = New-Object System.Collections.Generic.List[string]
    foreach ($seg in $ResourceDirs) {
        $s = Join-Path $ProjectDir $seg
        if (-not (Test-Path $s)) { continue }
        $t = Join-Path $Layout $seg
        $n = Sync-Tree -Source $s -Destination $t
        if ($n -gt 0) { $copied.Add("$seg($n)") }
    }

    $unqualified = Repair-UwpUnqualifiedImages -ManifestPath $manifest -Layout $Layout
    $xamlTypes = Repair-UwpXamlTypeRegistration -Layout $Layout -NuGetRoot $NuGetRoot

    [xml]$m = Read-XmlFile $manifest
    $indexName = $m.Package.Identity.Name
    # 清单内容变了（Identity/Executable/依赖）就一定重扫：索引名与资源清单都可能跟着变，
    # 而"清单本身"不在 PRI 的输入集合里，判据看不见它。
    #
    # 资源拷贝 / 未限定图像 / xr.xml 修补**不再**参与这个判断：它们的效果全部落在布局文件上
    # （新增或内容变化），统一由 New-AppPriResources 的输入集合与指纹裁决。原先要求
    # "$copied.Count -eq 0" 会把"只是 mtime 抖了一下、内容没变"的拷贝也算成脏，
    # 白白重扫一遍 PRI。
    $skipIfUpToDate = $Incremental -and -not $manifestInfo.Changed
    $pri = New-AppPriResources -Layout $Layout -IndexName $indexName `
        -DefaultLanguage $DefaultLanguage -Makepri $Makepri -KeepExt $KeepExt `
        -SkipIfUpToDate:$skipIfUpToDate

    return [pscustomobject]@{
        Layout      = $Layout
        Manifest    = $manifest
        Assembly    = $AssemblyName
        Resources   = @($copied)
        Unqualified = @($unqualified)
        XamlTypes   = @($xamlTypes)
        Pri         = $pri
    }
}

# 进程模式（MSBuild 的 Exec 调用）。参数走环境变量，理由见文件头。
function Invoke-UwpLayoutCli {
    param([hashtable]$Environment)

    $h = $Environment
    if (-not $h) { $h = @{} }

    $projectDir = if ($h.ContainsKey('project')) { $h['project'] } else { $env:REACTOR_UWP_LAYOUT_PROJECT }
    $layout     = if ($h.ContainsKey('layout'))  { $h['layout'] }  else { $env:REACTOR_UWP_LAYOUT_DIR }
    $platform   = if ($h.ContainsKey('platform')){ $h['platform'] }else { $env:REACTOR_UWP_LAYOUT_PLATFORM }
    $assembly   = if ($h.ContainsKey('assembly')){ $h['assembly'] }else { $env:REACTOR_UWP_LAYOUT_ASSEMBLY }
    $language   = if ($h.ContainsKey('language')){ $h['language'] }else { $env:REACTOR_UWP_LAYOUT_LANGUAGE }
    $incremental = ($h.ContainsKey('incremental') -and $h['incremental']) -or $env:REACTOR_UWP_LAYOUT_INCREMENTAL -eq '1'

    if (-not $projectDir -or -not $layout) { throw 'REACTOR_UWP_LAYOUT_PROJECT / REACTOR_UWP_LAYOUT_DIR are required' }
    if (-not $platform) { $platform = 'x64' }

    $result = Update-UwpAppLayout -ProjectDir $projectDir -Layout $layout -Platform $platform `
        -AssemblyName $assembly -DefaultLanguage $language -Incremental:$incremental

    Write-Host ("[Reactor] layout     {0}" -f $result.Layout)
    Write-Host ("[Reactor] manifest   {0} (assembly={1})" -f $result.Manifest, $result.Assembly)
    if ($result.Resources.Count)   { Write-Host ("[Reactor] resources  {0}" -f ($result.Resources -join ', ')) }
    if ($result.Unqualified.Count) { Write-Host ("[Reactor] image-fix  {0}" -f ($result.Unqualified -join ', ')) }
    if ($result.XamlTypes.Count)   { Write-Host ("[Reactor] xr.xml     {0}" -f ($result.XamlTypes -join ', ')) }
    $skip = if ($result.Pri.Skipped) { ' (up to date, skipped)' } else { '' }
    Write-Host ("[Reactor] pri        index={0} layout={1} resw={2} libpri={3}{4}" -f `
        $result.Pri.Index, $result.Pri.Layout, $result.Pri.Resw, $result.Pri.LibPri, $skip)
    # 重扫时给出判据：增量到底为什么没生效，不用再靠猜（ASCII，理由见 Get-UwpPriRescanReason）。
    if (-not $result.Pri.Skipped -and $result.Pri.Reason) {
        Write-Host ("[Reactor] pri-rescan {0}" -f $result.Pri.Reason)
    }
    return $result
}

# 只有作为脚本执行时才跑（dot-source / Import-Module 时不跑）。
if ($MyInvocation.InvocationName -ne '.' -and $PSCommandPath -eq $MyInvocation.MyCommand.Path) {
    Invoke-UwpLayoutCli | Out-Null
}
