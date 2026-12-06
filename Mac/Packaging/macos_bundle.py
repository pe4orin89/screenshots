"""Manage temporary mounts and their registrations with Launch Services."""
from contextlib import contextmanager
from pathlib import Path
import subprocess
import tempfile

APP_NAME = 'Screenshots.app'
BUNDLE_ID = 'com.pavelshpagin.screenshots.preview'
INSTALL_PATH = Path('/Applications') / APP_NAME
LSREGISTER = '/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister'


def unregister_app(app):
    if app.is_dir():
        # Launch Services also returns an error when the path was never registered.
        subprocess.run([LSREGISTER, '-u', str(app)], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)


@contextmanager
def mounted_app(dmg):
    with tempfile.TemporaryDirectory(prefix='screenshots-mount-') as temporary:
        mounted = Path(temporary) / 'mounted'
        mounted.mkdir()
        subprocess.run(['hdiutil', 'attach', '-readonly', '-nobrowse', '-mountpoint', str(mounted), str(dmg)], check=True)
        app = mounted / APP_NAME
        try:
            yield app
        finally:
            try:
                unregister_app(app)
            finally:
                subprocess.run(['hdiutil', 'detach', str(mounted)], check=True)
