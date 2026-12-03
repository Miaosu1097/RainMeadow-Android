"""Reject tracked binary files before obtaining external build inputs."""

from hashlib import sha256
from pathlib import Path
import os
import subprocess
import sys


# Published notice assets and mod builds present in the Android source baseline.
PUBLISHED_ASSETS = {
    "assets/notice-v15.png": "9845623522aee57ba9871036d422d4bb37da95cbe742beee351d9f8954a5dc73",
    "assets/notice-v17.png": "c3ed9ba459cd8a6a5dbc3c7114972c4476f43b35add1300e7803b3c31ea2d7eb",
    "dist/RainMeadow-android-0.1.16.3-lanfix-v1.2-fix.dll": "80d84c4ffd399ee0e2980cb8e4466969909eeee91a72c611290363b24720d840",
    "dist/RainMeadow-android-0.1.16.3-lanfix-v1.2.1.dll": "271dc170c3454b9d693e532f000b0a96848ec1ea6cca7b41b16d92cad8e0939a",
    "dist/RainMeadow-android-0.1.16.3-lanfix-v1.2.dll": "e16959034f792da57c6c19bafc8940369c9e5c1246b2a1deef3f1f00e877fedb",
    "dist/RainMeadow-android-0.1.16.3-safe4-v1.3.0.dll": "854b9274da68591b16ac3d955ef282a6bfbee350d8f88f42ad9134457bb46f42",
}


def main():
    paths = subprocess.check_output(['git', 'ls-files', '-z']).split(b'\0')[:-1]
    binaries = []
    for encoded in paths:
        file = Path(os.fsdecode(encoded))
        if file.is_symlink():
            binaries.append(file)
            continue
        data = file.read_bytes()
        if file.as_posix() in PUBLISHED_ASSETS and sha256(data).hexdigest() == PUBLISHED_ASSETS[file.as_posix()]:
            continue
        try:
            data.decode('utf-8')
        except UnicodeDecodeError:
            binaries.append(file)
            continue
        if b'\0' in data:
            binaries.append(file)
    if binaries:
        print('Move tracked binary inputs out of the source repository:', file=sys.stderr)
        for file in binaries:
            print(f'  {file}', file=sys.stderr)
        return 1
    print(f'Checked {len(paths)} tracked source files.')
    return 0


if __name__ == '__main__':
    sys.exit(main())
