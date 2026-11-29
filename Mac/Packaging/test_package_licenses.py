"""Packaging regression checks use a temporary NuGet layout and make no network calls."""
import json
from pathlib import Path
import shutil
import tempfile
import unittest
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

    def package(self, name, license_xml='<license type="expression">MIT</license>'):
        path = self.packages / name.lower()
        path.mkdir(parents=True)
        (path / 'package.nuspec').write_text(
            '<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">'
            '<metadata>' + license_xml +
            '<repository type="git" url="https://github.com/kekekeks/MicroCom"/>'
            '</metadata></package>', encoding='utf-8')
        self.libraries[name] = {'type': 'package', 'path': name.lower()}
        return path

    def collect(self):
        self.assets.write_text(json.dumps({'packageFolders': {str(self.packages): {}}, 'libraries': self.libraries}), encoding='utf-8')
        with patch.object(package_app.urllib.request, 'urlopen', side_effect=AssertionError('Unexpected network access')):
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


if __name__ == '__main__':
    unittest.main()
