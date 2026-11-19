# ─────────────────────────────────────────────────────────────────────────────
# Reactor.Xaml.Cli — zero-cache launcher (PowerShell).
#
# Forces a NON-INCREMENTAL rebuild of the CLI and its whole project dependency
# graph (Translator + Roslyn) on every run, then executes it with your args.
# Guarantees the emitted .xaml always reflects current source — never a stale
# cached DLL.
#
# Usage:
#   ./run.ps1 <outputDir> <sourceFile1> [sourceFile2 ...]
#   ./run.ps1 <outputDir> @<responseFile>
#
# Env:
#   REACTOR_XAML_CONFIG   build configuration (default: Debug)
# ─────────────────────────────────────────────────────────────────────────────
[CmdletBinding()]
param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]] $CliArgs
)

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path

$cfg = 'Debug'
if ($env:REACTOR_XAML_CONFIG) { $cfg = $env:REACTOR_XAML_CONFIG }

$proj = Join-Path $here 'Reactor.Xaml.Cli.csproj'
dotnet build $proj -c $cfg --no-incremental -v quiet | Out-Null
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$dll = Join-Path $here "bin/$cfg/net10.0/Reactor.Xaml.Cli.dll"
& dotnet $dll @CliArgs
exit $LASTEXITCODE
