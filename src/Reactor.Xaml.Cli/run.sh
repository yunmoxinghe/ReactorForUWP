#!/usr/bin/env bash
# ─────────────────────────────────────────────────────────────────────────────
# Reactor.Xaml.Cli — zero-cache launcher.
#
# Forces a NON-INCREMENTAL rebuild of the CLI and its whole project dependency
# graph (Translator + Roslyn) on every run, then executes it with your args.
# This guarantees the emitted .xaml always reflects the current source — never
# a stale cached DLL. (--no-incremental turns off incremental compilation and
# rebuilds dependencies from scratch.)
#
# Usage:
#   ./run.sh <outputDir> <sourceFile1> [sourceFile2 ...]
#   ./run.sh <outputDir> @<responseFile>
#
# Env:
#   REACTOR_XAML_CONFIG=Release   build configuration (default: Debug)
# ─────────────────────────────────────────────────────────────────────────────
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cfg="${REACTOR_XAML_CONFIG:-Debug}"

dotnet build "$here/Reactor.Xaml.Cli.csproj" -c "$cfg" --no-incremental -v quiet >/dev/null
exec dotnet "$here/bin/$cfg/net10.0/Reactor.Xaml.Cli.dll" "$@"
