"""Build the pinned PNG-only OCR engine for macOS arm64, without Homebrew libraries."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import platform
import shutil
import subprocess
import tarfile
import urllib.request
import zipfile

SOURCES = {
    'zlib-1.3.1': '17e88863f3600672ab49182f217281b6fc4d3c762bde361935e436a95214d05c',
    'libpng-1.6.44': '0ef5b633d0c65f780c4fced27ff832998e71478c13b45dfb6e94f23a82f64f7c',
    'leptonica-1.85.0': 'c01376bce0379d4ea4bc2ec5d5cbddaa49e2f06f88242619ab8c059e21adf233',
    'tesseract-5.5.0': 'f2fb34ca035b6d087a42875a35a7a5c4155fa9979c6132365b1e5a28ebc3fc11',
}
COMPANION_HASH = '12f7f72502b3c6fa6926b64fbe789900baa66c6915afc52bfaa74cbbf4389ce7'
COMPANION_URL = 'https://github.com/pe4orin89/screenshots/releases/download/v0.12.3/Screenshots-0.11.1-OCR-Sources.zip'


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    root = Path(__file__).resolve().parents[2]
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source-dir', type=Path)
    parser.add_argument('--work-dir', type=Path, default=root / 'artifacts/macos-ocr')
    parser.add_argument('--verify-only', action='store_true')
    args = parser.parse_args()
    work = args.work_dir.resolve()
    work.mkdir(parents=True, exist_ok=True)
    sources = args.source_dir
    if sources is None:
        companion = work / 'ocr-sources.zip'
        if not companion.exists():
            request = urllib.request.Request(COMPANION_URL, headers={'User-Agent': 'Screenshots-macOS-build'})
            with urllib.request.urlopen(request, timeout=90) as response, companion.open('wb') as output:
                shutil.copyfileobj(response, output)
        if digest(companion) != COMPANION_HASH:
            raise ValueError('OCR source companion checksum mismatch')
        sources = work / 'archives'
        sources.mkdir(exist_ok=True)
        with zipfile.ZipFile(companion) as bundle:
            for name in SOURCES:
                matches = [entry for entry in bundle.infolist() if entry.filename.endswith('/' + name + '.tar.gz') or entry.filename == name + '.tar.gz']
                if len(matches) != 1:
                    raise ValueError('Missing or ambiguous source archive: ' + name)
                (sources / (name + '.tar.gz')).write_bytes(bundle.read(matches[0]))
    for name, checksum in SOURCES.items():
        if digest(sources / (name + '.tar.gz')) != checksum:
            raise ValueError('Source checksum mismatch: ' + name)
    print('Four pinned source archives verified.', flush=True)
    if args.verify_only:
        return
    if platform.system() != 'Darwin' or platform.machine() != 'arm64':
        raise RuntimeError('Build this engine on an Apple Silicon macOS runner.')
    src, build, prefix = work / 'src', work / 'build', work / 'prefix'
    src.mkdir(exist_ok=True)
    for name in SOURCES:
        if not (src / name / 'CMakeLists.txt').exists():
            with tarfile.open(sources / (name + '.tar.gz')) as archive:
                archive.extractall(src, filter='data')
    env = dict(os.environ, MACOSX_DEPLOYMENT_TARGET='14.0', CMAKE_BUILD_PARALLEL_LEVEL='3', PKG_CONFIG_PATH='', PKG_CONFIG_LIBDIR='')
    for key in ['CMAKE_PREFIX_PATH', 'CMAKE_MODULE_PATH', 'CMAKE_TOOLCHAIN_FILE', 'CFLAGS', 'CXXFLAGS', 'LDFLAGS']:
        env.pop(key, None)
    commands = []

    def run(command):
        command = [str(s) for s in command]
        commands.append(command)
        subprocess.run(command, env=env, check=True)

    def component(name, options, target=None):
        common = [f'-DCMAKE_INSTALL_PREFIX={prefix}', f'-DCMAKE_PREFIX_PATH={prefix}',
                  '-DCMAKE_BUILD_TYPE=Release', '-DCMAKE_OSX_ARCHITECTURES=arm64', '-DCMAKE_OSX_DEPLOYMENT_TARGET=14.0',
                  '-DCMAKE_POLICY_VERSION_MINIMUM=3.10', '-DBUILD_SHARED_LIBS=OFF',
                  '-DCMAKE_FIND_USE_PACKAGE_REGISTRY=OFF', '-DCMAKE_FIND_USE_SYSTEM_PACKAGE_REGISTRY=OFF',
                  '-DCMAKE_DISABLE_FIND_PACKAGE_PkgConfig=ON', '-DCMAKE_IGNORE_PREFIX_PATH=/opt/homebrew;/usr/local']
        directory = build / name
        run(['cmake', '-S', src / name, '-B', directory, *common, *options])
        run(['cmake', '--build', directory, '--parallel', '3', *(['--target', target] if target else [])])
        if target is None:
            run(['cmake', '--install', directory])

    component('zlib-1.3.1', ['-DZLIB_BUILD_EXAMPLES=OFF'])
    zlib = prefix / 'lib/libz.a'
    dependencies = [f'-DZLIB_LIBRARY={zlib}', f'-DZLIB_INCLUDE_DIR={prefix / "include"}']
    if not zlib.is_file():
        raise FileNotFoundError(zlib)
    component('libpng-1.6.44', [*dependencies, '-DPNG_SHARED=OFF', '-DPNG_STATIC=ON', '-DPNG_TESTS=OFF', '-DPNG_TOOLS=OFF', '-DPNG_EXECUTABLES=OFF'])
    png = prefix / 'lib/libpng16.a'
    if not png.is_file():
        raise FileNotFoundError(png)
    component('leptonica-1.85.0', [*dependencies, f'-DPNG_LIBRARY_RELEASE={png}', f'-DPNG_PNG_INCLUDE_DIR={prefix / "include"}',
              '-DSW_BUILD=OFF', '-DBUILD_PROG=OFF', '-DENABLE_ZLIB=ON', '-DENABLE_PNG=ON',
              *[f'-DENABLE_{codec}=OFF' for codec in ['GIF', 'JPEG', 'TIFF', 'WEBP', 'OPENJPEG']]])
    configs = list(prefix.rglob('LeptonicaConfig.cmake'))
    if len(configs) != 1:
        raise ValueError('Expected exactly one local Leptonica CMake config')
    component('tesseract-5.5.0', [*dependencies, f'-DPNG_LIBRARY_RELEASE={png}', f'-DPNG_PNG_INCLUDE_DIR={prefix / "include"}', f'-DLeptonica_DIR={configs[0].parent}', '-DSW_BUILD=OFF',
              '-DOPENMP_BUILD=OFF', '-DENABLE_NATIVE=OFF', '-DBUILD_TRAINING_TOOLS=OFF', '-DBUILD_TESTS=OFF',
              '-DGRAPHICS_DISABLED=ON', '-DDISABLE_TIFF=ON', '-DDISABLE_ARCHIVE=ON', '-DDISABLE_CURL=ON', '-DINSTALL_CONFIGS=OFF'], 'tesseract')
    binary = build / 'tesseract-5.5.0/bin/tesseract'
    if not binary.is_file():
        matches = [p for p in (build / 'tesseract-5.5.0').rglob('tesseract') if p.is_file()]
        if len(matches) != 1:
            raise FileNotFoundError('Expected one Tesseract executable')
        binary = matches[0]
    stage = work / 'native'
    stage.mkdir(exist_ok=True)
    output = stage / 'tesseract'
    shutil.copy2(binary, output)
    output.chmod(0o755)
    description = subprocess.check_output(['file', output], text=True)
    if 'arm64' not in description or 'x86_64' in description:
        raise ValueError('OCR executable must contain only arm64')
    linkage = subprocess.check_output(['otool', '-L', output], text=True)
    for line in linkage.splitlines()[1:]:
        dependency = line.strip().split(' (', 1)[0]
        if not dependency.startswith(('/usr/lib/', '/System/Library/')):
            raise ValueError('OCR depends on an unbundled library: ' + dependency)
    version = subprocess.check_output([output, '--version'], text=True, stderr=subprocess.STDOUT)
    report = {'platform': 'osx-arm64', 'minimumMacOS': '14.0', 'sourceCompanion': COMPANION_URL,
              'sourceCompanionSha256': COMPANION_HASH, 'sourceArchives': SOURCES,
              'staticLibraries': ['Tesseract', 'Leptonica', 'libpng', 'zlib'], 'optionalCodecs': False,
              'openmp': False, 'curl': False, 'libarchive': False, 'commands': commands,
              'binarySha256': digest(output), 'linkage': linkage, 'version': version}
    (work / 'native-build.json').write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
    print(version)


if __name__ == '__main__':
    main()
