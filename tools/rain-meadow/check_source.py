"""Check tracked files before obtaining external build inputs."""

from pathlib import Path
import os
import re
import subprocess
import sys


def valid_notice_png(data):
    if not data.startswith(b'\x89PNG\r\n\x1a\n'):
        return False
    try:
        return subprocess.run(['pngcheck', '-q'], input=data).returncode == 0
    except FileNotFoundError:
        sys.exit('Install pngcheck to validate notice images.')


def main():
    paths = subprocess.check_output(['git', 'ls-files', '-z']).split(b'\0')[:-1]
    binaries = []
    for encoded in paths:
        file = Path(os.fsdecode(encoded))
        if file.is_symlink() or not file.is_file():
            binaries.append(file)
            continue
        if file.parent == Path('dist') and file.match('RainMeadow-android-*.dll'):
            continue
        data = file.read_bytes()
        if re.fullmatch(r'assets/notice-v[0-9]+\.png', file.as_posix()):
            if not valid_notice_png(data):
                binaries.append(file)
            continue
        try:
            data.decode('utf-8')
        except UnicodeDecodeError:
            binaries.append(file)
            continue
        if b'\0' in data:
            binaries.append(file)
    if binaries:
        print('Tracked files failed the source check:', file=sys.stderr)
        for file in binaries:
            print(f'  {file}', file=sys.stderr)
        return 1
    print(f'Checked {len(paths)} tracked files.')
    return 0


if __name__ == '__main__':
    sys.exit(main())
