#!/bin/sh
# Run from the Android build checkout after ci.sh test. Supply the Managed directory
# extracted for that build and the plugin under its original assembly filename.
set -eu
fixture=0
if [ "${1:-}" = "--game-fixture" ]; then
    fixture=1
    shift
fi
if [ "$#" -ne 3 ]; then
    echo "usage: sh test/android-runtime/run-probe.sh [--game-fixture] PROBE.cs MANAGED_DIR PLUGIN_DLL" >&2
    exit 2
fi
probe=$(realpath "$1")
managed=$(realpath "$2")
plugin=$(realpath "$3")
WORKSPACE_ROOT=$(pwd)
. tools/rain-meadow/env.sh
stage=$(mktemp -d "$TMPDIR/regression.XXXXXX")
if [ "$fixture" -eq 1 ]; then
    # Use the JIT replay's copy without the two Unity-dependent static initializers.
    MONO_PATH= mono work/rain-meadow/il-replay/Replay.exe --game-fixture "$managed" "$stage/Assembly-CSharp.dll"
fi
sh tools/rain-meadow/csc.sh -langversion:latest -out:"$stage/probe.exe" \
    -r:"$managed/Assembly-CSharp.dll" -r:"$managed/UnityEngine.CoreModule.dll" \
    -r:"$plugin" "$probe"
MONO_PATH="$(dirname "$MONO_FRAMEWORK_REFS")/4.5:$(dirname "$plugin"):$managed:libs/rain-meadow:work/rain-meadow/steam/dependencies${MONO_PATH:+:$MONO_PATH}" mono "$stage/probe.exe"
