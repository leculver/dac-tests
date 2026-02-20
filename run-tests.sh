#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
WORK_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
DUMP_DIR="$WORK_ROOT/tmp/dac"

mkdir -p "$DUMP_DIR"

# Set dump collection env vars so crashes during testing produce dumps
export DOTNET_DbgEnableMiniDump=1
export DOTNET_DbgMiniDumpType=4
export DOTNET_DbgMiniDumpName="$DUMP_DIR/%e.%p.%t.dmp"
export DOTNET_EnableCrashReport=1
export DOTNET_CreateDumpDiagnostics=1

echo "Running tests with dump collection enabled..."
echo "Dump directory: $DUMP_DIR"

dotnet test "$SCRIPT_DIR/dac-linux-hardening.sln" --nologo "$@"
