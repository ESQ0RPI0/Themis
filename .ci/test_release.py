import unittest

from release import PACKAGES, get_release_plan


class ReleasePlanTests(unittest.TestCase):
    def test_ollama_provider_package_is_published(self) -> None:
        self.assertIn(
            ("src/Rldc.Inference.Ollama/Rldc.Inference.Ollama.csproj", "Rldc.Inference.Ollama"),
            PACKAGES,
        )

    def test_patch_bump_from_preview_baseline(self) -> None:
        plan = get_release_plan("0.1.0-preview.1", ["[RELEASE] fix #patch"])
        self.assertEqual("patch", plan.bump)
        self.assertEqual("0.1.1", plan.version)
        self.assertEqual("v0.1.1", plan.tag)

    def test_minor_bump(self) -> None:
        plan = get_release_plan("0.1.0", ["[RELEASE] feature #minor"])
        self.assertEqual("0.2.0", plan.version)

    def test_major_bump_from_zero_major(self) -> None:
        plan = get_release_plan("0.8.4", ["[RELEASE] breaking #major"])
        self.assertEqual("1.0.0", plan.version)

    def test_highest_bump_and_commit_count(self) -> None:
        plan = get_release_plan(
            "1.2.3",
            [
                "ordinary change",
                "[RELEASE] fix #patch",
                "[release] feature #MINOR",
                "[RELEASE] breaking #major",
            ],
        )
        self.assertEqual("major", plan.bump)
        self.assertEqual("2.0.0", plan.version)
        self.assertEqual(3, plan.release_commit_count)

    def test_unmarked_commits_do_not_release(self) -> None:
        plan = get_release_plan("0.1.0-preview.1", ["ordinary change", "docs only"])
        self.assertFalse(plan.has_release)
        self.assertIsNone(plan.version)
        self.assertIsNone(plan.bump)

    def test_release_marker_without_bump_is_invalid(self) -> None:
        with self.assertRaisesRegex(ValueError, "Invalid release directive"):
            get_release_plan("0.1.0", ["[RELEASE] missing bump"])

    def test_bump_without_release_marker_is_invalid(self) -> None:
        with self.assertRaisesRegex(ValueError, "Invalid release directive"):
            get_release_plan("0.1.0", ["bump without release #patch"])

    def test_multiple_bump_markers_are_invalid(self) -> None:
        with self.assertRaisesRegex(ValueError, "Invalid release directive"):
            get_release_plan("0.1.0", ["[RELEASE] ambiguous #patch #minor"])

    def test_multiple_release_markers_are_invalid(self) -> None:
        with self.assertRaisesRegex(ValueError, "Invalid release directive"):
            get_release_plan(
                "0.1.0",
                ["[RELEASE] [release] ambiguous #patch"],
            )

    def test_invalid_baseline_version_is_invalid(self) -> None:
        with self.assertRaisesRegex(ValueError, "Invalid base package version"):
            get_release_plan("not-a-version", ["[RELEASE] fix #patch"])

    def test_invalid_marker_boundaries_do_not_request_release(self) -> None:
        plan = get_release_plan(
            "0.1.0",
            ["invalid-prefix#patch", "invalid-suffix #patch_extra"],
        )
        self.assertFalse(plan.has_release)


if __name__ == "__main__":
    unittest.main()
