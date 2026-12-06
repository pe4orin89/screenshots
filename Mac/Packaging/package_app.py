"""Package an already-published arm64 app. Run on macOS; no installer privileges."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import platform
import plistlib
import shutil
import struct
import subprocess
import tempfile
import urllib.request
import urllib.error
import xml.etree.ElementTree as ET
import zipfile
from macos_bundle import APP_NAME, unregister_app
from verify_startup import verify_disk_image

VERSION = '0.13.0-preview.7'
LICENSE_NAMES = ('LICENSE', 'LICENSE.txt', 'LICENSE.md', 'licence.md', 'license.txt',
                 'license.md', 'COPYING', 'COPYING.txt', 'COPYING.md')
OTHER_PLATFORM_PACKAGES = {'avalonia.desktop', 'avalonia.win32', 'avalonia.x11',
                           'avalonia.freedesktop', 'tmds.dbus', 'tmds.dbus.protocol'}


def run(*args):
    subprocess.run([str(arg) for arg in args], check=True)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def vendored_license(root, name, destination, license_value):
    """Old expression-only NuGet packages may omit both a license file and a source commit."""
    folder = root / 'Mac/Packaging/licenses'
    manifest = folder / 'sources.json'
    if not manifest.is_file():
        return None
    entry = json.loads(manifest.read_text(encoding='utf-8')).get(name.lower())
    if entry is None:
        return None
    if license_value.strip() != entry['license']:
        raise ValueError('Vendored license does not match NuGet license metadata: ' + name)
    file = folder / entry['file']
    if not file.resolve().is_relative_to(folder.resolve()) or sha(file) != entry['sha256']:
        raise ValueError('Vendored license checksum mismatch: ' + name)
    output = destination / 'LICENSE-upstream.txt'
    shutil.copy2(file, output)
    return {'file': output.name, 'source': entry['source'], 'sha256': entry['sha256']}


def verify_macos_dependency_graph(assets):
    extra = [name for name in assets['libraries'] if name.split('/')[0].lower() in OTHER_PLATFORM_PACKAGES]
    if extra:
        raise ValueError('Unexpected Windows/Linux backend in the macOS dependency graph: ' + ', '.join(extra))


def verify_native_linkage(output, install_name=None):
    # otool -L starts with the inspected file's path. That header is not a dependency.
    dependencies = [line.strip().split(' (', 1)[0] for line in output.splitlines()[1:]
                    if line.strip() and not line.rstrip().endswith(':')]
    # For dylibs, -L also displays LC_ID_DYLIB (the image's own identifier).
    # It is not an LC_LOAD_DYLIB dependency. Read its value separately with -D.
    dependencies = [dependency for dependency in dependencies if dependency != install_name]
    for dependency in dependencies:
        if dependency.startswith('/') and not dependency.startswith(('/usr/lib/', '/System/Library/')):
            raise ValueError('Machine-local native dependency: ' + dependency)
    return dependencies


def repository_license_urls(repository):
    if not repository or not repository.get('url', '').startswith('https://github.com/') or not repository.get('commit'):
        return []
    repo = repository['url'].rstrip('/').removesuffix('.git').removeprefix('https://github.com/')
    return [f'https://raw.githubusercontent.com/{repo}/{repository["commit"]}/{filename}' for filename in LICENSE_NAMES]


def stage_ocr(root, ocr_build, macos, resources):
    # Contents/MacOS is reserved for code. Putting traineddata there makes
    # codesign treat the model files as unsigned nested code.
    data = resources / 'ocr'
    data.mkdir()
    shutil.copy2(ocr_build / 'native/tesseract', macos / 'tesseract')
    shutil.copy2(ocr_build / 'native-build.json', data / 'native-build.json')
    shutil.copytree(root / 'ocr/tessdata', data / 'tessdata')


def collect_licenses(root, target):
    """Retain actual package notices, including native Skia/HarfBuzz notices."""
    assets = json.loads((root / 'Mac/obj/project.assets.json').read_text())
    verify_macos_dependency_graph(assets)
    folders = [Path(p) for p in assets['packageFolders']]
    report = []
    for name, entry in assets['libraries'].items():
        if entry['type'] != 'package':
            continue
        package = next((folder / entry['path'] for folder in folders if (folder / entry['path']).is_dir()), None)
        if package is None:
            raise FileNotFoundError('Missing restored package: ' + name)
        destination = target / name.replace('/', '-')
        destination.mkdir(parents=True, exist_ok=True)
        found = []
        for file in package.rglob('*'):
            if file.is_file() and any(word in file.name.lower() for word in ['license', 'licence', 'notice', 'copying', 'copyright']) and file.suffix.lower() in ['', '.txt', '.md', '.html', '.rtf']:
                relative = file.relative_to(package)
                out = destination / relative
                out.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(file, out)
                found.append(str(relative))
        nuspecs = list(package.glob('*.nuspec'))
        license_value = ''
        license_type = ''
        repository = None
        if nuspecs:
            tree = ET.parse(nuspecs[0])
            for node in tree.getroot().iter():
                if node.tag.split('}')[-1] == 'license':
                    license_value = node.text or ''
                    license_type = node.get('type', '')
                if node.tag.split('}')[-1] == 'repository':
                    repository = node.attrib
            shutil.copy2(nuspecs[0], destination / nuspecs[0].name)
        if license_type == 'file':
            file = package / license_value
            if not file.resolve().is_relative_to(package.resolve()) or not file.is_file():
                raise ValueError('Invalid NuGet license file: ' + name)
            relative = file.relative_to(package)
            out = destination / relative
            out.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(file, out)
            if str(relative) not in found:
                found.append(str(relative))
        license_source = None
        if not found:
            license_source = vendored_license(root, name, destination, license_value)
            if license_source:
                found.append(license_source['file'])
        if not found:
            identifier = name.split('/')[0].lower()
            if identifier.startswith('avalonia'):
                urls = ['https://raw.githubusercontent.com/AvaloniaUI/Avalonia/11.3.10/licence.md']
            else:
                urls = repository_license_urls(repository)
            if not urls:
                raise ValueError('No distributable license text found for ' + name)
            last_error = None
            for url in urls:
                try:
                    with urllib.request.urlopen(url, timeout=30) as response:
                        data = response.read()
                    (destination / 'LICENSE-upstream.txt').write_bytes(data)
                    found.append('LICENSE-upstream.txt')
                    break
                except urllib.error.HTTPError as error:
                    last_error = error
            if not found:
                raise RuntimeError('Cannot obtain license text for ' + name) from last_error
        print('License collected: ' + name, flush=True)
        report.append({'package': name, 'license': license_value, 'notices': found,
                       **({'upstreamLicense': license_source} if license_source else {})})
    # Runtime packs are not necessarily listed under libraries in project.assets.json.
    for folder in folders:
        for package in folder.glob('microsoft.netcore.app.runtime.osx-arm64/*'):
            destination = target / ('dotnet-runtime-' + package.name)
            for file in package.iterdir():
                if file.is_file() and any(word in file.name.lower() for word in ['license', 'notice']):
                    destination.mkdir(exist_ok=True)
                    shutil.copy2(file, destination / file.name)
    (target / 'packages.json').write_text(json.dumps(report, indent=2) + '\n')
    if not any('skia' in str(p).lower() and 'notice' in p.name.lower() for p in target.rglob('*')):
        raise ValueError('Skia native third-party notices are missing; do not distribute this package.')


def main():
    root = Path(__file__).resolve().parents[2]
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--publish', type=Path, default=root / 'artifacts/macos-publish')
    parser.add_argument('--ocr', type=Path, default=root / 'artifacts/macos-ocr')
    parser.add_argument('--output', type=Path, default=root / 'artifacts/macos-package')
    parser.add_argument('--verify-inputs', action='store_true')
    parser.add_argument('--verify-licenses', action='store_true')
    parser.add_argument('--install', action='store_true', help='Update the app in /Applications after packaging and verification')
    args = parser.parse_args()
    manifest = json.loads((root / 'ocr/components.json').read_text())
    for entry in manifest['files']:
        if entry['file'].startswith('tessdata/') and sha(root / 'ocr' / entry['file']) != entry['sha256']:
            raise ValueError('OCR model checksum mismatch: ' + entry['file'])
    with (root / 'Mac/Packaging/Info.plist').open('rb') as f:
        info = plistlib.load(f)
    if info['LSArchitecturePriority'] != ['arm64'] or info['LSMinimumSystemVersion'] != '14.0':
        raise ValueError('Unexpected target platform')
    if args.verify_inputs:
        print('Five OCR models and Apple Silicon bundle metadata verified.')
        return
    if args.verify_licenses:
        target = root / 'artifacts/macos-license-check'
        target.mkdir(parents=True, exist_ok=True)
        collect_licenses(root, target)
        print('Restored package licenses verified.')
        return
    if platform.system() != 'Darwin' or platform.machine() != 'arm64':
        raise RuntimeError('Package this app on an Apple Silicon macOS runner.')
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix='screenshots-package-') as temporary:
        staging = Path(temporary)
        try:
            dmg = build_package(root, args.publish, args.ocr, output, staging)
        finally:
            unregister_app(staging / APP_NAME)
    if args.install:
        from install_app import install_disk_image
        install_disk_image(dmg)


def build_package(root, publish, ocr, output, staging):
    archive = output / f'Screenshots-{VERSION}-macOS-arm64.zip'
    dmg = output / f'Screenshots-{VERSION}-macOS-arm64.dmg'
    if archive.exists() or dmg.exists() or (output / 'startup-check.json').exists():
        raise FileExistsError(f'Use a fresh package directory: {output}')
    app = staging / APP_NAME
    macos, resources = app / 'Contents/MacOS', app / 'Contents/Resources'
    shutil.copytree(publish, macos, ignore=shutil.ignore_patterns('*.pdb', '*.xml', '*.exe', '*.lib'))
    resources.mkdir(parents=True)
    shutil.copy2(root / 'Mac/Packaging/Info.plist', app / 'Contents/Info.plist')
    (app / 'Contents/PkgInfo').write_bytes(b'APPL????')
    # A 256px PNG is the ic08 representation accepted by the ICNS container.
    icon = output / 'icon-256.png'
    run('sips', '-z', '256', '256', root / 'Assets/AppIcon.png', '--out', icon)
    png = icon.read_bytes()
    (resources / 'AppIcon.icns').write_bytes(b'icns' + struct.pack('>I', 16 + len(png)) + b'ic08' + struct.pack('>I', 8 + len(png)) + png)
    icon.unlink()
    stage_ocr(root, ocr, macos, resources)
    notices = resources / 'licenses'
    notices.mkdir()
    for file in (root / 'ocr/licenses').iterdir():
        if file.is_file() and not file.name.startswith('Microsoft-'):
            shutil.copy2(file, notices / file.name)
    collect_licenses(root, notices)
    shutil.copy2(root / 'LICENSE', resources / 'LICENSE.txt')
    shutil.copy2(root / 'Mac/README.md', resources / 'README.md')
    binaries = []
    linkage = {}
    for path in macos.rglob('*'):
        if not path.is_file():
            continue
        if path.suffix.lower() in ['.exe', '.pdb'] or path.name in ['data', 'WORKLOG.md', 'PLAN.md']:
            raise ValueError('Unexpected distribution file: ' + str(path))
        kind = subprocess.check_output(['file', '-b', str(path)], text=True)
        if 'Mach-O' not in kind:
            continue
        architectures = subprocess.check_output(['lipo', '-archs', path], text=True).strip().split()
        if 'arm64' not in architectures:
            raise ValueError('Missing arm64 code: ' + str(path))
        if len(architectures) > 1:
            thin = path.with_name(path.name + '.arm64-tmp')
            run('lipo', path, '-thin', 'arm64', '-output', thin)
            thin.replace(path)
        path.chmod(0o755)
        links = subprocess.check_output(['otool', '-L', path], text=True)
        install_name = None
        if path.suffix == '.dylib':
            identity = subprocess.check_output(['otool', '-D', path], text=True).splitlines()[1:]
            install_name = next((line.strip() for line in identity if line.strip()), None)
        verify_native_linkage(links, install_name)
        linkage[str(path.relative_to(app))] = links
        binaries.append(path)
    if not (macos / 'Screenshots').is_file() or not (macos / 'libScreenshotsMac.dylib').is_file():
        raise FileNotFoundError('The app host or native bridge is missing')
    if list(macos.rglob('*.dll')):
        raise ValueError('Managed assemblies must be bundled into the single-file apphost before macOS signing.')
    for path in binaries:
        if path != macos / 'Screenshots':
            run('codesign', '--force', '--sign', '-', path)
    # Signing the bundle signs its main executable. Do this only after all nested
    # native components are signed; signing the apphost path directly can select
    # the containing bundle and validate unfinished nested components too early.
    run('codesign', '--force', '--sign', '-', '--entitlements', root / 'Mac/Packaging/entitlements.plist', app)
    run('codesign', '--verify', '--deep', '--strict', '--verbose=2', app)
    run(macos / 'Screenshots', '--smoke-test')
    audit = {'version': VERSION, 'platform': 'osx-arm64', 'minimumMacOS': '14.0',
             'signing': 'ad-hoc; not Developer ID signed or notarized', 'nativeDependencies': linkage,
             'files': [{'path': str(p.relative_to(app)), 'sha256': sha(p), 'bytes': p.stat().st_size} for p in app.rglob('*') if p.is_file()]}
    shutil.copy2(root / 'Mac/README.md', output / 'README.md')
    run('ditto', '-c', '-k', '--sequesterRsrc', '--keepParent', app, archive)
    dmgroot = staging / 'disk-image'
    dmgroot.mkdir()
    shutil.copytree(app, dmgroot / app.name, symlinks=True)
    os.symlink('/Applications', dmgroot / 'Applications')
    try:
        run('hdiutil', 'create', '-volname', 'Screenshots Preview', '-srcfolder', dmgroot, '-ov', '-format', 'UDZO', dmg)
    finally:
        unregister_app(dmgroot / APP_NAME)
    audit['guiStartupCheck'] = verify_disk_image(dmg, output)
    (output / 'BUILD-AUDIT.json').write_text(json.dumps(audit, indent=2) + '\n')
    with (output / 'SHA256SUMS.txt').open('w') as f:
        for file in [archive, dmg]:
            f.write(sha(file) + '  ' + file.name + '\n')
    print('Packaged', archive, 'and', dmg)
    return dmg


if __name__ == '__main__':
    main()
