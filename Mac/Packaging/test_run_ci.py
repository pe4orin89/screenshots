import hashlib
from pathlib import Path
import tempfile
import unittest
import urllib.request
import zipfile

import run_ci


class BuildDownloadTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.output = self.root / 'output'
        self.output.mkdir()
        self.archive = self.root / 'artifact.zip'

    def test_credentials_are_removed_on_download_redirect(self):
        request = urllib.request.Request('https://api.github.com/example')
        request.add_header('Authorization', 'Bearer not-a-real-token')
        request.add_unredirected_header('Authorization', 'Bearer not-a-real-token')
        redirected = run_ci.SafeRedirect().redirect_request(request, None, 302, 'Found', {}, 'https://example.com/download.zip')
        self.assertFalse(any(key.lower() == 'authorization' for key, value in redirected.header_items()))

    def test_non_https_redirect_rejected(self):
        request = urllib.request.Request('https://api.github.com/example')
        with self.assertRaisesRegex(RuntimeError, 'non-HTTPS'):
            run_ci.SafeRedirect().redirect_request(request, None, 302, 'Found', {}, 'http://example.com/download.zip')

    def test_artifact_checksums_verified(self):
        data = b'unit-test-placeholder-not-a-real-dmg'
        with zipfile.ZipFile(self.archive, 'w') as bundle:
            bundle.writestr('preview.dmg', data)
            bundle.writestr('SHA256SUMS.txt', hashlib.sha256(data).hexdigest() + '  preview.dmg\n')
        result = run_ci.extract_artifact(self.archive, self.output)
        self.assertEqual(result, self.output / 'preview.dmg')
        self.assertEqual(result.read_bytes(), data)

    def test_artifact_checksum_mismatch_rejected(self):
        with zipfile.ZipFile(self.archive, 'w') as bundle:
            bundle.writestr('preview.dmg', b'corrupt test data')
            bundle.writestr('SHA256SUMS.txt', '0' * 64 + '  preview.dmg\n')
        with self.assertRaisesRegex(ValueError, 'checksum mismatch'):
            run_ci.extract_artifact(self.archive, self.output)

    def test_artifact_cannot_escape_output_folder(self):
        with zipfile.ZipFile(self.archive, 'w') as bundle:
            bundle.writestr('../outside.txt', 'test data')
        with self.assertRaisesRegex(ValueError, 'Unsafe artifact filename'):
            run_ci.extract_artifact(self.archive, self.output)
        self.assertFalse((self.root / 'outside.txt').exists())

    def test_dmg_must_be_in_checksum_manifest(self):
        with zipfile.ZipFile(self.archive, 'w') as bundle:
            bundle.writestr('preview.dmg', b'unit-test-placeholder-not-a-real-dmg')
            bundle.writestr('SHA256SUMS.txt', '')
        with self.assertRaisesRegex(ValueError, 'no verified checksum'):
            run_ci.extract_artifact(self.archive, self.output)


if __name__ == '__main__':
    unittest.main()
