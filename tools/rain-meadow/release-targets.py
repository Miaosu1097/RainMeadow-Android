#!/usr/bin/env python3
"""Print a version.json targets block pointing at release assets of one tag.

    tools/rain-meadow/release-targets.py <release_tag>

Every file is downloaded once to compute its sha256, so the generated block can
be pasted into version.json (or used by a future automation step).
"""
import hashlib
import json
import sys
import urllib.request

REPO = "Miaosu1097/RainMeadow-Android"

TARGETS = [
    ("plugins/Rain Meadow.dll", "RainMeadow-android-{v}.dll", True),
    ("text/text_chi/strings.txt", "text_chi-{v}.txt", False),
    ("text/text_jap/strings.txt", "text_jap-{v}.txt", False),
    ("text/text_kor/strings.txt", "text_kor-{v}.txt", False),
    ("text/text_rus/strings.txt", "text_rus-{v}.txt", False),
    ("text/text_spa/strings.txt", "text_spa-{v}.txt", False),
    ("text/text_fre/strings.txt", "text_fre-{v}.txt", False),
    ("text/text_por/strings.txt", "text_por-{v}.txt", False),
    ("illustrations/rainmeadow introroll/titleandground.png", "titleandground-{v}.png", False),
    ("illustrations/rainmeadow introroll/baked.png", "baked-{v}.png", False),
    ("illustrations/rainmeadowtitle/title_chi.png", "title_chi-{v}.png", False),
    ("illustrations/rainmeadowtitle/shadow_chi.png", "shadow_chi-{v}.png", False),
    ("illustrations/pe_arena_chi.png", "pe_arena_chi-{v}.png", False),
    ("illustrations/pe_arena_chi_shadow.png", "pe_arena_chi_shadow-{v}.png", False),
]


def main():
    if len(sys.argv) != 3:
        sys.exit("usage: release-targets.py <release_tag> <pe_version>")
    tag, version = sys.argv[1], sys.argv[2]
    out = []
    for path, pattern, _primary in TARGETS:
        name = pattern.format(v=version)
        url = "https://github.com/%s/releases/download/%s/%s" % (REPO, tag, name)
        with urllib.request.urlopen(url, timeout=300) as r:
            digest = hashlib.sha256(r.read()).hexdigest()
        out.append({"path": path, "url": url, "sha256": digest})
        print("hashed", name, digest[:12], file=sys.stderr)
    json.dump(out, sys.stdout, ensure_ascii=False, indent=2)
    print()


if __name__ == "__main__":
    main()
