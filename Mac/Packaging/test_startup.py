"""Reject successful launch-tool exit codes unless the editor really opens."""
import json
from pathlib import Path
import plistlib
import subprocess
import tempfile
import unittest
from unittest.mock import patch

import verify_startup
from macos_bundle import APP_NAME, LSREGISTER


class StartupTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.root = Path(self.temporary.name)
        self.app = self.root / 'Installed Applications/Screenshots.app'
        (self.app / 'Contents/MacOS').mkdir(parents=True)
        (self.app / 'Contents/MacOS/Screenshots').write_bytes(b'fake-host')
        (self.app / 'Contents/Info.plist').write_bytes(plistlib.dumps({'CFBundleExecutable': 'Screenshots'}))
        self.report = self.root / 'checks/startup.json'
        self.access = patch.object(verify_startup.os, 'access', return_value=True)
        self.access.start()
        self.addCleanup(self.access.stop)

    def launch(self, status=None, error=None, returncode=0, image=True):
        def run(command, **kwargs):
            if command[0] == '/usr/bin/open':
                self.assertEqual(command[1:5], ['-W', '-n', '-a', str(self.app.resolve())])
                self.assertEqual(kwargs['cwd'], '/')
                self.assertEqual(kwargs['timeout'], verify_startup.LAUNCH_TIMEOUT_SECONDS)
                if status:
                    images = {name: str(self.report) + ('.png' if name == 'blue' else '-' + name + '.png') for name in ['blue', 'graphite', 'light', 'compact']}
                    self.report.write_text(json.dumps({'status': status, 'error': error, 'width': 1320, 'height': 860, 'images': images}))
                    if image:
                        for path in images.values():
                            Path(path).write_bytes(b'fake-render' * 1000)
                return subprocess.CompletedProcess(command, returncode, '', 'launch failure' if returncode else '')
            return subprocess.CompletedProcess(command, 0)
        with patch.object(verify_startup.subprocess, 'run', side_effect=run):
            return verify_startup.verify_launch(self.app, self.report)

    def test_launch_tool_success_without_editor_report_is_rejected(self):
        with self.assertRaisesRegex(RuntimeError, 'did not produce'):
            self.launch()

    def test_editor_startup_exception_is_reported(self):
        with self.assertRaisesRegex(RuntimeError, 'Missing native backend'):
            self.launch('failed', 'Missing native backend')

    def test_editor_must_render_after_opening(self):
        with self.assertRaisesRegex(RuntimeError, 'did not render'):
            self.launch('passed', image=False)

    def test_successful_main_window_launch(self):
        self.assertEqual(self.launch('passed')['status'], 'passed')

    def test_launch_services_rejection_is_not_ignored(self):
        with self.assertRaisesRegex(RuntimeError, 'Launch Services rejected'):
            self.launch(returncode=1)

    def test_lost_execute_permission_is_detected_before_launch(self):
        with patch.object(verify_startup.os, 'access', return_value=False):
            with self.assertRaisesRegex(ValueError, 'not executable'):
                self.launch()

    def test_copies_are_unregistered_before_detaching_when_editor_fails(self):
        calls = []

        def run(args, **kwargs):
            calls.append(args)
            if args[:2] == ['hdiutil', 'attach']:
                (Path(args[args.index('-mountpoint') + 1]) / APP_NAME).mkdir()
            elif args[0] == 'ditto':
                Path(args[-1]).mkdir()

        with patch.object(verify_startup.subprocess, 'run', side_effect=run), \
                patch.object(verify_startup, 'verify_launch', side_effect=RuntimeError('Editor failed')):
            with self.assertRaisesRegex(RuntimeError, 'Editor failed'):
                verify_startup.verify_disk_image(self.root / 'preview.dmg', self.root)
        self.assertEqual(calls[0][:2], ['hdiutil', 'attach'])
        self.assertEqual(calls[2:4], [[LSREGISTER, '-u', calls[1][-1]], [LSREGISTER, '-u', calls[1][1]]])
        self.assertEqual(calls[-1][:2], ['hdiutil', 'detach'])


if __name__ == '__main__':
    unittest.main()
