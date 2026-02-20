#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
WORK_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
DUMP_DIR="$WORK_ROOT/tmp/dac"

mkdir -p "$DUMP_DIR"

# -------------------------------------------------------------------
# We MUST use the locally built runtime so the coredump contains the
# locally built CLR — not the system .NET. The testhost is a full
# dotnet layout (dotnet host + shared framework) from the local build.
# The DAC loaded by tests must match the runtime in the dump.
# -------------------------------------------------------------------
TESTHOST_DIR="$WORK_ROOT/runtime/artifacts/bin/testhost/net11.0-linux-Release-x64"
DOTNET_HOST="$TESTHOST_DIR/dotnet"
FRAMEWORK_DIR="$TESTHOST_DIR/shared/Microsoft.NETCore.App/11.0.0"

if [[ ! -x "$DOTNET_HOST" ]]; then
    echo "ERROR: Locally built dotnet host not found at $DOTNET_HOST"
    echo "Build the runtime first:"
    echo "  cd runtime && ./build.sh -s clr -c Release"
    echo "  cd runtime && ./build.sh -s libs -c Release"
    exit 1
fi

# Verify the framework has the DAC and native libs
for lib in libcoreclr.so libmscordaccore.so libSystem.Native.so; do
    if [[ ! -f "$FRAMEWORK_DIR/$lib" ]]; then
        echo "ERROR: $lib not found in $FRAMEWORK_DIR"
        echo "Did you build libs?  cd runtime && ./build.sh -s libs -c Release"
        exit 1
    fi
done

echo "Using locally built runtime:"
echo "  Host:      $DOTNET_HOST"
echo "  Framework: $FRAMEWORK_DIR"
echo "  DAC:       $FRAMEWORK_DIR/libmscordaccore.so"

# Build CrashApp with the system SDK (produces managed assemblies)
SYSTEM_DOTNET="$(command -v dotnet 2>/dev/null || true)"
if [[ -z "$SYSTEM_DOTNET" ]]; then
    SYSTEM_DOTNET="$WORK_ROOT/runtime/.dotnet/dotnet"
fi
if [[ ! -x "$SYSTEM_DOTNET" ]]; then
    echo "ERROR: No dotnet SDK found for building. Install the .NET SDK."
    exit 1
fi
echo ""
echo "Building CrashApp (using SDK: $SYSTEM_DOTNET)..."
"$SYSTEM_DOTNET" build "$SCRIPT_DIR/tools/CrashApp/CrashApp.csproj" -c Release --nologo -v q

# Set dump collection environment variables
export DOTNET_DbgEnableMiniDump=1
export DOTNET_DbgMiniDumpType=4
export DOTNET_DbgMiniDumpName="$DUMP_DIR/CrashApp.%p.%t.dmp"
export DOTNET_EnableCrashReport=1
export DOTNET_CreateDumpDiagnostics=1

# Run CrashApp with the locally built runtime host.
# The testhost has 11.0.0 but CrashApp targets net10.0, so use roll-forward.
CRASH_APP_DLL="$SCRIPT_DIR/tools/CrashApp/bin/Release/net10.0/CrashApp.dll"
if [[ ! -f "$CRASH_APP_DLL" ]]; then
    echo "ERROR: CrashApp.dll not found after build at $CRASH_APP_DLL"
    exit 1
fi

export DOTNET_ROLL_FORWARD=LatestMajor

echo ""
echo "Running CrashApp via locally built runtime..."
echo "  Host:          $DOTNET_HOST"
echo "  CrashApp.dll:  $CRASH_APP_DLL"
echo "  Roll-forward:  LatestMajor (net10.0 → 11.0.0)"
echo "  Dump directory: $DUMP_DIR"

# CrashApp throws an unhandled exception, so it will exit non-zero
"$DOTNET_HOST" exec "$CRASH_APP_DLL" || true

# Find the newest dump
NEWEST_DUMP=$(ls -t "$DUMP_DIR"/*.dmp 2>/dev/null | head -1)
if [[ -n "$NEWEST_DUMP" ]]; then
    echo ""
    echo "✅ Coredump generated: $NEWEST_DUMP"
    echo "   Size: $(du -h "$NEWEST_DUMP" | cut -f1)"
    # Verify it came from the locally built runtime
    EXECFN=$(file "$NEWEST_DUMP" | grep -oP "execfn: '[^']*'" || true)
    echo "   $EXECFN"
    if echo "$EXECFN" | grep -q "testhost"; then
        echo "   ✅ Dump is from locally built runtime (testhost)"
    elif echo "$EXECFN" | grep -q "CrashApp"; then
        echo "   ✅ Dump is from CrashApp (verify runtime version in dump)"
    else
        echo "   ⚠️  WARNING: Dump may not be from locally built runtime!"
        echo "   Expected execfn to contain 'testhost' or 'CrashApp'"
    fi
else
    echo "WARNING: No dump file found in $DUMP_DIR"
    echo "The crash may not have produced a dump. Check createdump diagnostics above."
    exit 1
fi
