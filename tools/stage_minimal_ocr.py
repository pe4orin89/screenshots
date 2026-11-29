"""Stage the audited OCR, unchanged licenses/models, and its source companion."""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import shutil
import zipfile


def main():
    project = Path(__file__).resolve().parent.parent
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--work', type=Path, default=project / 'artifacts/ocr-minimal-0.11.1')
    parser.add_argument('--visual-studio', type=Path, default=Path(r'C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools'))
    parser.add_argument('--vendor-notices', type=Path, help='Installed Microsoft ThirdPartyNotices.txt, if stored in a different locale/path')
    args = parser.parse_args()
    work = args.work.resolve()
    stage = work / 'ocr-ready'
    if stage.exists():
        raise FileExistsError('Staging output already exists; inspect it before making another stage')
    stage.mkdir()
    spec = importlib.util.spec_from_file_location('native_imports', project / 'tools/prepare_ocr.py')
    imports = importlib.util.module_from_spec(spec); spec.loader.exec_module(imports)
    binary = work / 'native/tesseract.exe'
    native = imports.pe_imports(binary)
    if set(name.lower() for name in native) != {'kernel32.dll'}:
        raise ValueError('Unexpected native dependency: ' + str(native))
    shutil.copy2(binary, stage / 'tesseract.exe')
    models = stage / 'tessdata'; models.mkdir()
    for name in ['rus', 'eng', 'spa', 'fra', 'deu']:
        shutil.copy2(project / 'ocr/tessdata' / (name + '.traineddata'), models)
    licenses = stage / 'licenses'; licenses.mkdir()
    for component, files in {
        'tesseract-5.5.0': {'LICENSE': 'Tesseract-Apache-2.0.txt', 'AUTHORS': 'Tesseract-AUTHORS.txt', 'README.md': 'Tesseract-README.md'},
        'leptonica-1.85.0': {'leptonica-license.txt': 'Leptonica-BSD-2-Clause.txt'},
        'libpng-1.6.44': {'LICENSE': 'libpng-LICENSE.txt', 'AUTHORS': 'libpng-AUTHORS.txt'},
        'zlib-1.3.1': {'LICENSE': 'zlib-LICENSE.txt'},
    }.items():
        for source, destination in files.items():
            shutil.copy2(work / 'src' / component / source, licenses / destination)
    # The installed compiler headers identify the STL as Apache-2.0 WITH LLVM-exception.
    # Preserve the matching full generic license text from the installed tool notices.
    vs = args.visual_studio
    vendor_notices = args.vendor_notices or vs / 'Licenses/BuildTools/1049/ThirdPartyNotices.txt'
    text = vendor_notices.read_text(encoding='utf-8-sig')
    start = text.index('The LLVM Project is under the Apache License v2.0 with LLVM Exceptions:')
    end = text.index('Software from third parties included in the LLVM Project:', start)
    (licenses / 'Microsoft-STL-Apache-LLVM.txt').write_text('Microsoft STL\nCopyright (c) Microsoft Corporation.\nSPDX-License-Identifier: Apache-2.0 WITH LLVM-exception\n\n' + text[start:end], encoding='utf-8')
    (licenses / 'Microsoft-C-Runtime-NOTICE.txt').write_text(
        'Microsoft Visual C++ Runtime\nCopyright (c) Microsoft Corporation. All rights reserved.\n\n'
        'The executable includes the unmodified release static MSVC runtime. It is not licensed under the editor MIT license.\n'
        'Microsoft runtime terms: https://aka.ms/VCRedistLicense\n'
        'This is the exact license link provided by the installed Microsoft VC 14.51.36231 redistributable.\n'
        'Build tool terms: https://visualstudio.microsoft.com/license-terms/\n'
        'Microsoft static deployment guidance: https://learn.microsoft.com/cpp/windows/deployment-in-visual-cpp#static-linking\n'
        'No compiler, debug runtime, redistributable installer or other Visual Studio tools are shipped.\n', encoding='utf-8')
    report = json.loads((work / 'native-build.json').read_text(encoding='utf-8'))
    shutil.copy2(work / 'native-build.json', stage / 'native-build.json')
    source_zip = project / 'dist/Screenshots-0.11.1-OCR-Sources.zip'
    if source_zip.exists(): raise FileExistsError(source_zip)
    source_zip.parent.mkdir(exist_ok=True)
    with zipfile.ZipFile(source_zip, 'w', zipfile.ZIP_DEFLATED, compresslevel=7) as bundle:
        for item in report['sources']:
            bundle.write(project / 'artifacts/ocr-source-inputs' / item['archive'], 'source-archives/' + item['archive'])
        bundle.write(work / 'native-build.json', 'native-build.json')
        bundle.write(project / 'tools/build_minimal_ocr.py', 'tools/build_minimal_ocr.py')
        for path in licenses.iterdir(): bundle.write(path, 'licenses/' + path.name)
        bundle.writestr('BUILD.txt', 'Screenshots OCR source companion\n\nPlace source-archives/*.tar.gz in artifacts/ocr-source-inputs of the editor project.\nRun: python tools/build_minimal_ocr.py\nRequires Windows x64, Python 3.12+, MSVC C++ Build Tools, Windows SDK and CMake/Ninja.\nAn alternate compiler installation can be supplied with --visual-studio PATH.\nNo downloads are performed. Source archive hashes are pinned in the script.\nOnly the resulting tesseract.exe is used; intermediate DLLs are not shipped.\nAll source archives are unmodified. Licenses of upstream source/build files remain applicable.\nCompiler/runtime software is obtained separately from Microsoft, not included as source here.\n')
    source_hash = hashlib.sha256(source_zip.read_bytes()).hexdigest()
    (stage / 'THIRD-PARTY-NOTICES.md').write_text(
        '# Screenshots bundled OCR\n\n'
        'Locally built Tesseract 5.5.0 + Leptonica 1.85.0 + libpng 1.6.44 + zlib 1.3.1.\n'
        'These libraries are linked statically into tesseract.exe. Its only PE import is Windows KERNEL32.dll.\n'
        'Optional TIFF/JBIG, GIF/JPEG/WebP/OpenJPEG, curl, libarchive and OpenMP support are disabled.\n'
        'No native DLLs from the previous UB Mannheim package are included.\n\n'
        'Tesseract and the rus/eng/spa/fra/deu language models: Apache-2.0.\n'
        'Leptonica: BSD-2-Clause. libpng: PNG Reference Library License. zlib: zlib license.\n'
        'Microsoft STL: Apache-2.0 WITH LLVM-exception; release MSVC CRT: separate Microsoft terms.\n'
        'Full upstream licenses, authors and Microsoft runtime references are in licenses/.\n'
        'native-build.json records sources, hashes, toolchain and actual configure/build commands.\n\n'
        'Source companion: Screenshots-0.11.1-OCR-Sources.zip\nSHA-256: ' + source_hash + '\n\n'
        'Language data upstream: https://github.com/tesseract-ocr/tessdata_fast\n'
        'The MIT license of the editor does not replace any of these third-party conditions.\n', encoding='utf-8')
    manifest = {'engine': 'tesseract 5.5.0', 'platform': 'win-x64', 'languages': ['rus', 'eng', 'spa', 'fra', 'deu'],
                'buildType': 'static-png-only-msvc', 'staticComponents': ['Tesseract', 'Leptonica', 'libpng', 'zlib'],
                'sourceCompanion': source_zip.name, 'sourceCompanionSha256': source_hash,
                'language_source': 'https://github.com/tesseract-ocr/tessdata_fast', 'system_imports': native,
                'licenseInputs': {'compilerNoticesSha256': hashlib.sha256(vendor_notices.read_bytes()).hexdigest()},
                'files': [{'file': p.relative_to(stage).as_posix(), 'sha256': hashlib.sha256(p.read_bytes()).hexdigest(), 'bytes': p.stat().st_size,
                           'imports': native if p.name == 'tesseract.exe' else []}
                          for p in sorted(stage.rglob('*')) if p.is_file()]}
    (stage / 'components.json').write_text(json.dumps(manifest, indent=2), encoding='utf-8')
    print(json.dumps({'stage': str(stage), 'sourceZip': str(source_zip), 'nativeFiles': 1, 'imports': native, 'sourcesSha256': source_hash}))


if __name__ == '__main__':
    main()
