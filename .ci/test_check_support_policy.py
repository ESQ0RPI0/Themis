import json
import tempfile
import unittest
from pathlib import Path

from check_support_policy import validate_repository


class SupportPolicyTests(unittest.TestCase):
    def _create_repository(
        self,
        root: Path,
        framework: str,
        sdk: str,
        project_framework: str | None = None,
        workflow_sdk: str | None = None,
    ) -> None:
        (root / ".ci").mkdir()
        (root / ".github" / "workflows").mkdir(parents=True)
        (root / "src").mkdir()
        (root / ".ci" / "support-policy.json").write_text(
            json.dumps(
                {
                    "supportLines": [
                        {
                            "targetFramework": framework,
                            "sdk": sdk,
                            "status": "supported",
                        },
                    ],
                    "workflows": [".github/workflows/ci.yml"],
                }
            ),
            encoding="utf-8",
        )
        (root / "src" / "Sample.csproj").write_text(
            "<Project><PropertyGroup><TargetFramework>"
            f"{project_framework or framework}"
            "</TargetFramework></PropertyGroup></Project>",
            encoding="utf-8",
        )
        (root / ".github" / "workflows" / "ci.yml").write_text(
            "steps:\n  - uses: actions/setup-dotnet@v4\n    with:\n      dotnet-version: "
            f"{workflow_sdk or sdk}\n",
            encoding="utf-8",
        )

    def test_accepts_matching_framework_and_sdk(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            self._create_repository(root, "net10.0", "10.0.x")

            self.assertEqual([], validate_repository(root))

    def test_rejects_unapproved_framework(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            self._create_repository(
                root,
                "net10.0",
                "10.0.x",
                project_framework="net11.0",
            )

            errors = validate_repository(root)

            self.assertTrue(any("unapproved framework 'net11.0'" in error for error in errors))

    def test_rejects_sdk_mismatch(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            self._create_repository(
                root,
                "net10.0",
                "10.0.x",
                workflow_sdk="11.0.x",
            )

            errors = validate_repository(root)

            self.assertTrue(any("configures SDKs [11.0.x]" in error for error in errors))

    def test_rejects_candidate_as_a_supported_line(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            self._create_repository(root, "net10.0", "10.0.x")
            policy_path = root / ".ci" / "support-policy.json"
            policy = json.loads(policy_path.read_text(encoding="utf-8"))
            policy["supportLines"][0]["status"] = "candidate"
            policy_path.write_text(json.dumps(policy), encoding="utf-8")

            errors = validate_repository(root)

            self.assertTrue(any("must have status 'supported'" in error for error in errors))

    def test_reads_multiline_sdk_setup(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            self._create_repository(root, "net10.0", "10.0.x")
            workflow = root / ".github" / "workflows" / "ci.yml"
            workflow.write_text(
                "steps:\n"
                "  - uses: actions/setup-dotnet@v4\n"
                "    with:\n"
                "      dotnet-version: |\n"
                "        10.0.x\n",
                encoding="utf-8",
            )

            self.assertEqual([], validate_repository(root))


if __name__ == "__main__":
    unittest.main()
