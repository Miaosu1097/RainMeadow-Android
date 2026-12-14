"""Exercise the CI checker against a disposable Git index."""

from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

from PIL import Image


CHECKER = Path(__file__).resolve().parents[1] / 'tools/rain-meadow/check_source.py'


class SourceCheckTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.git('init', '--quiet')

    def git(self, *args):
        subprocess.run(['git', *args], cwd=self.root, check=True)

    def path(self, name):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        return path

    def image(self, name, kind):
        path = self.path(name)
        Image.new('RGB', (16, 16)).save(path, kind)
        return path

    def check_source(self, stage=True):
        if stage:
            self.git('add', '--all')
        return subprocess.run([sys.executable, '-IB', str(CHECKER)], cwd=self.root,
                              capture_output=True, text=True)

    def test_accepts_source_and_expected_release_resources(self):
        self.path('README.md').write_text('源码', encoding='utf-8')
        for name in ('assets/notice-v23.png', 'dist/baked-2.0.31.png',
                     'docs/media/cover.png'):
            self.image(name, 'PNG')
        self.image('docs/media/preview7.jpg', 'JPEG')
        # Minimal header fixture: do not execute or load a DLL.
        dos, pe = bytearray(64), bytearray(24)
        dos[:2], dos[60], pe[:4], pe[23] = b'MZ', 64, b'PE\0\0', 0x20
        self.path('dist/RainMeadow-android-2.0.31.dll').write_bytes(dos + pe)
        result = self.check_source()
        self.assertEqual(result.returncode, 0, result.stderr)

    def test_rejects_wrong_paths_and_wrong_formats(self):
        invalid = ('dist/other-2.0.31.png', 'dist/nested/baked-2.0.31.png',
                   'docs/media/preview0.jpg', 'docs/media/preview2.jpg',
                   'docs/media/README-cover.png', 'assets/notice-v23.png',
                   'assets/notice-v24.png', 'dist/RainMeadow-android-2.0.31.dll',
                   'src/unexpected.bin')
        for name in invalid[:5]:
            self.image(name, 'PNG' if name != 'docs/media/preview0.jpg' else 'JPEG')
        self.path(invalid[5]).write_bytes(b'not an image')
        truncated = self.image(invalid[6], 'PNG')
        truncated.write_bytes(truncated.read_bytes()[:50])
        self.path(invalid[7]).write_bytes(b'not a DLL')
        self.path(invalid[8]).write_bytes(b'\x00')
        result = self.check_source()
        self.assertEqual(result.returncode, 1)
        for name in invalid:
            with self.subTest(name=name):
                self.assertIn(f'  {name}', result.stderr)

    def test_rejects_truncated_jpeg(self):
        path = self.image('docs/media/preview2.jpg', 'JPEG')
        path.write_bytes(path.read_bytes()[:-30])
        result = self.check_source()
        self.assertEqual(result.returncode, 1)
        self.assertIn('docs/media/preview2.jpg', result.stderr)

    def test_rejects_symlink_even_if_materialized_as_text(self):
        self.path('README.md').write_text('text', encoding='utf-8')
        self.git('add', 'README.md')
        # Write an index symlink without relying on OS symlink privileges.
        blob = subprocess.check_output(['git', 'hash-object', 'README.md'],
                                       cwd=self.root, text=True).strip()
        self.path('link.txt').write_text('README.md', encoding='utf-8')
        self.git('update-index', '--add', '--cacheinfo', f'120000,{blob},link.txt')
        result = self.check_source(stage=False)
        self.assertEqual(result.returncode, 1)
        self.assertIn('link.txt', result.stderr)


if __name__ == '__main__':
    unittest.main()
