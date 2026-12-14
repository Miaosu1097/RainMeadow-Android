"""Reject tracked binary build inputs while allowing known release media."""

from pathlib import Path
import os
import re
import subprocess
import sys
import warnings


IMAGE_DIRECTORIES = {Path('assets'), Path('dist'), Path('docs/media')}
IMAGE_FORMATS = {'.png': 'PNG', '.jpg': 'JPEG', '.jpeg': 'JPEG'}
RELEASE_DLL_PATH = re.compile(r'dist/RainMeadow-android-[A-Za-z0-9][A-Za-z0-9.-]*\.dll')


def valid_image(file, expected):
    try:
        from PIL import Image
    except ImportError:
        sys.exit('Install Pillow for this Python interpreter to validate release media.')

    try:
        with warnings.catch_warnings():
            warnings.simplefilter('error', Image.DecompressionBombWarning)
            with Image.open(file, formats=[expected]) as image:
                image.verify()
            # verify() alone does not decode all formats (notably JPEG).
            with Image.open(file, formats=[expected]) as image:
                image.load()
    except (OSError, SyntaxError, ValueError, Image.DecompressionBombWarning,
            Image.DecompressionBombError):
        return False
    return True


def has_dll_header(file):
    # This is a format sanity check, not a trust check or an assembly load.
    with file.open('rb') as stream:
        dos = stream.read(64)
        if len(dos) != 64 or dos[:2] != b'MZ':
            return False
        offset = int.from_bytes(dos[60:64], 'little')
        if offset < len(dos):
            return False
        stream.seek(offset)
        pe = stream.read(24)
        return (len(pe) == 24 and pe[:4] == b'PE\0\0'
                and bool(int.from_bytes(pe[22:24], 'little') & 0x2000))


def allowed(file):
    name = file.as_posix()
    image_format = IMAGE_FORMATS.get(file.suffix.lower())
    if file.parent in IMAGE_DIRECTORIES and image_format:
        return valid_image(file, image_format)
    if RELEASE_DLL_PATH.fullmatch(name):
        return has_dll_header(file)
    data = file.read_bytes()
    try:
        data.decode('utf-8')
    except UnicodeDecodeError:
        return False
    return b'\0' not in data


def main():
    entries = subprocess.check_output(['git', 'ls-files', '--stage', '-z']).split(b'\0')[:-1]
    rejected = []
    for entry in entries:
        metadata, encoded = entry.split(b'\t', 1)
        mode, _, stage = metadata.split()
        file = Path(os.fsdecode(encoded))
        try:
            ok = (mode in (b'100644', b'100755') and stage == b'0'
                  and not file.is_symlink()
                  and not any(parent.is_symlink() for parent in file.parents)
                  and file.is_file() and allowed(file))
        except OSError:
            ok = False
        if not ok:
            rejected.append(file)
    if rejected:
        print('Tracked files failed the source check:', file=sys.stderr)
        for file in rejected:
            print(f'  {file}', file=sys.stderr)
        return 1
    print(f'Checked {len(entries)} tracked files.')
    return 0


if __name__ == '__main__':
    sys.exit(main())
