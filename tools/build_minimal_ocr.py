"""Build the pinned PNG-only Windows x64 OCR from local source archives.

No downloads, package managers or machine-global libraries are used. The result
is staged in artifacts; this script never replaces the application's active OCR.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tarfile

SOURCES = {
    'zlib-1.3.1': ('zlib-1.3.1.tar.gz', '17e88863f3600672ab49182f217281b6fc4d3c762bde361935e436a95214d05c'),
    'libpng-1.6.44': ('libpng-1.6.44.tar.gz', '0ef5b633d0c65f780c4fced27ff832998e71478c13b45dfb6e94f23a82f64f7c'),
    'leptonica-1.85.0': ('leptonica-1.85.0.tar.gz', 'c01376bce0379d4ea4bc2ec5d5cbddaa49e2f06f88242619ab8c059e21adf233'),
    'tesseract-5.5.0': ('tesseract-5.5.0.tar.gz', 'f2fb34ca035b6d087a42875a35a7a5c4155fa9979c6132365b1e5a28ebc3fc11'),
}


def main():
    project = Path(__file__).resolve().parent.parent
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source-dir', type=Path, default=project / 'artifacts/ocr-source-inputs')
    parser.add_argument('--work-dir', type=Path, default=project / 'artifacts/ocr-minimal-0.11.1')
    parser.add_argument('--visual-studio', type=Path, default=Path(r'C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools'))
    args = parser.parse_args()
    work = args.work_dir.resolve()
    work.mkdir(parents=True, exist_ok=True)
    src, build, prefix = work / 'src', work / 'build', work / 'prefix'
    src.mkdir(exist_ok=True)
    archives = []
    for component, (filename, expected) in SOURCES.items():
        archive = args.source_dir / filename
        digest = hashlib.sha256(archive.read_bytes()).hexdigest()
        if digest != expected:
            raise ValueError(f'Unexpected source archive: {filename} ({digest})')
        if not (src / component / 'CMakeLists.txt').is_file():
            with tarfile.open(archive) as bundle:
                bundle.extractall(src, filter='data')
        archives.append({'component': component, 'archive': filename, 'sha256': digest, 'bytes': archive.stat().st_size})
    vs = args.visual_studio.resolve()
    cmake = vs / 'Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe'
    ninja = vs / 'Common7/IDE/CommonExtensions/Microsoft/CMake/Ninja/ninja.exe'
    vcvars = vs / 'VC/Auxiliary/Build/vcvars64.bat'
    for path in [cmake, ninja, vcvars]:
        if not path.is_file():
            raise FileNotFoundError(path)
    setup_command = f'"{os.environ.get("COMSPEC", "C:/Windows/System32/cmd.exe")}" /d /s /c ""{vcvars}" >nul && set"'
    setup_env = dict(os.environ, VSCMD_SKIP_SENDTELEMETRY='1', VSCMD_SKIP_LOGO='1')
    setup = subprocess.run(setup_command, capture_output=True, encoding='oem', env=setup_env, stdin=subprocess.DEVNULL, timeout=45)
    if setup.returncode:
        raise RuntimeError('MSVC environment setup failed: ' + setup.stderr[-1500:])
    env = dict(os.environ)
    for line in setup.stdout.splitlines():
        if '=' in line and not line.startswith('='):
            key, value = line.split('=', 1)
            env[key] = value
    env['CMAKE_BUILD_PARALLEL_LEVEL'] = str(min(8, os.cpu_count() or 1))
    # Don't inherit global package hints or compiler flag injections.
    for key in ['CMAKE_PREFIX_PATH', 'CMAKE_MODULE_PATH', 'CMAKE_TOOLCHAIN_FILE', 'CL', '_CL_', 'LINK', '_LINK_']:
        env.pop(key, None)
    commands = []

    def run(command, log):
        commands.append([str(arg) for arg in command])
        with log.open('a', encoding='utf-8') as output:
            output.write('\nCOMMAND ' + subprocess.list2cmdline([str(arg) for arg in command]) + '\n')
            output.flush()
            result = subprocess.run([str(arg) for arg in command], env=env, stdout=output, stderr=subprocess.STDOUT)
        if result.returncode:
            raise RuntimeError(f'Build failed ({result.returncode}); see {log}')

    def component(name, options, target=None):
        directory = build / name
        log = work / (name + '.log')
        print(f'Building {name}; log: {log}', flush=True)
        common = [f'-DCMAKE_MAKE_PROGRAM={ninja}', '-DCMAKE_BUILD_TYPE=Release', f'-DCMAKE_INSTALL_PREFIX={prefix}',
                  f'-DCMAKE_PREFIX_PATH={prefix}', '-DCMAKE_MSVC_RUNTIME_LIBRARY=MultiThreaded',
                  '-DCMAKE_C_FLAGS_DEBUG=/Od /Z7 /RTC1', '-DCMAKE_CXX_FLAGS_DEBUG=/Od /Z7 /RTC1',
                  '-DCMAKE_C_FLAGS_RELEASE=/O2 /Ob2 /DNDEBUG', '-DCMAKE_CXX_FLAGS_RELEASE=/O2 /Ob2 /DNDEBUG',
                  '-DCMAKE_POLICY_DEFAULT_CMP0091=NEW', '-DCMAKE_POLICY_VERSION_MINIMUM=3.10',
                  '-DBUILD_SHARED_LIBS=OFF', '-DCMAKE_FIND_USE_PACKAGE_REGISTRY=OFF',
                  '-DCMAKE_FIND_USE_SYSTEM_PACKAGE_REGISTRY=OFF']
        run([cmake, '-S', src / name, '-B', directory, '-G', 'Ninja', *common, *options], log)
        run([cmake, '--build', directory, '--parallel', env['CMAKE_BUILD_PARALLEL_LEVEL'], *(['--target', target] if target else [])], log)
        if target is None:
            run([cmake, '--install', directory], log)

    component('zlib-1.3.1', ['-DZLIB_BUILD_EXAMPLES=OFF'])
    zlib = prefix / 'lib/zlibstatic.lib'
    if not zlib.is_file():
        raise FileNotFoundError(zlib)
    dependency_options = [f'-DZLIB_LIBRARY={zlib}', f'-DZLIB_INCLUDE_DIR={prefix / "include"}']
    component('libpng-1.6.44', [*dependency_options, '-DPNG_SHARED=OFF', '-DPNG_STATIC=ON', '-DPNG_TESTS=OFF', '-DPNG_TOOLS=OFF', '-DPNG_EXECUTABLES=OFF'])
    png = prefix / 'lib/libpng16_static.lib'
    if not png.is_file():
        raise FileNotFoundError(png)
    component('leptonica-1.85.0', [*dependency_options, f'-DPNG_LIBRARY_RELEASE={png}', f'-DPNG_PNG_INCLUDE_DIR={prefix / "include"}',
              '-DSW_BUILD=OFF', '-DBUILD_PROG=OFF', '-DENABLE_ZLIB=ON', '-DENABLE_PNG=ON',
              *[f'-DENABLE_{codec}=OFF' for codec in ['GIF', 'JPEG', 'TIFF', 'WEBP', 'OPENJPEG']]])
    configs = list(prefix.rglob('LeptonicaConfig.cmake'))
    if len(configs) != 1:
        raise ValueError('Expected one local Leptonica config')
    component('tesseract-5.5.0', [f'-DLeptonica_DIR={configs[0].parent}', *dependency_options,
              '-DSW_BUILD=OFF', '-DOPENMP_BUILD=OFF', '-DENABLE_NATIVE=OFF', '-DWIN32_MT_BUILD=ON',
              '-DBUILD_TRAINING_TOOLS=OFF', '-DBUILD_TESTS=OFF', '-DGRAPHICS_DISABLED=ON',
              '-DDISABLE_TIFF=ON', '-DDISABLE_ARCHIVE=ON', '-DDISABLE_CURL=ON', '-DINSTALL_CONFIGS=OFF'], 'tesseract')
    binaries = list((build / 'tesseract-5.5.0').rglob('tesseract.exe'))
    if len(binaries) != 1:
        raise ValueError('Expected one built Tesseract CLI')
    stage = work / 'native'
    stage.mkdir(exist_ok=True)
    binary = stage / 'tesseract.exe'
    shutil.copy2(binaries[0], binary)
    result = subprocess.run([str(binary), '--version'], env=env, capture_output=True, encoding='utf-8', check=True)
    report = {'sources': archives, 'platform': 'win-x64', 'staticLibraries': ['Tesseract', 'Leptonica', 'libpng', 'zlib'],
              'compiler': env.get('VCToolsVersion', ''), 'windowsSdk': env.get('WindowsSDKVersion', ''),
              'cmake': subprocess.run([str(cmake), '--version'], capture_output=True, text=True, check=True).stdout.splitlines()[0],
              'msvcRuntime': 'MultiThreaded (static)', 'optionalCodecs': False, 'openmp': False, 'curl': False, 'libarchive': False,
              'commands': commands, 'versionOutput': result.stdout + result.stderr, 'binarySha256': hashlib.sha256(binary.read_bytes()).hexdigest()}
    (work / 'native-build.json').write_text(json.dumps(report, indent=2), encoding='utf-8')
    print(result.stdout + result.stderr, flush=True)
    print('Staged native binary: ' + str(binary), flush=True)


if __name__ == '__main__':
    main()
