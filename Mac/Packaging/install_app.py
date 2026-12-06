"""Install a Screenshots disk image at /Applications/Screenshots.app."""
import argparse
from contextlib import contextmanager
import ctypes
import fcntl
import os
from pathlib import Path
import plistlib
import shutil
import subprocess
import tempfile

from macos_bundle import APP_NAME, BUNDLE_ID, INSTALL_PATH, LSREGISTER, mounted_app, unregister_app

RENAME_SWAP = 0x00000002
RENAME_EXCL = 0x00000004


def check_bundle(app):
    contents = app / 'Contents'
    if app.is_symlink() or contents.is_symlink() or not contents.is_dir():
        raise ValueError(f'Expected a Screenshots application bundle at {app}')
    with (contents / 'Info.plist').open('rb') as file:
        info = plistlib.load(file)
    if info.get('CFBundleIdentifier') != BUNDLE_ID or info.get('CFBundleExecutable') != 'Screenshots':
        raise ValueError(f'The application at {app} is not Screenshots')


def verify_signature(app):
    subprocess.run(['codesign', '--verify', '--deep', '--strict', str(app)], check=True)


def rename_bundle(source, destination, flags):
    rename = ctypes.CDLL(None, use_errno=True).renamex_np
    rename.argtypes = [ctypes.c_char_p, ctypes.c_char_p, ctypes.c_uint]
    rename.restype = ctypes.c_int
    if rename(os.fsencode(source), os.fsencode(destination), flags) != 0:
        error = ctypes.get_errno()
        raise OSError(error, os.strerror(error), str(destination))


@contextmanager
def lock_install_directory(directory):
    descriptor = os.open(directory, os.O_RDONLY)
    try:
        fcntl.flock(descriptor, fcntl.LOCK_EX)
        yield
    finally:
        os.close(descriptor)


def quit_installed_app(app, work):
    helper = work / 'quit-screenshots'
    source = Path(__file__).with_name('quit_installed_app.m')
    subprocess.run(['xcrun', 'clang', '-fobjc-arc', '-framework', 'Cocoa', str(source), '-o', str(helper)], check=True)
    subprocess.run([str(helper), str(app.resolve())], check=True)


def install_bundle(source, destination):
    check_bundle(source)
    with lock_install_directory(destination.parent):
        replacing = destination.exists()
        if replacing or destination.is_symlink():
            check_bundle(destination)

        work = Path(tempfile.mkdtemp(prefix='.screenshots-update-', dir=destination.parent))
        staged = work / APP_NAME
        preserve_backup = False
        try:
            subprocess.run(['ditto', str(source), str(staged)], check=True)
            verify_signature(staged)
            if replacing:
                quit_installed_app(destination, work)
                # Keep the installed bundle directory where macOS already knows it.
                incoming, installed = staged / 'Contents', destination / 'Contents'
                flags = RENAME_SWAP
            else:
                incoming, installed = staged, destination
                flags = RENAME_EXCL

            rename_bundle(incoming, installed, flags)
            try:
                verify_signature(destination)
            except BaseException:
                try:
                    rename_bundle(installed, incoming, flags)
                except OSError as error:
                    preserve_backup = True
                    raise RuntimeError(f'Update rollback failed. Recovery files are in {work}') from error
                raise
        finally:
            if not preserve_backup:
                try:
                    unregister_app(staged)
                finally:
                    shutil.rmtree(work)
        subprocess.run([LSREGISTER, '-f', str(destination)], check=True)
        subprocess.run(['/usr/bin/open', str(destination)], check=True)


def install_disk_image(dmg):
    with mounted_app(dmg.resolve(strict=True)) as source:
        install_bundle(source, INSTALL_PATH)
    print(f'Screenshots installed and opened at {INSTALL_PATH}.')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('dmg', type=Path, help='Path to the Screenshots disk image')
    install_disk_image(parser.parse_args().dmg)


if __name__ == '__main__':
    main()
