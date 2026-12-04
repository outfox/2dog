import io
import sys
import unittest
from contextlib import redirect_stderr
from subprocess import CompletedProcess
from unittest.mock import patch

from scripts import promote


class PromoteTests(unittest.TestCase):
    def test_wrong_rc_suggests_only_matching_revision_and_stops_batch(self):
        tags = ["promote", "v4.7.2.225", "v4.8.0.228-rc1"]
        responses = [
            CompletedProcess([], 0),
            CompletedProcess([], 1, stderr="release not found"),
            CompletedProcess([], 0, stdout="v4.8.0.2280-rc1\nv4.8.0.228-rc2\nv4.7.2.228\n"),
        ]
        with patch.object(sys, "argv", tags), patch.object(promote, "gh", side_effect=responses) as gh:
            with redirect_stderr(io.StringIO()) as errors:
                self.assertEqual(promote.main(), 1)

        self.assertEqual(errors.getvalue().strip(), "v4.8.0.228-rc1: release not found. Did you mean v4.8.0.228-rc2?")
        self.assertEqual([call.args[:2] for call in gh.call_args_list],
                         [("release", "view"), ("release", "view"), ("release", "list")])
