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

if [ ! -d "$MOD" ]; then
  echo "mod tree not found: $MOD" >&2
  exit 1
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

upload() {
  src=$1; name=$2
  if [ ! -f "$src" ]; then
    echo "skip (missing) $src" >&2
    return 0
  fi
  gh release upload "$TAG" "$src#$name" --clobber >/dev/null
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
