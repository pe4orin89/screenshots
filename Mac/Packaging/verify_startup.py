"""Check Finder-style startup after copying the app out of the finished DMG."""
import json
import os
from pathlib import Path
import plistlib
import subprocess
import tempfile


def verify_launch(app, report):
    app, report = app.resolve(), report.resolve()
    with (app / 'Contents/Info.plist').open('rb') as stream:
        executable = plistlib.load(stream)['CFBundleExecutable']
    if not isinstance(executable, str) or Path(executable).name != executable:
        raise ValueError('Invalid CFBundleExecutable in installed app.')
    host = app / 'Contents/MacOS' / executable
    if not host.is_file() or not os.access(host, os.X_OK):
        raise ValueError('The installed application host is missing or not executable.')
    if report.exists():
        raise FileExistsError('Startup check requires a fresh report: ' + str(report))
    report.parent.mkdir(parents=True, exist_ok=True)
    subprocess.run(['codesign', '--verify', '--deep', '--strict', str(app)], check=True)
    # Use Launch Services, like Finder, and a different working directory from
    # the build. A successful console/OCR smoke test does not prove GUI startup.
    result = subprocess.run(['/usr/bin/open', '-W', '-n', '-a', str(app), '--args',
                             '--startup-test', str(report)],
                            cwd='/', capture_output=True, text=True, timeout=75)
    report.with_suffix('.launch.log').write_text(result.stdout + result.stderr, encoding='utf-8')
    if result.returncode:
        raise RuntimeError('Launch Services rejected the installed app: ' + result.stderr.strip())
    if not report.is_file():
        raise RuntimeError('The app did not produce a GUI startup report.')
    data = json.loads(report.read_text(encoding='utf-8'))
    if data.get('status') != 'passed':
        raise RuntimeError('Main-window startup failed: ' + str(data.get('error', data)))
    image = Path(str(report) + '.png')
    if data.get('width', 0) < 800 or data.get('height', 0) < 500 or not image.is_file() or image.stat().st_size < 4096:
        raise RuntimeError('The editor did not render a complete main window.')
    variants = data.get('images', {})
    for name in ['blue', 'graphite', 'light', 'compact']:
        expected = Path(str(report) + ('.png' if name == 'blue' else '-' + name + '.png'))
        reported = variants.get(name)
        if not isinstance(reported, str) or Path(reported).resolve() != expected.resolve() or not expected.is_file() or expected.stat().st_size < 4096:
            raise RuntimeError('Missing rendered theme/layout: ' + name)
    print('PASS installed app opened through Launch Services and rendered its main window.', flush=True)
    return data


def verify_disk_image(dmg, output):
    with tempfile.TemporaryDirectory(prefix='screenshots-install-check-') as temporary:
        folder = Path(temporary)
        mounted = folder / 'mounted'
        mounted.mkdir()
        subprocess.run(['hdiutil', 'attach', '-readonly', '-nobrowse', '-mountpoint', str(mounted), str(dmg)], check=True)
        try:
            installed = folder / 'Installed Applications/Screenshots.app'
            installed.parent.mkdir()
            subprocess.run(['ditto', str(mounted / 'Screenshots.app'), str(installed)], check=True)
            return verify_launch(installed, output / 'startup-check.json')
        finally:
            subprocess.run(['hdiutil', 'detach', str(mounted)], check=True)
