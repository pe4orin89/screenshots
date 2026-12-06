"""Check that an update keeps the installed bundle and can roll back."""
from pathlib import Path
import plistlib
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

if sys.platform == 'darwin':
    import install_app


@unittest.skipUnless(sys.platform == 'darwin', 'Requires macOS atomic rename')
class InstallTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.destination = self.root / 'Applications/Screenshots.app'
        self.source = self.root / 'Incoming/Screenshots.app'
        self.create_bundle(self.source, 'new')

        def run(args, **kwargs):
            if args[0] == 'ditto':
                shutil.copytree(args[1], args[2])

        for mock in (patch.object(install_app.subprocess, 'run', side_effect=run),
                     patch.object(install_app, 'quit_installed_app')):
            mock.start()
            self.addCleanup(mock.stop)

    @staticmethod
    def create_bundle(app, build, bundle_id='com.pavelshpagin.screenshots.preview'):
        contents = app / 'Contents'
        contents.mkdir(parents=True)
        (contents / 'Info.plist').write_bytes(plistlib.dumps({
            'CFBundleIdentifier': bundle_id, 'CFBundleExecutable': 'Screenshots', 'CFBundleVersion': build
        }))

    def installed_build(self):
        return plistlib.loads((self.destination / 'Contents/Info.plist').read_bytes())['CFBundleVersion']

    def test_fresh_install_then_update_keeps_one_bundle_at_same_inode(self):
        self.destination.parent.mkdir()
        install_app.install_bundle(self.source, self.destination)
        inode = self.destination.stat().st_ino
        self.assertEqual(self.installed_build(), 'new')

        next_bundle = self.root / 'Next/Screenshots.app'
        self.create_bundle(next_bundle, 'next')
        install_app.install_bundle(next_bundle, self.destination)
        self.assertEqual(self.installed_build(), 'next')
        self.assertEqual(self.destination.stat().st_ino, inode)
        self.assertEqual(list(self.destination.parent.iterdir()), [self.destination])

    def test_failed_verification_restores_the_existing_bundle(self):
        self.create_bundle(self.destination, 'old')
        inode = self.destination.stat().st_ino

        def verify(app):
            if app == self.destination:
                raise subprocess.CalledProcessError(1, 'codesign')

        with patch.object(install_app, 'verify_signature', side_effect=verify), \
                self.assertRaises(subprocess.CalledProcessError):
            install_app.install_bundle(self.source, self.destination)
        self.assertEqual(self.installed_build(), 'old')
        self.assertEqual(self.destination.stat().st_ino, inode)
        self.assertEqual(list(self.destination.parent.iterdir()), [self.destination])

    def test_install_rejects_an_unrelated_application_at_the_destination(self):
        self.create_bundle(self.destination, 'old', bundle_id='example.other.app')
        with self.assertRaisesRegex(ValueError, 'is not Screenshots'):
            install_app.install_bundle(self.source, self.destination)
        self.assertEqual(self.installed_build(), 'old')
