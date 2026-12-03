#!/bin/sh
# Run from a prepared checkout; optional argument is the existing Newtonsoft DLL.
set -eu
probe=$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd)/ManifestUpdateProbe.cs
json=$(realpath "${1:-libs/rain-meadow/Newtonsoft.Json.dll}")
source=src/mods/Rain-Meadow-1.16.3/Online/AndroidExtras
scratch=$(mktemp -d)
trap 'rm -rf "$scratch"' EXIT HUP INT TERM
sh tools/rain-meadow/csc.sh -langversion:latest -r:"$json" -out:"$scratch/ManifestUpdateProbe.exe" \
    "$probe" "$source/ManifestFileUpdate.cs" "$source/DeltaPackage.cs"
export MONO_PATH="$(dirname "$json")${MONO_PATH:+:$MONO_PATH}"
mono "$scratch/ManifestUpdateProbe.exe" prepare "$scratch"
mono "$scratch/ManifestUpdateProbe.exe" recover "$scratch"
