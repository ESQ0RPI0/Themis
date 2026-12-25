import tempfile
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path
from unittest.mock import patch

from release import (
    PACKAGES,
    PREVIEW_PACKAGES,
    Commit,
    _plan_unprocessed_commits,
    _read_package_version,
    _update_changelog,
    _update_package_version,
    _validate_preview_version,
    get_release_plan,
    pack_command,
    publish_command,
)


class ReleasePlanTests(unittest.TestCase):
    def test_evaluation_packages_are_published(self) -> None:
        self.assertIn(
            ("src/Themis.Evaluation/Themis.Evaluation.csproj", "Themis.Evaluation"),
            PACKAGES,
        )
        self.assertIn(
            ("tools/Themis.Verdict.Tool/Themis.Verdict.Tool.csproj", "Themis.Verdict.Tool"),
            PACKAGES,
        )

    def test_ollama_provider_package_is_published(self) -> None:
        self.assertIn(
            (
                "src/Themis.Inference.Ollama/Themis.Inference.Ollama.csproj",
                "Themis.Inference.Ollama",
            ),
            PACKAGES,
        )

    def test_foundry_provider_package_is_published(self) -> None:
        self.assertIn(
            (
                "src/Themis.Inference.Foundry/Themis.Inference.Foundry.csproj",
                "Themis.Inference.Foundry",
            ),
            PACKAGES,
        )

    def test_remote_http_provider_package_is_published(self) -> None:
        self.assertIn(
            (
                "src/Themis.Inference.Remote.Http/Themis.Inference.Remote.Http.csproj",
                "Themis.Inference.Remote.Http",
            ),
            PACKAGES,
        )

    def test_remote_grpc_provider_package_is_published(self) -> None:
        self.assertIn(
            (
                "src/Themis.Inference.Remote.Grpc/Themis.Inference.Remote.Grpc.csproj",
                "Themis.Inference.Remote.Grpc",
            ),
            PACKAGES,
        )

    def test_remote_jev_provider_package_is_published(self) -> None:
        self.assertIn(
            (
                "src/Themis.Inference.Remote.Jev/Themis.Inference.Remote.Jev.csproj",
                "Themis.Inference.Remote.Jev",
            ),
            PACKAGES,
        )

    def test_remote_system_one_package_is_published(self) -> None:
        self.assertIn(
            (
                "src/Themis.Inference.Remote.SystemOne/Themis.Inference.Remote.SystemOne.csproj",
                "Themis.Inference.Remote.SystemOne",
            ),
            PACKAGES,
        )

    def test_remote_rpc_provider_package_is_published(self) -> None:
        self.assertIn(
            (
                "src/Themis.Inference.Remote.Rpc/Themis.Inference.Remote.Rpc.csproj",
                "Themis.Inference.Remote.Rpc",
            ),
            PACKAGES,
        )

    def test_agent_skills_package_is_published(self) -> None:
        self.assertIn(
            (
                "supports/skills/Themis.Ai.Skills/Themis.Ai.Skills.csproj",
                "Themis.Ai.Skills",
            ),
            PACKAGES,
        )

    def test_openvino_provider_package_is_published(self) -> None:
        self.assertIn(
            (
                "src/Themis.Inference.OpenVINO/Themis.Inference.OpenVINO.csproj",
                "Themis.Inference.OpenVINO",
            ),
            PACKAGES,
        )

    def test_migraphx_provider_package_is_published(self) -> None:
        self.assertIn(
            (
                "src/Themis.Inference.MIGraphX/Themis.Inference.MIGraphX.csproj",
                "Themis.Inference.MIGraphX",
            ),
            PACKAGES,
        )

    def test_accelerator_packages_are_published_as_stable(self) -> None:
        promoted_packages = {
            (
                "src/Themis.Inference.CoreML/Themis.Inference.CoreML.csproj",
                "Themis.Inference.CoreML",
            ),
            (
                "src/Themis.Inference.Cuda/Themis.Inference.Cuda.csproj",
                "Themis.Inference.Cuda",
            ),
            (
                "src/Themis.Inference.MIGraphX/Themis.Inference.MIGraphX.csproj",
                "Themis.Inference.MIGraphX",
            ),
            (
                "src/Themis.Inference.OpenVINO/Themis.Inference.OpenVINO.csproj",
                "Themis.Inference.OpenVINO",
            ),
            (
                "src/Themis.Inference.QNN/Themis.Inference.QNN.csproj",
                "Themis.Inference.QNN",
            ),
            (
                "src/Themis.Inference.TensorRT/Themis.Inference.TensorRT.csproj",
                "Themis.Inference.TensorRT",
            ),
            (
                "src/Themis.Inference.WebGpu/Themis.Inference.WebGpu.csproj",
                "Themis.Inference.WebGpu",
            ),
        }
        self.assertTrue(promoted_packages.issubset(set(PACKAGES)))
        self.assertEqual((), PREVIEW_PACKAGES)
        self.assertTrue(set(PACKAGES).isdisjoint(PREVIEW_PACKAGES))

    def test_project_preview_flags_match_preview_release_list(self) -> None:
        repository_root = Path(__file__).resolve().parent.parent
        preview_projects = {project for project, _ in PREVIEW_PACKAGES}
        for project, _ in (*PACKAGES, *PREVIEW_PACKAGES):
            project_file = ET.parse(repository_root / project).getroot()
            is_preview = any(
                node.text == "true"
                for node in project_file.findall("./PropertyGroup/ThemisPreviewPackage")
            )
            self.assertEqual(project in preview_projects, is_preview, project)

    def test_release_marker_alone_releases_current_version(self) -> None:
        plan = get_release_plan("0.1.0-preview.1", ["[RELEASE] publish package"])
        self.assertTrue(plan.has_release)
        self.assertIsNone(plan.bump)
        self.assertEqual("0.1.0-preview.1", plan.version)
        self.assertEqual("v0.1.0-preview.1", plan.tag)

    def test_bump_marker_without_release_updates_version_only(self) -> None:
        plan = get_release_plan("0.1.0-preview.1", ["fix #patch"])
        self.assertFalse(plan.has_release)
        self.assertEqual("patch", plan.bump)
        self.assertEqual("0.1.1", plan.version)
        self.assertIsNone(plan.tag)

    def test_release_and_bump_together_update_version_and_release(self) -> None:
        plan = get_release_plan("0.1.0", ["[RELEASE] feature #minor"])
        self.assertTrue(plan.has_release)
        self.assertEqual("minor", plan.bump)
        self.assertEqual("0.2.0", plan.version)
        self.assertEqual("v0.2.0", plan.tag)

    def test_major_bump_from_zero_major(self) -> None:
        plan = get_release_plan("0.8.4", ["breaking #major"])
        self.assertFalse(plan.has_release)
        self.assertEqual("1.0.0", plan.version)

    def test_highest_bump_is_selected_independently_of_release_markers(self) -> None:
        plan = get_release_plan(
            "1.2.3",
            [
                "ordinary change",
                "fix #patch",
                "[RELEASE] feature #MINOR",
                "[RELEASE] breaking #major",
            ],
        )
        self.assertTrue(plan.has_release)
        self.assertEqual("major", plan.bump)
        self.assertEqual("2.0.0", plan.version)
        self.assertEqual(2, plan.release_commit_count)
        self.assertEqual(3, plan.bump_commit_count)

    def test_unmarked_commits_keep_current_version(self) -> None:
        plan = get_release_plan("0.1.0-preview.1", ["ordinary change", "docs only"])
        self.assertFalse(plan.has_release)
        self.assertIsNone(plan.bump)
        self.assertEqual("0.1.0-preview.1", plan.version)
        self.assertIsNone(plan.tag)

    def test_release_with_unrecognized_hash_tag_keeps_current_version(self) -> None:
        plan = get_release_plan("0.1.0", ["[RELEASE] publish #docs"])
        self.assertTrue(plan.has_release)
        self.assertIsNone(plan.bump)
        self.assertEqual("0.1.0", plan.version)

    def test_multiple_bump_markers_are_invalid(self) -> None:
        with self.assertRaisesRegex(ValueError, "Invalid release directive"):
            get_release_plan("0.1.0", ["[RELEASE] ambiguous #patch #minor"])

    def test_multiple_release_markers_are_invalid(self) -> None:
        with self.assertRaisesRegex(ValueError, "Invalid release directive"):
            get_release_plan("0.1.0", ["[RELEASE] [release] publish"])

    def test_invalid_baseline_version_is_invalid(self) -> None:
        with self.assertRaisesRegex(ValueError, "Invalid base package version"):
            get_release_plan("not-a-version", ["[RELEASE] publish"])

    def test_invalid_marker_boundaries_do_not_request_a_bump(self) -> None:
        plan = get_release_plan(
            "0.1.0",
            ["invalid-prefix#patch", "invalid-suffix #patch_extra"],
        )
        self.assertFalse(plan.has_release)
        self.assertIsNone(plan.bump)
        self.assertEqual("0.1.0", plan.version)

    def test_processed_bump_is_not_applied_twice(self) -> None:
        commit = Commit("a" * 40, "fix #patch", "fix #patch")
        plan, changelog_commits = _plan_unprocessed_commits(
            "1.2.3",
            [commit],
            {commit.hash},
        )
        self.assertIsNone(plan.bump)
        self.assertEqual("1.2.3", plan.version)
        self.assertEqual([], changelog_commits)

    def test_unprocessed_bump_selects_commit_subject_for_changelog(self) -> None:
        commit = Commit("d" * 40, "fix inference", "fix inference\n\nDetails #patch")
        plan, changelog_commits = _plan_unprocessed_commits(
            "1.2.3",
            [commit],
            set(),
        )
        self.assertEqual("1.2.4", plan.version)
        self.assertEqual([commit], changelog_commits)
        self.assertEqual("fix inference", changelog_commits[0].subject)

    def test_release_only_commit_does_not_create_changelog_entry(self) -> None:
        commit = Commit("e" * 40, "[RELEASE] publish", "[RELEASE] publish")
        plan, changelog_commits = _plan_unprocessed_commits(
            "1.2.3",
            [commit],
            set(),
        )
        self.assertTrue(plan.has_release)
        self.assertEqual([], changelog_commits)

    def test_processed_combined_commit_keeps_release_intent_without_bumping_again(self) -> None:
        commit = Commit("b" * 40, "[RELEASE] fix #patch", "[RELEASE] fix #patch")
        plan, changelog_commits = _plan_unprocessed_commits(
            "1.2.4",
            [commit],
            {commit.hash},
        )
        self.assertTrue(plan.has_release)
        self.assertIsNone(plan.bump)
        self.assertEqual("1.2.4", plan.version)
        self.assertEqual([], changelog_commits)

    def test_release_metadata_pr_merge_does_not_reapply_bump_and_keeps_release_intent(self) -> None:
        commit = Commit(
            "f" * 40,
            "[RELEASE] update provider #minor",
            "[RELEASE] update provider #minor",
        )
        initial_plan, changelog_commits = _plan_unprocessed_commits(
            "1.2.3",
            [commit],
            set(),
        )

        self.assertEqual("1.3.0", initial_plan.version)
        self.assertTrue(initial_plan.has_release)
        self.assertEqual([commit], changelog_commits)

        merged_plan, merged_changelog_commits = _plan_unprocessed_commits(
            initial_plan.version,
            [commit],
            {commit.hash},
        )

        self.assertTrue(merged_plan.has_release)
        self.assertIsNone(merged_plan.bump)
        self.assertEqual("1.3.0", merged_plan.version)
        self.assertEqual([], merged_changelog_commits)


class VersionAndChangelogTests(unittest.TestCase):
    def test_preview_version_matches_stable_version_with_suffix(self) -> None:
        _validate_preview_version("2.0.1-preview", "2.0.1")
        with self.assertRaisesRegex(ValueError, "MAJOR.MINOR.PATCH-preview"):
            _validate_preview_version("2.0.1-preview.1", "2.0.1")
        with self.assertRaisesRegex(ValueError, "must use the stable release version"):
            _validate_preview_version("2.0.2-preview", "2.0.1")

    def test_reads_package_version_from_shared_build_targets(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "Directory.Build.targets").write_text(
                "<Project>\n"
                "  <PropertyGroup Condition=\"'$(ThemisNuGetPackage)' == 'true'\">\n"
                "    <Version>1.2.3</Version>\n"
                "  </PropertyGroup>\n"
                "</Project>\n",
                encoding="utf-8",
            )

            self.assertEqual("1.2.3", _read_package_version(root))

    def test_pack_uses_stable_and_preview_versions_for_respective_packages(self) -> None:
        sample_preview_packages = (
            ("src/Themis.Sample.Preview/Themis.Sample.Preview.csproj", "Themis.Sample.Preview"),
        )
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "Directory.Build.targets").write_text(
                "<Project>\n"
                "  <PropertyGroup Condition=\"'$(ThemisNuGetPackage)' == 'true'\">\n"
                "    <Version>1.2.3</Version>\n"
                "  </PropertyGroup>\n"
                "</Project>\n",
                encoding="utf-8",
            )

            with (
                patch("release._repository_root", return_value=root),
                patch("release._run") as run,
                patch("release.PREVIEW_PACKAGES", sample_preview_packages),
                patch.dict("os.environ", {"PACKAGE_VERSION": "1.2.3"}),
            ):
                pack_command()

            self.assertEqual(len(PACKAGES) + len(sample_preview_packages), run.call_count)
            self.assertTrue(
                all(
                    call.args[0][-1] == "-p:Version=1.2.3"
                    for call in run.call_args_list[: len(PACKAGES)]
                )
            )
            self.assertTrue(
                all(
                    call.args[0][-1] == "-p:ThemisPreviewVersion=1.2.3-preview"
                    for call in run.call_args_list[len(PACKAGES) :]
                )
            )

    def test_publish_pushes_stable_and_preview_package_files(self) -> None:
        sample_preview_packages = (
            ("src/Themis.Sample.Preview/Themis.Sample.Preview.csproj", "Themis.Sample.Preview"),
        )
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "Directory.Build.targets").write_text(
                "<Project>\n"
                "  <PropertyGroup Condition=\"'$(ThemisNuGetPackage)' == 'true'\">\n"
                "    <Version>1.2.3</Version>\n"
                "  </PropertyGroup>\n"
                "</Project>\n",
                encoding="utf-8",
            )
            package_directory = root / "artifacts" / "packages"
            package_directory.mkdir(parents=True)
            for _, package_id in PACKAGES:
                (package_directory / f"{package_id}.1.2.3.nupkg").touch()
            for _, package_id in sample_preview_packages:
                (package_directory / f"{package_id}.1.2.3-preview.nupkg").touch()

            with (
                patch("release._repository_root", return_value=root),
                patch("release._run") as run,
                patch("release.PREVIEW_PACKAGES", sample_preview_packages),
                patch.dict(
                    "os.environ",
                    {"PACKAGE_VERSION": "1.2.3", "NUGET_API_KEY": "test-key"},
                ),
            ):
                publish_command()

            self.assertEqual(len(PACKAGES) + len(sample_preview_packages), run.call_count)
            self.assertTrue(
                all(
                    call.args[0][1] == "nuget"
                    for call in run.call_args_list
                )
            )
            published_packages = {
                Path(call.args[0][3]).name for call in run.call_args_list
            }
            expected_packages = {
                f"{package_id}.1.2.3.nupkg" for _, package_id in PACKAGES
            } | {
                f"{package_id}.1.2.3-preview.nupkg"
                for _, package_id in sample_preview_packages
            }
            self.assertEqual(expected_packages, published_packages)

    def test_publish_requires_every_package_before_pushing(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            (root / "Directory.Build.targets").write_text(
                "<Project>\n"
                "  <PropertyGroup Condition=\"'$(ThemisNuGetPackage)' == 'true'\">\n"
                "    <Version>1.2.3</Version>\n"
                "  </PropertyGroup>\n"
                "</Project>\n",
                encoding="utf-8",
            )
            package_directory = root / "artifacts" / "packages"
            package_directory.mkdir(parents=True)
            for _, package_id in PACKAGES[:-1]:
                (package_directory / f"{package_id}.1.2.3.nupkg").touch()

            with (
                patch("release._repository_root", return_value=root),
                patch("release._run") as run,
                patch.dict(
                    "os.environ",
                    {
                        "PACKAGE_VERSION": "1.2.3",
                        "NUGET_API_KEY": "test-key",
                    },
                ),
            ):
                with self.assertRaisesRegex(FileNotFoundError, "Package not found"):
                    publish_command()

            run.assert_not_called()

    def test_package_version_update_preserves_other_project_configuration(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            targets = root / "Directory.Build.targets"
            targets.write_text(
                "<Project>\n"
                "  <PropertyGroup Condition=\"'$(ThemisNuGetPackage)' == 'true'\">\n"
                "    <Version>1.2.3</Version>\n"
                "  </PropertyGroup>\n"
                "</Project>\n",
                encoding="utf-8",
            )

            _update_package_version(root, "1.3.0")

            self.assertIn("<Version>1.3.0</Version>", targets.read_text(encoding="utf-8"))

    def test_changelog_records_subject_and_commit_hash(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            changelog = Path(directory) / "changelog.md"
            changelog.write_text("# Changelog\n\n## Unreleased\n", encoding="utf-8")
            commit = Commit("c" * 40, "fix inference #patch", "fix inference #patch")

            _update_changelog(changelog, [commit])

            text = changelog.read_text(encoding="utf-8")
            self.assertIn("- fix inference #patch", text)
            self.assertIn(f"<!-- commit:{commit.hash} -->", text)
            self.assertLess(text.index("fix inference"), text.index("## Unreleased") + 20)


if __name__ == "__main__":
    unittest.main()
