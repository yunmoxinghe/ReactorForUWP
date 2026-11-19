<#
D 组（Native AOT 保留 / 代码生成范围）单变量对照编译脚本。

用途：在完全相同的工程 / SDK / Release-x64 配置下，每次只改一个 ILC 开关，
产出 exe + ILC map.xml + metadata.csv（+ 可选 DGML），供 tools/analyze-ilc-map.py
做类型级归因。产物全部落在 artifacts/d-group/<name>/，不覆盖生产 publish。

用法：
  powershell -ExecutionPolicy Bypass -File tools\d-group-aot.ps1                 # 全矩阵
  powershell -ExecutionPolicy Bypass -File tools\d-group-aot.ps1 -Only R0-baseline,R4-noscan
#>
param(
    [string[]] $Only = @(),
    # 官方模板需 VS 的 Microsoft\WindowsXaml 编译器，dotnet CLI 下 CS0103 必失败；
    # 仅在装有 VS MSBuild 的环境里用 -IncludeOfficial 打开，默认跳过。
    [switch] $IncludeOfficial
)

# 不能用 Stop：PowerShell 5.1 会把 native 命令的 stderr 包装成 ErrorRecord 并中断脚本。
$ErrorActionPreference = 'Continue'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$out  = Join-Path $repo 'artifacts\d-group'
New-Item -ItemType Directory -Force -Path $out | Out-Null

$reactor  = Join-Path $repo 'samples\UWPTemplate.Reactor\UWPTemplate.Reactor.csproj'
$official = 'C:\Users\gold\source\repos\UWP-Blank-Template\UWPTemplate\UWPTemplate.csproj'

# 每个变体 = 一次干净 publish；Props 是唯一的自变量。
$matrix = @(
    @{ Name = 'R0-baseline';  Project = $reactor;  Props = @{};                                             Dgml = $false },
    @{ Name = 'R1-nostack';   Project = $reactor;  Props = @{ StackTraceSupport = 'false' };              Dgml = $false },
    @{ Name = 'R2-foldall';   Project = $reactor;  Props = @{ IlcFoldIdenticalMethodBodies = 'true' };    Dgml = $false },
    @{ Name = 'R3-sizeopt';   Project = $reactor;  Props = @{ OptimizationPreference = 'Size' };          Dgml = $false },
    @{ Name = 'R4-noscan';    Project = $reactor;  Props = @{ IlcScanReflection = 'false' };              Dgml = $false },
    @{ Name = 'R5-size-fold'; Project = $reactor;  Props = @{ OptimizationPreference = 'Size'; IlcFoldIdenticalMethodBodies = 'true' }; Dgml = $false },
    @{ Name = 'R6-size-nostack'; Project = $reactor; Props = @{ OptimizationPreference = 'Size'; StackTraceSupport = 'false' };       Dgml = $false },
    @{ Name = 'R7-size-noscan'; Project = $reactor; Props = @{ OptimizationPreference = 'Size'; IlcScanReflection = 'false' };       Dgml = $false },
    @{ Name = 'O0-official';  Project = $official; Props = @{ AppxPackageSigningEnabled = 'false' };      Dgml = $false }
)

foreach ($v in $matrix) {
    if ($v.Name -eq 'O0-official' -and -not $IncludeOfficial -and $Only -notcontains 'O0-official') { continue }
    if ($Only.Count -gt 0 -and $Only -notcontains $v.Name) { continue }

    $name    = $v.Name
    $dir     = Join-Path $out $name
    $pub     = Join-Path $dir 'publish\'
    New-Item -ItemType Directory -Force -Path $pub | Out-Null
    $logPath = Join-Path $dir 'build.log'

    $args = @(
        'publish', $v.Project,
        '-c', 'Release',
        '-p:Platform=x64',
        '-p:RuntimeIdentifier=win-x64',
        "-p:PublishDir=$pub",
        '-p:IlcGenerateMapFile=true',
        '-p:IlcGenerateMetadataLog=true'
    )
    if ($v.Dgml) { $args += '-p:IlcGenerateDgmlFile=true' }
    foreach ($k in $v.Props.Keys) { $args += "-p:$k=$($v.Props[$k])" }

    Write-Host "[$name] dotnet $($args -join ' ')"
    $sw    = [System.Diagnostics.Stopwatch]::StartNew()
    $start = (Get-Date).AddSeconds(-5)
    & dotnet @args *> $logPath
    $rc = $LASTEXITCODE
    $sw.Stop()

    # 收集 ILC 报告（obj 路径随项目而变，用递归查找）。
    # 只收本次编译刚写入的文件，避免把上一次变体残留的 map.xml 当成结果。
    $projDir = Split-Path $v.Project -Parent
    $objDir  = Join-Path $projDir 'obj'
    Get-ChildItem -Path $objDir -Recurse -Force -File -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '\.(map\.xml|metadata\.csv|ilc\.rsp)$' -and $_.LastWriteTime -ge $start -and $_.Length -lt 200MB } |
        ForEach-Object { Copy-Item $_.FullName -Destination (Join-Path $dir $_.Name) -Force }

    $exe = Get-ChildItem -Path $pub -Filter '*.exe' -File -ErrorAction SilentlyContinue |
           Where-Object { $_.Name -notmatch '^(createdump|Reactor\.Xaml\.Cli)' } |
           Sort-Object Length -Descending | Select-Object -First 1
    $size = if ($exe) { $exe.Length } else { 0 }
    $line = "{0}`t{1}`t{2}`t{3}s`texit={4}" -f $name, $size, (Get-Date -Format 'HH:mm:ss'), [int]$sw.Elapsed.TotalSeconds, $rc
    Add-Content -Path (Join-Path $out 'matrix.tsv') -Value $line
    Write-Host "[$name] exe=$size exit=$rc elapsed=$([int]$sw.Elapsed.TotalSeconds)s"
    if ($rc -ne 0) { Write-Warning "[$name] publish 失败，详见 $logPath" }
}

Write-Host "完成。产物目录：$out"
