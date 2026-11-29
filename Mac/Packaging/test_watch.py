import unittest
from unittest.mock import patch

import run_ci


class WatchTests(unittest.TestCase):
    def test_default_watch_stops_after_success(self):
        with patch.object(run_ci, 'git', return_value='first'), patch.object(run_ci, 'main', return_value=0) as build:
            self.assertEqual(run_ci.run_builds(watch=True), 0)
        build.assert_called_once()

    def test_review_watch_builds_a_new_commit_after_success(self):
        with patch.object(run_ci, 'git', side_effect=['first', 'second', 'second']), \
                patch.object(run_ci, 'main', side_effect=[0, KeyboardInterrupt]) as build:
            with self.assertRaises(KeyboardInterrupt):
                run_ci.run_builds(watch=True, keep_watching=True)
        self.assertEqual(build.call_count, 2)

    def test_review_watch_stops_if_the_branch_changes(self):
        with patch.object(run_ci, 'git', side_effect=['first', 'first', 'main']), patch.object(run_ci, 'main', return_value=0):
            with self.assertRaisesRegex(RuntimeError, 'branch changed'):
                run_ci.run_builds(watch=True, keep_watching=True)


if __name__ == '__main__':
    unittest.main()
