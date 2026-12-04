#!/usr/bin/env python3
"""Run from the prepared checkout: python3 path/to/run.py path/to/Probe.cs [...]"""
import re
import subprocess
import sys
from pathlib import Path
from tempfile import TemporaryDirectory

root = Path("src/mods/Rain-Meadow-1.16.3").resolve()
directive = re.compile(r"^// (source|include|method|optional-method|branch): (.*?)$", re.M)


def extract_method(source, name, optional):
    signature = re.search(
        r"^( +)(?:private|public|protected|internal) [^\n]*\b"
        + re.escape(name) + r"\([^;\n]*\)[^;\n]*$",
        source, re.M,
    )
    if signature is None:
        if optional:
            return ""
        raise ValueError(f"Cannot extract production method {name}")
    end = re.search(r"^" + signature[1] + r"}", source[signature.end():], re.M)
    return source[signature.start():signature.end() + end.end()]


def run(probe):
    includes = []
    source = ""

    def expand(match):
        nonlocal source
        kind, value = match.groups()
        if kind == "source":
            source = (root / value).read_text()
        elif kind == "include":
            includes.append(root / value)
        elif kind == "branch":
            return re.search(value, source, re.S)[0]
        else:
            return extract_method(source, value, optional=kind == "optional-method")
        return ""

    print(probe.stem, flush=True)
    generated = directive.sub(expand, probe.read_text())
    with TemporaryDirectory() as tmp:
        cs = Path(tmp) / probe.name
        exe = cs.with_suffix(".exe")
        cs.write_text(generated)
        subprocess.run(["sh", "tools/rain-meadow/csc.sh", "-langversion:latest",
                        "-nowarn:0649", "-define:RAIN_MEADOW_ANDROID", f"-out:{exe}", str(cs), *map(str, includes)], check=True)
        return subprocess.run(["mono", str(exe)]).returncode


if len(sys.argv) < 2:
    sys.exit(__doc__)
sys.exit(any([run(Path(a).resolve()) for a in sys.argv[1:]]))
