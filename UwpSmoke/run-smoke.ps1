# UWP 冒烟：构建 UwpSmoke -> 松散注册 -> shell 激活 -> 轮询证据 -> 归档，全程命令行。
#
# 承载知识来自 samples/run.ps1（本仓库沉淀的 UWP 部署 playbook）：
#   - CLI dotnet build 只出 exe，不出 AppxManifest.xml / resources.pri / winmd，
#     MSIX 那一步只在 VS 的 MSBuild 里跑；所以这里用 VS MSBuild 构建，
#     产出 win-<arch>\AppX 完整布局（带 pri/winmd/依赖）。
#   - 直接执行 exe 没有包身份，Windows.UI.Xaml.dll 立刻 fail-fast
#     （0xc0000409）；激活必须走 explorer shell:AppsFolder\<FullName>!App。
#   - 若 msbuild 没产出 AppX 布局，退回 samples/run.ps1 的"现生成清单"老路
#     （补 ProcessorArchitecture / 语言 / 框架依赖 + 无限定符 logo 副本）。
#
# 用法：
#   powershell -ExecutionPolicy Bypass -File UwpSmoke\run-smoke.ps1
#   powershell -ExecutionPolicy Bypass -File UwpSmoke\run-smoke.ps1 -SkipBuild
param(
    [ValidateSet('x64', 'arm64')]
    [string]$Platform = 'x64',
    [switch]$SkipBuild
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$projDir   = $PSScriptRoot
$repoRoot  = Split-Path -Parent $projDir
$outDir    = Join-Path $repoRoot 'artifacts/p3'
$tfm       = 'net10.0-windows10.0.26100.0'
$layout    = Join-Path $projDir "bin/$Platform/Debug/$tfm/win-$Platform"
$srcManifest = Join-Path $projDir 'Package.appxmanifest'
$tempLog   = Join-Path $env:TEMP 'reactor-uwp-smoke\smoke.log'

New-Item -ItemType Directory -Force -Path $outDir | Out-Null

# ---- 0. 清掉上一轮的临时证据，避免轮询读到旧日志 ----
if (Test-Path $tempLog) { Remove-Item $tempLog -Force }

# ---- 1. 构建（VS MSBuild，一步到位出 AppX 布局）----
if (-not $SkipBuild) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $msbuild = if (Test-Path $vswhere) {
        & $vswhere -latest -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
    } else { $null }
    if (-not $msbuild) { $msbuild = 'msbuild.exe' }

    Write-Host "==> MSBuild: $msbuild"
    # 不用 dotnet build：它不出 MSIX 产物，增量清理还会删掉 VS 生成的那些文件。
    # 显式给 RuntimeIdentifier：不给时 SDK 把输出落在 TFM 根目录、不触发
    # 单项目 MSIX 布局流程；给了才有 win-<arch>\ 子目录（与 VS IDE 构建同形状）。
    & $msbuild (Join-Path $projDir 'UwpSmoke.csproj') `
        /nologo /m /v:m /restore `
        /p:Configuration=Debug "/p:Platform=$Platform" "/p:RuntimeIdentifier=win-$Platform" `
        /clp:Verbosity=minimal 2>&1 | Tee-Object -FilePath (Join-Path $outDir 'build.log')
    if ($LASTEXITCODE -ne 0) { throw "构建失败（exit=$LASTEXITCODE），见 $outDir\build.log" }
}

# ---- 2. 优先签名 MSIX（artifacts/p3/appx 下有则走 sideload 安装，无则松散注册）----
# 签名构建命令（产物即本脚本优先消费的包）：
#   msbuild UwpSmoke\UwpSmoke.csproj /restore /m:1 /p:Configuration=Debug /p:Platform=x64
#     /p:RuntimeIdentifier=win-x64 /p:SmokeSideload=true /p:AppxPackageDir=<repo>\artifacts\p3\appx\
$msixInfo = Get-ChildItem (Join-Path $outDir 'appx') -Recurse -Filter 'UwpSmoke_*.msix' -ErrorAction SilentlyContinue |
    Select-Object -First 1
if ($msixInfo) {
    Write-Host "==> 用签名 MSIX：$($msixInfo.FullName)"
    $manifest = $srcManifest   # identity 从源清单读
} else {

# ---- 2b. 选定布局：AppX 布局优先，退 win-<arch>，再退 TFM 根 ----
$vsManifest = Join-Path $layout 'AppX/AppxManifest.xml'
$manifest = $vsManifest
if (Test-Path $vsManifest) {
    Write-Host "==> 用 MSBuild 生成的 AppX 布局：$layout\AppX"
    $layout = Join-Path $layout 'AppX'
} else {
    if (-not (Test-Path $layout)) {
        # CLI 构建没有 win-<arch> 子目录时，产物在 TFM 根目录（exe/dll 同层即可注册）。
        $layout = Join-Path $projDir "bin/$Platform/Debug/$tfm"
    }
    Write-Host "==> AppX 布局不在，退回现生成清单的松散注册路径：$layout"
    if (-not (Test-Path $srcManifest)) { throw "找不到源清单 $srcManifest" }
    $manifest = Join-Path $layout 'AppxManifest.xml'
    if (-not (Test-Path (Join-Path $layout 'UwpSmoke.exe'))) {
        throw "找不到 $layout\UwpSmoke.exe —— 构建产物缺失（可能被外部清理器移除），重跑一次"
    }

    [xml]$x = Get-Content $srcManifest
    $ns = $x.Package.NamespaceURI
    $x.Package.Identity.SetAttribute('ProcessorArchitecture', $Platform)
    $x.Package.Applications.Application.SetAttribute('Executable', 'UwpSmoke.exe')

    $resources = $x.SelectNodes('//*[local-name()="Resource"]')
    if ($resources.Count -gt 0) {
        $resources[0].SetAttribute('Language', 'ZH-CN')
        for ($i = $resources.Count - 1; $i -gt 0; $i--) {
            [void]$resources[$i].ParentNode.RemoveChild($resources[$i])
        }
    }

    $muxPublisher = 'CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US'
    foreach ($d in @(
        @{ Name = 'Microsoft.UI.Xaml.2.8';       Min = '8.2501.31001.0' },
        @{ Name = 'Microsoft.VCLibs.140.00.Debug'; Min = '14.0.33519.0' }
    )) {
        $el = $x.CreateElement('PackageDependency', $ns)
        $el.SetAttribute('Name', $d.Name)
        $el.SetAttribute('MinVersion', $d.Min)
        $el.SetAttribute('Publisher', $muxPublisher)
        [void]$x.Package.Dependencies.AppendChild($el)
    }
    $x.Save($manifest)
}
}   # endif-松散布局（msixInfo 为空时才走这条）

# ---- 3. Assets 补齐（仅松散注册需要；签名 MSIX 自带 pri/logo）----
if (-not $msixInfo) {
    $assets = Join-Path $projDir 'Assets'
    if (Test-Path $assets) {
        $target = Join-Path $layout 'Assets'
        New-Item -ItemType Directory -Force -Path $target | Out-Null
        Copy-Item (Join-Path $assets '*') -Destination $target -Recurse -Force
        Get-ChildItem $target -Filter '*.scale-*.png' -ErrorAction SilentlyContinue | ForEach-Object {
            $plain = Join-Path $target ($_.Name -replace '\.scale-\d+\.png$', '.png')
            Copy-Item $_.FullName -Destination $plain -Force
        }
    }
}

# ---- 4. 安装（先卸同 Identity 旧注册）----
[xml]$manifestXml = Get-Content $srcManifest
$identity = $manifestXml.Package.Identity.Name
$old = Get-AppxPackage -Name $identity -ErrorAction SilentlyContinue
if ($old) {
    Write-Host "==> remove old registration: $($old.PackageFullName)"
    $old | Remove-AppxPackage
}
if ($msixInfo) {
    $depDir = Join-Path $msixInfo.DirectoryName 'Dependencies/x64'
    $depPaths = if (Test-Path $depDir) {
        Get-ChildItem $depDir -Filter '*.appx' | ForEach-Object FullName
    } else { $null }
    Write-Host "==> install (signed sideload) $($msixInfo.Name)"
    Add-AppxPackage -Path $msixInfo.FullName -DependencyPath $depPaths | Out-Null
} else {
    Write-Host "==> register (loose) $identity"
    Add-AppxPackage -Register $manifest | Out-Null
}
$pkg = Get-AppxPackage -Name $identity
if (-not $pkg) { throw '安装后仍查不到包' }
Write-Host "==> installed: $($pkg.PackageFullName) status=$($pkg.Status) install=$($pkg.InstallLocation)"

# ---- 5. 激活（IApplicationActivationManager，AUMID 必须是 PackageFamilyName!AppId）----
# explorer shell:AppsFolder 路径在本机证伪（进程根本不创建）；改用 COM 激活接口，
# 它会同步返回 HRESULT：成功 S_OK（0），失败立刻拿到 0x8004xxxx，不留哑谜。
# 注意 AUMID 用 PackageFamilyName（不是 PackageFullName），否则 E_INVALIDARG。
Write-Host "==> activate $($pkg.PackageFamilyName)!App via IApplicationActivationManager"
Add-Type -Namespace Win32Smoke -Name AppLauncher -MemberDefinition @'
[ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IApplicationActivationManager {
    int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
        [MarshalAs(UnmanagedType.LPWStr)] string arguments, int activateOptions, out uint processId);
    int ActivateForFile([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
        IntPtr itemArray, [MarshalAs(UnmanagedType.LPWStr)] string verb, out uint processId);
    int ActivateForProtocol([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
        IntPtr itemArray, out uint processId);
}
[ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")]
class ApplicationActivationManager {}

public static string Activate(string aumid) {
    var mgr = (IApplicationActivationManager)new ApplicationActivationManager();
    uint pid;   // C# 5 兼容：Add-Type 走 CodeDom，不支持 out 内联声明
    try {
        int hr = mgr.ActivateApplication(aumid, null, 0, out pid);
        return string.Format("hr=0x{0:X8} pid={1}", hr, pid);
    } catch (System.Runtime.InteropServices.COMException ex) {
        // 失败时 ActivateApplication 抛 COMException（HRESULT 在 ex.ErrorCode），
        // 不是安静返回负 hr——必须 catch 才拿得到 0x8004xxxx。
        return string.Format("hr=0x{0:X8} pid=0", ex.ErrorCode);
    }
}
'@
$aumid = "$($pkg.PackageFamilyName)!App"
$actResult = [Win32Smoke.AppLauncher]::Activate($aumid)
Write-Host "==> ActivateApplication: $actResult"
if ($actResult -notmatch 'hr=0x00000000') {
    # 激活失败也走完取证/归档，把失败证据留档后再判 FAIL。
    Write-Host "==> 激活失败（$actResult）—— 见 smoke.md 失败分类"
}

# ---- 6. 轮询证据：SUMMARY 出现即取证成功；再等进程自行退出 ----
$deadline = (Get-Date).AddSeconds(30)
$summary = $null
while ((Get-Date) -lt $deadline) {
    if (Test-Path $tempLog) {
        $line = Select-String -Path $tempLog -Pattern 'SUMMARY' -SimpleMatch -ErrorAction SilentlyContinue
        if ($line) { $summary = $line.Line; break }
    }
    Start-Sleep -Milliseconds 300
}

$exited = $false
$exitDeadline = (Get-Date).AddSeconds(10)
while ((Get-Date) -lt $exitDeadline) {
    if (-not (Get-Process -Name 'UwpSmoke' -ErrorAction SilentlyContinue)) { $exited = $true; break }
    Start-Sleep -Milliseconds 300
}
if (-not $exited) {
    Write-Host '==> 超时未自退出，终止进程'
    Get-Process -Name 'UwpSmoke' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
}

# ---- 7. 归档 + 判定 ----
$runLog = Join-Path $outDir 'smoke-run.log'
if (Test-Path $tempLog) { Copy-Item $tempLog $runLog -Force }
$pfn = $pkg.PackageFamilyName
$localLog = Join-Path $env:LOCALAPPDATA "Packages\$pfn\LocalState\smoke.log"
if (Test-Path $localLog) { Copy-Item $localLog (Join-Path $outDir 'smoke-run-localstate.log') -Force }

Write-Host "==> 证据日志: $runLog"
if ($summary) { Write-Host "==> $summary" } else { Write-Host '==> 30s 内未见 SUMMARY 行' }

$verdict =
    ($null -ne $summary) -and
    ($summary -match 'onLaunched=1') -and
    ($summary -match 'rootFactory=1') -and
    ($summary -match 'renders=[1-9]') -and
    ($summary -match 'unhandled=0') -and
    ($summary -match 'primaryWindow=non-null') -and
    ($exited)

Write-Host "==> VERDICT: $(if ($verdict) { 'PASS' } else { 'FAIL' }) (exited=$exited)"
if (-not $verdict) { exit 1 }
exit 0
