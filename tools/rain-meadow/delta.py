"""Build and verify file-level Android mod update packages."""

import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import stat
import subprocess
import sys
from tempfile import TemporaryDirectory
from zipfile import ZIP_DEFLATED, ZIP_STORED, ZipFile, ZipInfo


FULL_ZIP = "RainMeadow-android.zip"
LEGACY_ZIP = "RainMeadow-android-steam-sdr.zip"
DELTA_ZIP = "RainMeadow-android-delta.zip"
RELEASE_TAG = re.compile(r"v([0-9]+(?:\.[0-9]+){2,3})-android\.([1-9][0-9]{0,9})")
GAME_REVISION = re.compile(r"[a-zA-Z0-9][a-zA-Z0-9_.-]*")
SHA = re.compile(r"[0-9a-f]{64}")
REQUIRED = {"modinfo.json", "plugins/Rain Meadow.dll"}


def digest(stream):
    sha = hashlib.sha256()
    for chunk in iter(lambda: stream.read(1024 * 1024), b""):
        sha.update(chunk)
    return sha.hexdigest()


def file_digest(path):
    with path.open("rb") as stream:
        return digest(stream)


def valid_path(name):
    return (
        all(part and not part.startswith(".") and part == part.rstrip(". ")
            for part in name.split("/"))
        and not any(ord(char) < 32 or char in '\\:*?"<>|' for char in name)
    )


def inventory(archive):
    files = {}
    seen = set()
    for entry in archive.infolist():
        name = entry.filename
        if entry.is_dir():
            if not valid_path(name[:-1]):
                raise ValueError(f"Unsafe ZIP directory: {name!r}")
            continue
        if (
            not valid_path(name) or name.casefold() in seen
            or stat.S_ISLNK(entry.external_attr >> 16)
        ):
            raise ValueError(f"Unsafe or duplicate ZIP entry: {name!r}")
        seen.add(name.casefold())
        with archive.open(entry) as stream:
            files[name] = digest(stream)
    return files


def operations(base, target):
    paths_by_case = {}
    for name in base.keys() | target.keys():
        if not valid_path(name):
            raise ValueError(f"Unsafe update path: {name!r}")
        previous = paths_by_case.setdefault(name.casefold(), name)
        if previous != name:
            raise ValueError(f"Case-only file name change requires a full install: {previous}, {name}")
    for name in paths_by_case:
        parent = name.rpartition("/")[0]
        while parent:
            if parent in paths_by_case:
                raise ValueError(f"File/directory layout change requires a full install: {parent}")
            parent = parent.rpartition("/")[0]
    return (
        sorted(name for name, sha in target.items() if base.get(name) != sha),
        sorted(base.keys() - target.keys()),
    )


def release_version(tag):
    match = RELEASE_TAG.fullmatch(tag)
    if match is None or int(match[2]) > 2147483647:
        raise ValueError(f"Expected an Android release tag such as v0.1.16.3-android.5: {tag}")
    return match[1], int(match[2])


def manifest_name(revision):
    if (not GAME_REVISION.fullmatch(revision) or ".." in revision
            or revision.endswith((".", ".lock")) or len(revision) > 64):
        raise ValueError(f"Invalid game snapshot: {revision}")
    return f"RainMeadow-android-update-{revision}.json"


def validate_full(archive, files):
    if not REQUIRED.issubset(files):
        raise ValueError("Full install ZIP lacks root modinfo.json or the main plugin")
    if json.loads(archive.read("modinfo.json")).get("id") != "henpemaz_rainmeadow":
        raise ValueError("Full install ZIP is for a different mod")


def write_json(path, value):
    path.write_text(json.dumps(value, indent=2, sort_keys=True, ensure_ascii=False) + "\n",
                    encoding="utf-8")


def asset_info(path):
    return {"size": path.stat().st_size, "sha256": file_digest(path)}


def make_update(target_zip, output, revision, target_tag, base_zip=None, base_tag=None):
    _, target_build = release_version(target_tag)
    manifest = output / manifest_name(revision)
    patch = output / DELTA_ZIP
    output.mkdir(parents=True, exist_ok=True)
    patch.unlink(missing_ok=True)
    with ZipFile(target_zip) as after:
        target = inventory(after)
        validate_full(after, target)
        update = {
            "schema": 2,
            "tag": target_tag,
            "game_revision": revision,
            "files": target,
            "full": asset_info(target_zip),
        }
        if base_zip is not None:
            if base_tag is None or release_version(base_tag)[1] >= target_build:
                raise ValueError("The previous Android build must be older than the target")
            with ZipFile(base_zip) as before:
                base = inventory(before)
                validate_full(before, base)
            try:
                changed, removed = operations(base, target)
            except ValueError as error:
                print(f"{error}. Publishing the full ZIP for this build.")
            else:
                previous = {"tag": base_tag, "files": base}
                if changed:
                    with ZipFile(patch, "w") as archive:
                        for name in changed:
                            entry = ZipInfo(name)
                            entry.compress_type = ZIP_STORED if name.endswith((".ogg", ".png")) else ZIP_DEFLATED
                            entry.external_attr = 0o100644 << 16
                            with after.open(name) as content, archive.open(entry, "w") as destination:
                                shutil.copyfileobj(content, destination)
                    previous["delta"] = asset_info(patch)
                update["previous"] = previous
                print(f"{base_tag} to {target_tag}: {len(changed)} added or changed, {len(removed)} removed.")
    write_json(manifest, update)
    verify_update(target_zip, manifest, base_zip, patch if patch.exists() else None)
    return manifest


def verify_update(target_zip, manifest_file, base_zip=None, patch_zip=None):
    manifest = json.loads(manifest_file.read_text(encoding="utf-8"))
    if manifest.get("schema") != 2 or asset_info(target_zip) != manifest["full"]:
        raise ValueError("Unsupported update manifest or corrupt full ZIP")
    _, target_build = release_version(manifest["tag"])
    manifest_name(manifest["game_revision"])
    target = manifest["files"]
    with ZipFile(target_zip) as after:
        if inventory(after) != target:
            raise ValueError("Update manifest does not match the target install ZIP")

    previous = manifest.get("previous")
    if previous is None:
        if patch_zip is not None:
            raise ValueError("A full-only release must not have a difference ZIP")
        return
    if base_zip is None or release_version(previous["tag"])[1] >= target_build:
        raise ValueError("Invalid or missing previous release")
    base = previous["files"]
    changed, removed = operations(base, target)
    if not all(SHA.fullmatch(sha) for sha in (*base.values(), *target.values())):
        raise ValueError("Invalid file hash in update manifest")
    with ZipFile(base_zip) as before:
        if inventory(before) != base:
            raise ValueError("Update manifest does not match the previous install ZIP")
    if changed:
        if patch_zip is None or asset_info(patch_zip) != previous.get("delta"):
            raise ValueError("Missing or corrupt difference ZIP")
        with ZipFile(patch_zip) as patch:
            if inventory(patch) != {name: target[name] for name in changed}:
                raise ValueError("Difference ZIP is missing files or contains unexpected entries")
    elif patch_zip is not None or previous.get("delta") is not None:
        raise ValueError("Unexpected difference ZIP")
    reconstructed = {name: sha for name, sha in base.items() if name not in removed}
    reconstructed.update({name: target[name] for name in changed})
    if reconstructed != target:
        raise ValueError("The update does not reconstruct the target install ZIP")


def gh(*arguments):
    return subprocess.check_output(["gh", *arguments], text=True)


def find_base(repository, revision, target_tag):
    _, target_build = release_version(target_tag)
    index = manifest_name(revision)
    lines = gh("api", "--paginate", f"repos/{repository}/releases?per_page=100", "--jq",
               '.[] | select(.draft == false and .prerelease == false)')
    candidates = []
    for line in lines.splitlines():
        release = json.loads(line)
        tag = release["tag_name"]
        if not release["published_at"] or tag == target_tag:
            continue
        try:
            meadow, build = release_version(tag)
        except ValueError:
            continue
        names = {item["name"] for item in release["assets"]}
        # The first 1.10 packages predate the release manifests.
        legacy = revision == "1.10" and meadow == "0.1.16.3" and build <= 5
        if not (index in names or legacy):
            continue
        if build >= target_build:
            raise ValueError(f"Published build {tag} already uses a build number at or above {target_tag}")
        for filename in (FULL_ZIP, LEGACY_ZIP):
            if {filename, filename + ".sha256"}.issubset(names):
                candidates.append((build, tag, filename, index if index in names else None))
                break
    if not candidates:
        return None
    candidates.sort(key=lambda candidate: candidate[0], reverse=True)
    if len(candidates) > 1 and candidates[0][0] == candidates[1][0]:
        raise ValueError(f"Published releases reuse Android build {candidates[0][0]} for snapshot {revision}")
    return candidates[0][1:]


def prepare_release(repository, revision, target_tag, target_zip, output):
    published = find_base(repository, revision, target_tag)
    if published is None:
        print(f"No previous published full release for game snapshot {revision}.")
        make_update(target_zip, output, revision, target_tag)
        return

    base_tag, filename, index = published
    work = Path("work/rain-meadow")
    work.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(prefix="delta-", dir=work) as folder:
        root = Path(folder)
        names = [filename, filename + ".sha256"]
        if index:
            names.append(index)
        gh("release", "download", base_tag, "--repo", repository, "--dir", str(root),
           *(arg for name in names for arg in ("--pattern", name)))
        base = root / filename
        expected = (root / (filename + ".sha256")).read_text(encoding="utf-8").split()
        if expected != [file_digest(base), filename]:
            raise ValueError(f"Could not verify full ZIP downloaded from {base_tag}")
        if index:
            previous = json.loads((root / index).read_text(encoding="utf-8"))
            if previous.get("tag") != base_tag or previous.get("game_revision") != revision:
                raise ValueError(f"Could not verify update metadata for {base_tag}")
            if previous.get("schema") != 2 or previous.get("full") != asset_info(base):
                raise ValueError(f"Update metadata does not match the full ZIP from {base_tag}")
            with ZipFile(base) as archive:
                if inventory(archive) != previous.get("files"):
                    raise ValueError(f"File list does not match the full ZIP from {base_tag}")
        make_update(target_zip, output, revision, target_tag, base, base_tag)


def attach_draft_update(repository, revision, target_tag, target_zip):
    work = Path("work/rain-meadow")
    work.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(prefix="release-update-", dir=work) as folder:
        output = Path(folder)
        prepare_release(repository, revision, target_tag, target_zip, output)
        if gh("release", "view", target_tag, "--repo", repository, "--json", "isDraft",
              "--jq", ".isDraft").strip() != "true":
            raise ValueError(f"{target_tag} is not a draft release")
        assets = [output / manifest_name(revision)]
        if (output / DELTA_ZIP).exists():
            assets.append(output / DELTA_ZIP)
        gh("release", "upload", target_tag, *(str(asset) for asset in assets),
           "--repo", repository, "--clobber")
        print(f"Attached the update manifest and {len(assets) - 1} difference ZIP to {target_tag}.")


def write_build_info(tag, revision, source):
    meadow, _ = release_version(tag)
    manifest_name(revision)
    version = re.search(r'const string MeadowVersionStr\s*=\s*"([^"]+)"', source.read_text(encoding="utf-8-sig"))
    if version is None or version[1] != meadow:
        raise ValueError(f"Release tag {tag} does not match the Meadow version in {source}")
    print(f'[assembly: System.Reflection.AssemblyMetadata("RainMeadowAndroidRelease", "{tag}")]')
    print(f'[assembly: System.Reflection.AssemblyMetadata("RainMeadowAndroidGame", "{revision}")]')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    build = commands.add_parser("create")
    build.add_argument("base_zip", type=Path)
    build.add_argument("target_zip", type=Path)
    build.add_argument("output", type=Path)
    build.add_argument("revision")
    build.add_argument("base_tag")
    build.add_argument("target_tag")
    verify = commands.add_parser("verify")
    verify.add_argument("base_zip", type=Path)
    verify.add_argument("patch_zip", type=Path)
    verify.add_argument("manifest", type=Path)
    verify.add_argument("target_zip", type=Path)
    prepare = commands.add_parser("prepare")
    prepare.add_argument("repository")
    prepare.add_argument("revision")
    prepare.add_argument("target_tag")
    prepare.add_argument("target_zip", type=Path)
    prepare.add_argument("output", type=Path)
    draft = commands.add_parser("draft")
    draft.add_argument("repository")
    draft.add_argument("revision")
    draft.add_argument("target_tag")
    draft.add_argument("target_zip", type=Path)
    info = commands.add_parser("build-info")
    info.add_argument("tag")
    info.add_argument("revision")
    info.add_argument("source", type=Path)
    args = parser.parse_args()
    try:
        if args.command == "create":
            make_update(args.target_zip, args.output, args.revision, args.target_tag, args.base_zip, args.base_tag)
        elif args.command == "verify":
            verify_update(args.target_zip, args.manifest,
                          None if args.base_zip == Path("-") else args.base_zip,
                          None if args.patch_zip == Path("-") else args.patch_zip)
        elif args.command == "prepare":
            prepare_release(args.repository, args.revision, args.target_tag, args.target_zip, args.output)
        elif args.command == "draft":
            attach_draft_update(args.repository, args.revision, args.target_tag, args.target_zip)
        else:
            write_build_info(args.tag, args.revision, args.source)
    except (OSError, ValueError, KeyError, TypeError, subprocess.CalledProcessError) as error:
        parser.exit(1, f"{error}\n")


if __name__ == "__main__":
    main()
