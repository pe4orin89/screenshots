"""Packaging regression checks use a temporary NuGet layout and make no network calls."""
import json
import io
from pathlib import Path
import shutil
import tempfile
import unittest
import urllib.error
from unittest.mock import patch

import package_app


class LicenseCollectionTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.packages = self.root / 'nuget'
        self.target = self.root / 'collected'
        self.target.mkdir()
        self.assets = self.root / 'Mac/obj/project.assets.json'
        self.assets.parent.mkdir(parents=True)
        source = Path(__file__).parent / 'licenses'
        shutil.copytree(source, self.root / 'Mac/Packaging/licenses')
        self.libraries = {}
        # This represents the native package notices which must also survive collection.
        native = self.package('SkiaSharp.NativeAssets.macOS/2.88.9')
        (native / 'LICENSE.txt').write_text('Native package license', encoding='utf-8')
        (native / 'THIRD-PARTY-NOTICES.txt').write_text('Native dependency notices', encoding='utf-8')

    def package(self, name, license_xml='<license type="expression">MIT</license>', repository_xml=None):
        path = self.packages / name.lower()
        path.mkdir(parents=True)
        (path / 'package.nuspec').write_text(
            '<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">'
            '<metadata>' + license_xml +
            (repository_xml or '<repository type="git" url="https://github.com/kekekeks/MicroCom"/>') +
            '</metadata></package>', encoding='utf-8')
        self.libraries[name] = {'type': 'package', 'path': name.lower()}
        return path

    def collect(self, fetch=None):
        self.assets.write_text(json.dumps({'packageFolders': {str(self.packages): {}}, 'libraries': self.libraries}), encoding='utf-8')
        with patch.object(package_app.urllib.request, 'urlopen', side_effect=fetch or AssertionError('Unexpected network access')):
            package_app.collect_licenses(self.root, self.target)
        return json.loads((self.target / 'packages.json').read_text(encoding='utf-8'))

    def test_microcom_expression_only_package_without_source_commit(self):
        self.package('MicroCom.Runtime/0.11.0')
        report = self.collect()
        record = next(item for item in report if item['package'] == 'MicroCom.Runtime/0.11.0')
        license_file = self.target / 'MicroCom.Runtime-0.11.0/LICENSE-upstream.txt'
        self.assertIn('Copyright (c) 2021 Nikita Tsukanov', license_file.read_text(encoding='utf-8'))
        self.assertEqual(package_app.sha(license_file), record['upstreamLicense']['sha256'])
        self.assertIn('kekekeks/MicroCom', record['upstreamLicense']['source'])

    def test_native_notices_preserved(self):
        self.collect()
        text = (self.target / 'SkiaSharp.NativeAssets.macOS-2.88.9/THIRD-PARTY-NOTICES.txt').read_text()
        self.assertEqual(text, 'Native dependency notices')

    def test_tampered_vendored_license_rejected(self):
        self.package('MicroCom.Runtime/0.11.0')
        path = self.root / 'Mac/Packaging/licenses/MicroCom.Runtime-0.11.0-MIT.txt'
        path.write_text('Truncated license', encoding='utf-8')
        with self.assertRaisesRegex(ValueError, 'checksum mismatch'):
            self.collect()

    def test_changed_package_license_rejected(self):
        self.package('MicroCom.Runtime/0.11.0', '<license type="expression">Apache-2.0</license>')
        with self.assertRaisesRegex(ValueError, 'does not match'):
            self.collect()

    def test_unknown_package_is_not_given_an_assumed_license(self):
        self.package('Unknown.Package/1.0.0', '<license type="expression">MIT</license>')
        with self.assertRaisesRegex(ValueError, 'No distributable license text'):
            self.collect()

    def test_declared_license_file_with_nonstandard_name(self):
        package = self.package('Example.Package/1.0.0', '<license type="file">legal/terms.dat</license>')
        (package / 'legal').mkdir()
        (package / 'legal/terms.dat').write_text('Actual packaged license', encoding='utf-8')
        self.collect()
        self.assertEqual((self.target / 'Example.Package-1.0.0/legal/terms.dat').read_text(), 'Actual packaged license')

    def test_license_file_cannot_escape_package(self):
        self.package('Example.Package/1.0.0', '<license type="file">../../outside.dat</license>')
        with self.assertRaisesRegex(ValueError, 'Invalid NuGet license file'):
            self.collect()

    def test_native_notices_are_still_required(self):
        (self.packages / 'skiasharp.nativeassets.macos/2.88.9/THIRD-PARTY-NOTICES.txt').unlink()
        with self.assertRaisesRegex(ValueError, 'Skia native third-party notices'):
            self.collect()

    def test_copying_filename_at_pinned_repository_commit(self):
        self.package('Example.Package/1.0.0', repository_xml='<repository type="git" url="https://github.com/tmds/Tmds.DBus.git/" commit="1234abcd"/>')
        requested = []
        def fetch(url, timeout):
            requested.append(url)
            if url == 'https://raw.githubusercontent.com/tmds/Tmds.DBus/1234abcd/COPYING':
                return io.BytesIO(b'Actual upstream COPYING license')
            raise urllib.error.HTTPError(url, 404, 'Not Found', {}, None)
        self.collect(fetch)
        self.assertEqual((self.target / 'Example.Package-1.0.0/LICENSE-upstream.txt').read_text(), 'Actual upstream COPYING license')
        self.assertTrue(requested)
        self.assertTrue(all('/1234abcd/' in url and '.git/' not in url for url in requested))

    def test_linux_backend_dependency_rejected_for_mac(self):
        self.package('Tmds.DBus.Protocol/0.21.2')
        with self.assertRaisesRegex(ValueError, 'Unexpected Windows/Linux backend'):
            self.collect()


class NativeLinkageTests(unittest.TestCase):
    def test_library_own_install_name_is_not_a_dependency(self):
        output = ('/Users/runner/work/screenshots/libAvaloniaNative.dylib:\n'
                  '\t/usr/local/lib/libAvalonia.Native.OSX.dylib (compatibility version 0.0.0)\n'
                  '\t/System/Library/Frameworks/Cocoa.framework/Versions/A/Cocoa (compatibility version 1.0.0)\n')
        dependencies = package_app.verify_native_linkage(output, '/usr/local/lib/libAvalonia.Native.OSX.dylib')
        self.assertEqual(len(dependencies), 1)
        with self.assertRaisesRegex(ValueError, 'Machine-local native dependency'):
            package_app.verify_native_linkage(output, '@rpath/a-different-library.dylib')

    def test_inspected_file_header_is_not_an_external_dependency(self):
        output = ('/Users/runner/work/screenshots/Screenshots.app/Contents/MacOS/libScreenshotsMac.dylib:\n'
                  '\t@rpath/libScreenshotsMac.dylib (compatibility version 0.0.0, current version 0.0.0)\n'
                  '\t/System/Library/Frameworks/Cocoa.framework/Versions/A/Cocoa (compatibility version 1.0.0)\n'
                  '\t/usr/lib/libSystem.B.dylib (compatibility version 1.0.0)\n')
        dependencies = package_app.verify_native_linkage(output)
        self.assertEqual(len(dependencies), 3)
        self.assertFalse(any('/Users/runner/' in p for p in dependencies))

    def test_build_machine_library_still_rejected(self):
        for path in ['/Users/runner/custom/lib.dylib', '/opt/homebrew/lib/libpng.dylib', '/usr/local/lib/libz.dylib']:
            with self.subTest(path=path), self.assertRaisesRegex(ValueError, 'Machine-local native dependency'):
                package_app.verify_native_linkage('/bundle/file:\n\t' + path + ' (compatibility version 1.0.0)\n')


class BundleLayoutTests(unittest.TestCase):
    def test_ocr_models_are_resources_and_engine_is_code(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            data = root / 'ocr/tessdata'
            data.mkdir(parents=True)
            (data / 'eng.traineddata').write_bytes(b'unit-test-model')
            build = root / 'build'
            (build / 'native').mkdir(parents=True)
            (build / 'native/tesseract').write_bytes(b'unit-test-engine')
            (build / 'native-build.json').write_text('{}')
            macos, resources = root / 'app/Contents/MacOS', root / 'app/Contents/Resources'
            macos.mkdir(parents=True)
            resources.mkdir()
            package_app.stage_ocr(root, build, macos, resources)
            self.assertEqual((macos / 'tesseract').read_bytes(), b'unit-test-engine')
            self.assertEqual((resources / 'ocr/tessdata/eng.traineddata').read_bytes(), b'unit-test-model')
            self.assertTrue((resources / 'ocr/native-build.json').is_file())
            self.assertFalse(list(macos.rglob('*.traineddata')))
            self.assertFalse(list(macos.rglob('*.json')))


if __name__ == '__main__':
    unittest.main()
