"""Tests for the repository check. Run: python -m unittest discover tools/quality"""

import unittest

import check_repo

CSHARP_SKIP = next(pattern for suffixes, pattern in check_repo.SKIPPED if ".cs" in suffixes)


class SkippedTests(unittest.TestCase):
    def test_a_skipped_csharp_test_is_found(self):
        self.assertTrue(CSHARP_SKIP.search('[Fact(Skip = "flaky")]'))
        self.assertTrue(CSHARP_SKIP.search('[Theory(DisplayName = "x", Skip = Reason)]'))

    def test_an_opt_in_csharp_test_is_not_a_skip(self):
        self.assertFalse(CSHARP_SKIP.search("[Fact(Skip = Reason, SkipUnless = nameof(LiveEnabled))]"))
        self.assertFalse(CSHARP_SKIP.search("[Fact(SkipWhen = nameof(OnCi), Skip = Reason)]"))


if __name__ == "__main__":
    unittest.main()
