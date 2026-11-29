"""Stage the installed Windows x64 Tesseract CLI and its complete native import closure."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import struct
import subprocess


def pe_imports(path):
    data = path.read_bytes()
    pe = struct.unpack_from('<I', data, 0x3c)[0]
    machine, count = struct.unpack_from('<HH', data, pe + 4)
    if machine != 0x8664:
        raise ValueError(f'{path.name} is not Windows x64')
    optional_size = struct.unpack_from('<H', data, pe + 20)[0]
    optional = pe + 24
    magic = struct.unpack_from('<H', data, optional)[0]
    directories = optional + (112 if magic == 0x20b else 96)
    image_base = struct.unpack_from('<Q' if magic == 0x20b else '<I', data, optional + (24 if magic == 0x20b else 28))[0]
    sections = []
    for i in range(count):
        size, address, raw_size, raw_pointer = struct.unpack_from('<IIII', data, optional + optional_size + i * 40 + 8)
        sections.append((address, max(size, raw_size), raw_pointer))

    def offset(rva):
        for address, size, raw_pointer in sections:
            if address <= rva < address + size:
                return raw_pointer + rva - address
        raise ValueError(f'Invalid RVA in {path.name}: {rva}')

    names = []
    for index, step, name_position in ((1, 20, 12), (13, 32, 4)):
        rva, _ = struct.unpack_from('<II', data, directories + index * 8)
        if not rva:
            continue
        position = offset(rva)
        while any(data[position:position + step]):
            name_rva = struct.unpack_from('<I', data, position + name_position)[0]
            if index == 13 and not struct.unpack_from('<I', data, position)[0] & 1:
                name_rva -= image_base
            start = offset(name_rva)
            names.append(data[start:data.index(b'\0', start)].decode('ascii'))
            position += step
    return names


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--source', default=r'C:\Program Files\Tesseract-OCR')
    parser.add_argument("--allow-legacy-package", action="store_true", help="Explicitly permit staging the old third-party DLL chain")
    args = parser.parse_args()
    if not args.allow_legacy_package:
        raise RuntimeError("Legacy package staging is disabled. Use tools/build_minimal_ocr.py for the current PNG-only OCR.")
    project = Path(__file__).resolve().parent.parent
    destination = (project / 'ocr').resolve()
    if not destination.is_relative_to(project):
        raise ValueError('OCR output must remain inside the project')
    source = Path(args.source).resolve()
    available = {p.name.lower(): p for p in source.iterdir() if p.is_file()}
    pending = ['tesseract.exe']
    files = {}
    native_imports = {}
    system = set()
    while pending:
        name = pending.pop().lower()
        if name in files:
            continue
        path = available.get(name)
        if path is None:
            if not (Path(os.environ['SystemRoot']) / 'System32' / name).is_file():
                raise FileNotFoundError(f'Unresolved native dependency: {name}')
            system.add(name)
            continue
        imports = pe_imports(path)
        files[name] = path
        native_imports[name] = imports
        pending.extend(imports)
    destination.mkdir(exist_ok=True)
    for path in files.values():
        shutil.copy2(path, destination / path.name)
    data = destination / 'tessdata'
    data.mkdir(exist_ok=True)
    for name in ('eng.traineddata', 'rus.traineddata', 'spa.traineddata', 'fra.traineddata', 'deu.traineddata', 'osd.traineddata'):
        shutil.copy2(source / 'tessdata' / name, data / name)
    licenses = destination / 'licenses'
    licenses.mkdir(exist_ok=True)
    for source_name, target_name in (('LICENSE', 'Tesseract-Apache-2.0.txt'), ('AUTHORS', 'Tesseract-AUTHORS.txt'), ('README.md', 'Tesseract-README.md')):
        shutil.copy2(source / 'doc' / source_name, licenses / target_name)
    result = subprocess.run([str(source / 'tesseract.exe'), '--version'], capture_output=True, text=True, check=True, creationflags=subprocess.CREATE_NO_WINDOW)
    version = (result.stdout + result.stderr).splitlines()[0]
    manifest = {
        'engine': version, 'platform': 'win-x64', 'languages': ['rus', 'eng', 'spa', 'fra', 'deu'],
        'source': 'https://github.com/UB-Mannheim/tesseract/wiki',
        'language_source': 'https://github.com/tesseract-ocr/tessdata_fast',
        'system_imports': sorted(system),
        'files': [{'file': p.relative_to(destination).as_posix(), 'sha256': hashlib.sha256(p.read_bytes()).hexdigest(), 'bytes': p.stat().st_size, 'imports': native_imports.get(p.name.lower(), [])}
                  for p in sorted(destination.rglob('*')) if p.is_file() and p.name != 'components.json']
    }
    (destination / 'components.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding='utf-8')
    print(json.dumps({'engine': version, 'native_files': len(files), 'languages': manifest['languages'], 'total_bytes': sum(f['bytes'] for f in manifest['files'])}))


if __name__ == '__main__':
    main()
