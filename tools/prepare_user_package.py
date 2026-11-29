"""Keep a user-facing release limited to runtime files, licenses and one guide."""
import argparse
import hashlib
import json
from pathlib import Path


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('directory', type=Path)
    parser.add_argument('--version', required=True)
    args = parser.parse_args()
    project = Path(__file__).resolve().parent.parent
    destination = args.directory.resolve()
    if not destination.is_relative_to(project / 'artifacts'):
        raise ValueError('Release staging must stay inside the project artifacts directory')
    guide = (project / 'Docs/PACKAGE-README.md').read_text(encoding='utf-8').replace('{{VERSION}}', args.version)
    (destination / 'README.md').write_text(guide, encoding='utf-8')
    removed = []
    for name in ['Screenshots.pdb', 'НАЧНИТЕ ЗДЕСЬ.txt', 'START-HERE.txt', 'LEEME.txt', 'LISEZ-MOI.txt', 'LIES-MICH.txt']:
        path = destination / name
        if path.exists(): path.unlink(); removed.append(name)
    ocr = destination / 'ocr'
    for name in ['native-build.json', 'licenses/Tesseract-README.md', 'tessdata/osd.traineddata']:
        path = ocr / name
        if path.exists(): path.unlink(); removed.append('ocr/' + name)
    # The app uses PSM 3 / 6, neither of which requests orientation detection.
    notices = ocr / 'THIRD-PARTY-NOTICES.md'
    notices.write_text(notices.read_text(encoding='utf-8').replace('rus/eng/spa/fra/deu/osd', 'rus/eng/spa/fra/deu').replace('native-build.json records sources, hashes, toolchain and actual configure/build commands.', 'The separate OCR source archive records source hashes, toolchain and build commands.'), encoding='utf-8')
    manifest_path = ocr / 'components.json'
    manifest = json.loads(manifest_path.read_text(encoding='utf-8'))
    imports = {item['file']: item.get('imports', []) for item in manifest['files']}
    manifest['files'] = [{'file': path.relative_to(ocr).as_posix(), 'sha256': hashlib.sha256(path.read_bytes()).hexdigest(), 'bytes': path.stat().st_size,
                          'imports': imports.get(path.relative_to(ocr).as_posix(), [])}
                         for path in sorted(ocr.rglob('*')) if path.is_file() and path != manifest_path]
    manifest_path.write_text(json.dumps(manifest, indent=2), encoding='utf-8')
    report = destination / 'THIRD-PARTY-LICENSES.md'
    report.write_text(report.read_text(encoding='utf-8').replace(' и вспомогательная osd', '').replace(' и вспомогательная `osd`', '').replace('rus/eng/spa/fra/deu и вспомогательная osd', 'rus/eng/spa/fra/deu').replace('`ocr/native-build.json`', 'архив исходников OCR'), encoding='utf-8')
    allowed = {'Screenshots.exe', 'Screenshots.dll', 'Screenshots.deps.json', 'Screenshots.runtimeconfig.json', 'Screenshots.portable.json',
               'README.md', 'LICENSE', 'THIRD-PARTY-LICENSES.md', 'THIRD-PARTY-TERMS.txt', 'ocr', 'runtime'}
    unexpected = [p.name for p in destination.iterdir() if p.name not in allowed]
    if unexpected: raise ValueError('Unexpected user package files: ' + ', '.join(unexpected))
    print(json.dumps({'userPackage': str(destination), 'removed': removed}))


if __name__ == '__main__':
    main()
