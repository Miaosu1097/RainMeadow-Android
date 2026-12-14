#!/bin/sh
# Attach the per-file update payload to an existing (draft) GitHub Release.
#
#   tools/rain-meadow/release-assets.sh <release_tag> <game_revision>
#
# Expects the built mod tree at:
#   ${RAIN_MEADOW_RELEASE_ROOT:-release/Rain-Meadow/<revision>}/mods/RainMeadow-android
# and GH_TOKEN in the environment. Files already on the release are skipped.
set -eu

TAG=${1:?release tag}
REVISION=${2:?game revision}
ROOT=${RAIN_MEADOW_RELEASE_ROOT:-release/Rain-Meadow/$REVISION}
MOD="$ROOT/mods/RainMeadow-android"
VERSION=${RAIN_MEADOW_PE_VERSION:-}

TMPDIR_ASSETS=""
cleanup() {
  [ -n "$TMPDIR_ASSETS" ] && rm -rf "$TMPDIR_ASSETS"
}
trap cleanup EXIT INT TERM

if [ ! -d "$MOD" ]; then
  # The build ships a single zip; unpack it and attach from the extracted tree.
  ZIP="$ROOT/RainMeadow-android.zip"
  if [ ! -f "$ZIP" ]; then
    echo "neither $MOD nor $ZIP exists" >&2
    exit 1
  fi
  TMPDIR_ASSETS=$(mktemp -d)
  unzip -q "$ZIP" -d "$TMPDIR_ASSETS"
  # The CI zip packs the mod contents at the archive root; older local packages
  # nest them under RainMeadow-android/. Accept both layouts.
  if [ -f "$TMPDIR_ASSETS/modinfo.json" ]; then
    MOD="$TMPDIR_ASSETS"
  elif [ -d "$TMPDIR_ASSETS/RainMeadow-android" ]; then
    MOD="$TMPDIR_ASSETS/RainMeadow-android"
  else
    echo "zip has no modinfo.json (contents: $(ls -1 "$TMPDIR_ASSETS" | head -5 | tr '\n' ' '))" >&2
    exit 1
  fi
  echo "using mod tree extracted from $ZIP: $MOD"
fi
if [ -z "$VERSION" ]; then
  VERSION=$(python3 -IB - <<'PY'
import re, pathlib
p = pathlib.Path('src/mods/Rain-Meadow-1.16.3/Online/AndroidExtras/AndroidBuildInfo.cs')
m = re.search(r'PeVersion\s*=\s*"([^"]+)"', p.read_text(encoding='utf-8'))
print(m.group(1) if m else '')
PY
)
fi
if [ -z "$VERSION" ]; then
  echo "cannot determine PE version" >&2
  exit 1
fi
echo "attaching assets for PE $VERSION to $TAG"

STAGE=$(mktemp -d)

upload() {
  src=$1; name=$2
  if [ ! -f "$src" ]; then
    echo "skip (missing) $src" >&2
    return 0
  fi
  # gh release upload ignores "file#name" on older CLI versions, so stage the
  # file under its final name before uploading.
  cp -f "$src" "$STAGE/$name"
  gh release upload "$TAG" "$STAGE/$name" --clobber >/dev/null
  rm -f "$STAGE/$name"
  echo "uploaded $name"
}

upload "$MOD/plugins/Rain Meadow.dll"                        "RainMeadow-android-$VERSION.dll"
for lang in chi jap kor rus spa fre por; do
  upload "$MOD/text/text_$lang/strings.txt"                  "text_$lang-$VERSION.txt"
done
upload "$MOD/illustrations/rainmeadow introroll/titleandground.png" "titleandground-$VERSION.png"
upload "$MOD/illustrations/rainmeadow introroll/baked.png"          "baked-$VERSION.png"
upload "$MOD/illustrations/rainmeadowtitle/title_chi.png"           "title_chi-$VERSION.png"
upload "$MOD/illustrations/rainmeadowtitle/shadow_chi.png"          "shadow_chi-$VERSION.png"
upload "$MOD/illustrations/pe_arena_chi.png"                        "pe_arena_chi-$VERSION.png"
upload "$MOD/illustrations/pe_arena_chi_shadow.png"                 "pe_arena_chi_shadow-$VERSION.png"
